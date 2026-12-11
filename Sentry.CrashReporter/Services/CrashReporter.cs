using System.Diagnostics;
using System.Text.Json.Nodes;

namespace Sentry.CrashReporter.Services;

public record Feedback(string? Name, string? Email, string Message);

public interface ICrashReporter
{
    Feedback? Feedback { get; }
    CacheKeep EffectiveCacheKeep { get; }
    public Task<Envelope?> LoadAsync(CancellationToken cancellationToken = default);
    public Task CacheAsync(Envelope envelope, CancellationToken cancellationToken = default);
    // returns the attachments that failed to upload, the report is sent without them
    public Task<UploadError[]> SubmitAsync(Envelope envelope, IProgress<TransferProgress>? progress = null, CancellationToken cancellationToken = default);
    public void UpdateFeedback(Feedback? feedback);
}

public class CrashReporter(
    IStorageFile? file = null,
    ISentryClient? client = null,
    ICacheService? cache = null,
    AppConfig? config = null) : ICrashReporter
{
    private readonly IStorageFile? _file = file ?? App.Services.GetService<IStorageFile>();
    private readonly ISentryClient _client = client ?? App.Services.GetRequiredService<ISentryClient>();
    private readonly ICacheService _cache = cache ?? App.Services.GetRequiredService<ICacheService>();
    private readonly AppConfig _config = config ?? App.Services.GetRequiredService<AppConfig>();
    private Envelope? _submittingEnvelope;
    private readonly HashSet<Envelope> _submittedEnvelopes = [];
    private Envelope? _pendingGpuCrashEnvelope;
    private Feedback? _feedback = ResolveFeedback();

    public Feedback? Feedback => _feedback;

    public async Task<Envelope?> LoadAsync(CancellationToken cancellationToken = default)
    {
        if (_file is null)
        {
            return null;
        }

        var stopwatch = Stopwatch.StartNew();
        var envelope = await Envelope.FromStorageFileAsync(_file, cancellationToken);
        stopwatch.Stop();
        this.Log().LogInformation($"Loaded {_file.Path} in {stopwatch.ElapsedMilliseconds} ms.");
        return envelope;
    }

    public async Task<UploadError[]> SubmitAsync(Envelope envelope, IProgress<TransferProgress>? progress = null, CancellationToken cancellationToken = default)
    {
        var dsn = envelope.TryGetDsn()
                  ?? throw new InvalidOperationException("Envelope does not contain a valid DSN.");

        Envelope? crash = null;
        GpuCrashSplit? split = null;
        if (_pendingGpuCrashEnvelope is null)
        {
            split = envelope.TrySplitGpuCrash();
            crash = split?.Crash ?? envelope;
            if (split is not null)
            {
                this.Log().LogInformation($"Split GPU crash dumps into envelope {split.GpuCrash.TryGetEventId()}.");
            }
        }
        var gpuCrash = split?.GpuCrash ?? _pendingGpuCrashEnvelope;

        var crashCount = crash is null ? 0 : SentryClient.GetTransferCount(crash);
        var count = crashCount + (gpuCrash is null ? 0 : SentryClient.GetTransferCount(gpuCrash));

        string? cachedEnvelopePath = null;
        var uploadErrors = new List<UploadError>();
        if (crash is not null)
        {
            (cachedEnvelopePath, var errors) = await SubmitEnvelopeAsync(dsn, envelope, crash,
                IndexProgress(progress, 0, count), deleteEnvelope: split is null, cancellationToken);
            uploadErrors.AddRange(errors);
            _pendingGpuCrashEnvelope = split?.GpuCrash;
        }

        if (_pendingGpuCrashEnvelope is { } pending)
        {
            try
            {
                var (_, errors) = await SubmitEnvelopeAsync(dsn, pending, pending,
                    IndexProgress(progress, crashCount, count), deleteEnvelope: true, cancellationToken);
                uploadErrors.AddRange(errors);
                _pendingGpuCrashEnvelope = null;
            }
            finally
            {
                // the GPU crash dumps are either submitted or cached by now
                if (split is not null)
                {
                    DeleteEnvelope(envelope, cachedEnvelopePath);
                }
            }
        }

        if (!string.IsNullOrEmpty(_feedback?.Message))
        {
            var feedback = Envelope.FromJson(new JsonObject { ["dsn"] = dsn },
                [
                    (Header: new JsonObject { ["type"] = "feedback" }, Payload: new JsonObject
                    {
                        ["contexts"] = new JsonObject
                        {
                            ["feedback"] = new JsonObject
                            {
                                ["contact_email"] = _feedback.Email,
                                ["name"] = _feedback.Name,
                                ["message"] = _feedback.Message,
                                ["associated_event_id"] = envelope.TryGetEventId()?.Replace("-", "")
                            }
                        }
                    })
                ]
            );
            await _client.SubmitEnvelopeAsync(dsn, feedback, null, cancellationToken);
        }

        return [.. uploadErrors];
    }

    public void UpdateFeedback(Feedback? feedback)
    {
        _feedback = feedback;
    }

    public async Task CacheAsync(Envelope envelope, CancellationToken cancellationToken = default)
    {
        try
        {
            if (_pendingGpuCrashEnvelope is { } pending && ReferenceEquals(_submittingEnvelope, pending))
            {
                return;
            }
            if (_submittedEnvelopes.Contains(envelope))
            {
                DeleteEnvelope(envelope);
                return;
            }
            if (ReferenceEquals(_submittingEnvelope, envelope))
            {
                return;
            }
            if (EffectiveCacheKeep == CacheKeep.None)
            {
                DeleteEnvelope(envelope);
                return;
            }

            string? cacheDir = envelope.TryGetHeader("cache_dir");
            if (string.IsNullOrWhiteSpace(cacheDir))
            {
                DeleteEnvelope(envelope);
                return;
            }

            Directory.CreateDirectory(cacheDir);

            var eventId = GetCacheEventId(envelope);
            var envelopePath = System.IO.Path.Combine(cacheDir, $"{eventId}.envelope");
            if (File.Exists(envelopePath))
            {
                if (DeleteEnvelope(envelope, envelopePath))
                {
                    envelope.FilePath = envelopePath;
                }
                return;
            }

            MoveAttachmentRefSiblings(envelope, cacheDir);
            var minidumps = GetMinidumps(envelope);
            if (minidumps.Count == 0 && TryMoveEnvelope(envelope, envelopePath))
            {
                return;
            }

            await WriteMinidumpsAsync(cacheDir, eventId, minidumps, cancellationToken);
            await WriteCachedEnvelopeAsync(envelope, envelopePath, minidumps, cancellationToken);
            if (DeleteEnvelope(envelope, envelopePath))
            {
                envelope.FilePath = envelopePath;
            }
        }
        catch (Exception e)
        {
            this.Log().LogWarning(e, "Failed to cache crash envelope.");
        }
    }

    public CacheKeep EffectiveCacheKeep => (_cache.CacheKeep ?? _config.CacheKeep ?? CacheKeep.Offline).Normalize();

    private async Task<string?> CacheAsync(Envelope envelope, CacheKeep cacheKeep, CancellationToken cancellationToken)
    {
        if (cacheKeep != CacheKeep.Always)
        {
            return null;
        }

        string? cacheDir = envelope.TryGetHeader("cache_dir");
        if (string.IsNullOrWhiteSpace(cacheDir))
        {
            return null;
        }

        try
        {
            Directory.CreateDirectory(cacheDir);

            var eventId = GetCacheEventId(envelope);
            var envelopePath = System.IO.Path.Combine(cacheDir, $"{eventId}.envelope");
            var minidumps = GetMinidumps(envelope);
            await WriteMinidumpsAsync(cacheDir, eventId, minidumps, cancellationToken);
            if (File.Exists(envelopePath))
            {
                return envelopePath;
            }

            MoveAttachmentRefSiblings(envelope, cacheDir);

            await WriteCachedEnvelopeAsync(envelope, envelopePath, minidumps, cancellationToken);
            return envelopePath;
        }
        catch (Exception e)
        {
            this.Log().LogWarning(e, "Failed to cache crash envelope.");
            return null;
        }
    }

    private async Task<(string?, UploadError[])> SubmitEnvelopeAsync(
        string dsn,
        Envelope envelope,
        Envelope payload,
        IProgress<TransferProgress>? progress,
        bool deleteEnvelope,
        CancellationToken cancellationToken)
    {
        _submittingEnvelope = envelope;
        try
        {
            var uploadErrors = await _client.SubmitEnvelopeAsync(dsn, payload, progress, cancellationToken);
            var cachedEnvelopePath = await CacheAsync(payload, EffectiveCacheKeep, cancellationToken);
            _submittedEnvelopes.Add(envelope);
            if (deleteEnvelope)
            {
                DeleteEnvelope(envelope, cachedEnvelopePath);
            }
            return (cachedEnvelopePath, uploadErrors);
        }
        catch (Exception)
        {
            _submittingEnvelope = null;
            await CacheAsync(envelope, CancellationToken.None);
            throw;
        }
        finally
        {
            if (ReferenceEquals(_submittingEnvelope, envelope))
            {
                _submittingEnvelope = null;
            }
        }
    }

    // numbers the transfers of the crash and GPU crash envelopes as one submission
    private static IProgress<TransferProgress>? IndexProgress(IProgress<TransferProgress>? progress, int offset, int count) =>
        progress is null ? null : new IndexedProgress(progress, offset, count);

    private static List<EnvelopeItem> GetMinidumps(Envelope envelope) =>
        envelope.Items
            .Where(item => item.TryGetHeader("attachment_type") == "event.minidump" && !item.IsAttachmentRef)
            .ToList();

    // attachment-refs with a bare filename refer to files next to the envelope
    private static List<string> GetAttachmentRefSiblings(Envelope envelope) =>
        envelope.Items
            .Where(item => item.TryGetAttachmentRefPath() is { } path && System.IO.Path.GetFileName(path) == path)
            .Select(envelope.TryGetAttachmentRefPath)
            .OfType<string>()
            .ToList();

    private static void MoveAttachmentRefSiblings(Envelope envelope, string directory)
    {
        foreach (var siblingPath in GetAttachmentRefSiblings(envelope))
        {
            var targetPath = System.IO.Path.Combine(directory, System.IO.Path.GetFileName(siblingPath));
            if (File.Exists(siblingPath) && !File.Exists(targetPath))
            {
                File.Move(siblingPath, targetPath);
            }
        }
    }

    private static async Task WriteMinidumpsAsync(
        string cacheDir,
        string eventId,
        IReadOnlyList<EnvelopeItem> minidumps,
        CancellationToken cancellationToken)
    {
        for (var i = 0; i < minidumps.Count; i++)
        {
            var suffix = i == 0 ? ".dmp" : $"-{i}.dmp";
            var path = System.IO.Path.Combine(cacheDir, $"{eventId}{suffix}");
            await File.WriteAllBytesAsync(path, minidumps[i].Payload, cancellationToken);
        }
    }

    private async Task WriteCachedEnvelopeAsync(
        Envelope envelope,
        string envelopePath,
        IReadOnlyCollection<EnvelopeItem> minidumps,
        CancellationToken cancellationToken)
    {
        string? envelopeTempPath = null;
        try
        {
            var directory = System.IO.Path.GetDirectoryName(envelopePath)!;
            var eventId = System.IO.Path.GetFileNameWithoutExtension(envelopePath);
            var cachedEnvelope = new Envelope(envelope.Header, envelope.Items.Except(minidumps));
            envelopeTempPath = System.IO.Path.Combine(directory, $"{eventId}.{Guid.NewGuid():N}.tmp");
            await using (var stream = File.Create(envelopeTempPath))
            {
                await cachedEnvelope.SerializeAsync(stream, cancellationToken);
            }
            File.Move(envelopeTempPath, envelopePath);
            envelopeTempPath = null;
        }
        catch
        {
            DeleteTemporaryCacheEnvelope(envelopeTempPath);
            throw;
        }
    }

    private void DeleteTemporaryCacheEnvelope(string? envelopeTempPath)
    {
        if (envelopeTempPath is null || !File.Exists(envelopeTempPath))
        {
            return;
        }

        try
        {
            File.Delete(envelopeTempPath);
        }
        catch (Exception cleanupException)
        {
            this.Log().LogWarning(cleanupException, "Failed to delete temporary crash envelope cache file.");
        }
    }

    private static string GetCacheEventId(Envelope envelope)
    {
        if (!Guid.TryParse(envelope.TryGetEventId(), out var eventId))
        {
            eventId = Guid.NewGuid();
        }

        var eventIdString = eventId.ToString("D");
        envelope.Header["event_id"] = eventIdString;
        return eventIdString;
    }

    private static bool TryMoveEnvelope(Envelope envelope, string envelopePath)
    {
        var sourcePath = envelope.FilePath;
        if (string.IsNullOrWhiteSpace(sourcePath) || !File.Exists(sourcePath))
        {
            return false;
        }

        if (!SamePath(sourcePath, envelopePath))
        {
            var sourceDir = System.IO.Path.GetDirectoryName(sourcePath);
            var envelopeDir = System.IO.Path.GetDirectoryName(envelopePath);
            if (!string.IsNullOrWhiteSpace(sourceDir) &&
                !string.IsNullOrWhiteSpace(envelopeDir) &&
                Directory.Exists(sourceDir) &&
                Guid.TryParse(envelope.TryGetEventId(), out var eventId))
            {
                foreach (var siblingPath in Directory.EnumerateFiles(sourceDir, $"{eventId:D}-*"))
                {
                    var targetPath = System.IO.Path.Combine(envelopeDir, System.IO.Path.GetFileName(siblingPath));
                    if (!SamePath(siblingPath, targetPath))
                    {
                        File.Move(siblingPath, targetPath);
                    }
                }
            }
            File.Move(sourcePath, envelopePath);
        }
        envelope.FilePath = envelopePath;
        return true;
    }

    private bool DeleteEnvelope(Envelope envelope, string? preservedPath = null)
    {
        var envelopePath = envelope.FilePath;
        if (string.IsNullOrWhiteSpace(envelopePath) || SamePath(envelopePath, preservedPath))
        {
            return true;
        }

        var attachmentRefSiblings = GetAttachmentRefSiblings(envelope);

        if (File.Exists(envelopePath))
        {
            try
            {
                File.Delete(envelopePath);
                envelope.FilePath = null;
            }
            catch (Exception e)
            {
                this.Log().LogWarning(e, "Failed to delete consumed crash envelope.");
                return false;
            }
        }
        else
        {
            envelope.FilePath = null;
        }

        foreach (var siblingPath in attachmentRefSiblings)
        {
            DeleteEnvelopeSibling(siblingPath);
        }

        var directory = System.IO.Path.GetDirectoryName(envelopePath);
        if (string.IsNullOrWhiteSpace(directory) ||
            !Directory.Exists(directory) ||
            !Guid.TryParse(envelope.TryGetEventId(), out var eventId))
        {
            return true;
        }

        if (IsCacheDirectory(directory, envelope))
        {
            DeleteEnvelopeSibling(System.IO.Path.Combine(directory, $"{eventId:D}.dmp"));
        }

        foreach (var siblingPath in Directory.EnumerateFiles(directory, $"{eventId:D}-*"))
        {
            DeleteEnvelopeSibling(siblingPath);
        }
        return true;
    }

    private void DeleteEnvelopeSibling(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (Exception e)
        {
            this.Log().LogWarning(e, "Failed to delete crash envelope cache sibling.");
        }
    }

    private static bool IsCacheDirectory(string directory, Envelope envelope)
    {
        try
        {
            return SamePath(directory, envelope.TryGetHeader("cache_dir"));
        }
        catch (ArgumentException)
        {
            return false;
        }
        catch (NotSupportedException)
        {
            return false;
        }
        catch (PathTooLongException)
        {
            return false;
        }
    }

    private static bool SamePath(string? left, string? right)
    {
        if (string.IsNullOrWhiteSpace(left) || string.IsNullOrWhiteSpace(right))
        {
            return false;
        }

        return string.Equals(
            System.IO.Path.GetFullPath(left),
            System.IO.Path.GetFullPath(right),
            OperatingSystem.IsWindows() || OperatingSystem.IsMacOS()
                ? StringComparison.OrdinalIgnoreCase
                : StringComparison.Ordinal);
    }

    private static Feedback? ResolveFeedback()
    {
        var message = Environment.GetEnvironmentVariable("SENTRY_FEEDBACK_MESSAGE");
        var email = Environment.GetEnvironmentVariable("SENTRY_FEEDBACK_EMAIL");
        var name = Environment.GetEnvironmentVariable("SENTRY_FEEDBACK_NAME");
        if (string.IsNullOrWhiteSpace(message) &&
            string.IsNullOrWhiteSpace(email) &&
            string.IsNullOrWhiteSpace(name))
        {
            return null;
        }

        return new Feedback(name, email, message ?? string.Empty);
    }

    private sealed class IndexedProgress(IProgress<TransferProgress> progress, int offset, int count)
        : IProgress<TransferProgress>
    {
        public void Report(TransferProgress value) =>
            progress.Report(value with { Index = offset + value.Index, Count = count });
    }
}
