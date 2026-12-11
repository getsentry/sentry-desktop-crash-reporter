using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Sentry.CrashReporter.Extensions;

namespace Sentry.CrashReporter.Models;

public record EnvelopeException(string? Type, string? Value);
public record FormattedEnvelopeItem(string Header, string Payload);
public record FormattedEnvelope(string Header, List<FormattedEnvelopeItem> Items);
public record GpuCrashSplit(Envelope Crash, Envelope GpuCrash);
public record Attachment(string Filename, byte[] Data)
{
    public EnvelopeItem? Source { get; init; }
    public bool IsMinidump { get; init; }
    public long Size { get; init; } = Data.Length;
    public string? Path { get; init; }
    public string? UploadError { get; init; }
}

public sealed class EnvelopeItem(JsonObject header, byte[] payload)
{
    // https://develop.sentry.dev/sdk/telemetry/attachments/#attachment-placeholders
    private const string AttachmentRefContentType = "application/vnd.sentry.attachment-ref+json";

    public JsonObject Header { get; } = header;
    public byte[] Payload { get; internal set; } = payload;
    public bool IsAttachmentRef => TryGetHeader("content_type") == AttachmentRefContentType;
    internal bool IsUserAttachment { get; private init; }
    public string? UploadError { get; internal set; }

    public long Size =>
        IsAttachmentRef && Header.TryGetPropertyValue("attachment_length", out var node) &&
        node is JsonValue value && value.TryGetValue(out long length)
            ? length
            : Payload.Length;

    public static EnvelopeItem CreateAttachment(string filename, byte[] data)
    {
        var header = new JsonObject
        {
            ["type"] = "attachment",
            ["length"] = data.Length,
            ["filename"] = filename
        };
        return new EnvelopeItem(header, data) { IsUserAttachment = true };
    }

    public static EnvelopeItem CreateAttachmentRef(string path, long length)
    {
        var payload = Encoding.UTF8.GetBytes(new JsonObject { ["path"] = path }.ToJsonString());
        var header = new JsonObject
        {
            ["type"] = "attachment",
            ["content_type"] = AttachmentRefContentType,
            ["length"] = payload.Length,
            ["attachment_length"] = length,
            ["filename"] = System.IO.Path.GetFileName(path)
        };
        return new EnvelopeItem(header, payload) { IsUserAttachment = true };
    }

    public string? TryGetType()
    {
        return TryGetHeader("type");
    }

    public string? TryGetAttachmentRefPath()
    {
        return IsAttachmentRef ? TryParseAsJson()?.TryGetString("path") : null;
    }

    public string? TryGetHeader(string key)
    {
        if (Header.TryGetPropertyValue(key, out var node) && node is JsonValue value &&
            value.TryGetValue(out string? result))
        {
            return result;
        }

        return null;
    }

    public JsonObject? TryParseAsJson()
    {
        try
        {
            return JsonNode.Parse(Payload)?.AsObject();
        }
        catch (JsonException)
        {
            return null;
        }
    }

    public FormattedEnvelopeItem Format(JsonSerializerOptions? options = null)
    {
        options ??= new JsonSerializerOptions { WriteIndented = true };
        var header = Header.ToJsonString(options);
        try
        {
            var json = JsonNode.Parse(Payload);
            var payload = json?.AsObject().ToJsonString(options);
            return new FormattedEnvelopeItem(header, payload ?? string.Empty);
        }
        catch (JsonException)
        {
            const int maxLen = 32;
            var hex = BitConverter.ToString(Payload.Take(maxLen).ToArray()).Replace("-", " ");
            if (Payload.Length > maxLen)
            {
                hex += "...";
            }
            return new FormattedEnvelopeItem(header, hex);
        }
    }

    internal async Task SerializeAsync(
        Stream stream,
        CancellationToken cancellationToken = default)
    {
        var json = Encoding.UTF8.GetBytes(Header.ToJsonString());
        await stream.WriteLineAsync(json.AsMemory(), cancellationToken).ConfigureAwait(false);

        await stream.WriteLineAsync(Payload.AsMemory(), cancellationToken).ConfigureAwait(false);
    }

    internal static async Task<EnvelopeItem> DeserializeAsync(
        Stream stream, CancellationToken cancellationToken = default)
    {
        var buffer = await stream.ReadLineAsync(cancellationToken).ConfigureAwait(false) ??
                     throw new InvalidOperationException("Envelope item is malformed.");
        var header = JsonNode.Parse(buffer)?.AsObject() ?? throw new InvalidOperationException("Envelope item is malformed.");

        if (header.TryGetPropertyValue("length", out var node) && node?.AsValue()?.TryGetValue(out long length) == true)
        {
            var payload = new byte[length];
            var pos = 0;
            while (pos < payload.Length)
            {
                var read = await stream.ReadAsync(payload, pos, payload.Length - pos, cancellationToken).ConfigureAwait(false);
                if (read == 0)
                {
                    throw new InvalidOperationException("Envelope item payload is malformed.");
                }
                pos += read;
            }
            return new EnvelopeItem(header, payload);
        }
        else
        {
            var payload = await stream.ReadLineAsync(cancellationToken).ConfigureAwait(false) ??
                          throw new InvalidOperationException("Envelope item payload is malformed.");
            return new EnvelopeItem(header, Encoding.UTF8.GetBytes(payload));
        }
    }
}

public sealed class Envelope
{
    private readonly List<EnvelopeItem> _items;
    private readonly Lazy<Minidump?> _minidump;
    private Envelope? _source;

    public Envelope(JsonObject header, IEnumerable<EnvelopeItem> items)
    {
        Header = header;
        _items = items.ToList();
        _minidump = new Lazy<Minidump?>(() =>
        {
            var item = _items.FirstOrDefault(i => i.TryGetHeader("attachment_type") == "event.minidump" && !i.IsAttachmentRef);
            return item is not null ? Minidump.FromBytes(item.Payload) : null;
        });
    }

    public string? FilePath { get; internal set; }
    public JsonObject Header { get; }
    public IReadOnlyList<EnvelopeItem> Items => _items;

    public event EventHandler? ItemsChanged;

    public void AddItem(EnvelopeItem item)
    {
        _items.Add(item);
        ItemsChanged?.Invoke(this, EventArgs.Empty);
    }

    public void RemoveItem(EnvelopeItem item)
    {
        if (_items.Remove(item))
        {
            ItemsChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    public void SetPayload(EnvelopeItem item, byte[] payload)
    {
        item.Payload = payload;
        if (item.Header.ContainsKey("length"))
        {
            item.Header["length"] = payload.Length;
        }
        ItemsChanged?.Invoke(this, EventArgs.Empty);
    }

    public void SetUploadError(EnvelopeItem item, string error)
    {
        item.UploadError = error;
        ItemsChanged?.Invoke(this, EventArgs.Empty);
    }

    public string? TryGetDsn()
    {
        return TryGetHeader("dsn");
    }

    public string? TryGetEventId()
    {
        return TryGetHeader("event_id");
    }

    public string? TryGetHeader(string key)
    {
        if (Header.TryGetPropertyValue(key, out var node) && node is JsonValue value &&
            value.TryGetValue(out string? result))
        {
            return result;
        }

        return null;
    }

    public EnvelopeItem? TryGetEvent()
    {
        return Items.FirstOrDefault(i => i.TryGetType() == "event");
    }

    public Minidump? TryGetMinidump() => _minidump.Value;

    public List<Attachment> TryGetAttachments()
    {
        return Items
            .Where(s => s.TryGetType() == "attachment")
            .Select(s => new Attachment(s.Header.TryGetString("filename") ?? string.Empty, s.Payload)
            {
                Source = s,
                IsMinidump = s.TryGetHeader("attachment_type") == "event.minidump",
                Size = s.Size,
                Path = TryGetAttachmentRefPath(s),
                UploadError = s.UploadError
            })
            .Where(a => !string.IsNullOrEmpty(a.Filename))
            .ToList();
    }

    // a bare filename is relative to the envelope file, or the source file of a split envelope,
    // and other paths are accepted only for user attachments
    public string? TryGetAttachmentRefPath(EnvelopeItem item)
    {
        var path = item.TryGetAttachmentRefPath();
        if (string.IsNullOrEmpty(path) || System.IO.Path.IsPathFullyQualified(path))
        {
            return item.IsUserAttachment ? path : null;
        }

        var directory = System.IO.Path.GetDirectoryName((_source ?? this).FilePath);
        return System.IO.Path.GetFileName(path) == path && !string.IsNullOrEmpty(directory)
            ? System.IO.Path.Combine(directory, path)
            : null;
    }

    public GpuCrashSplit? TrySplitGpuCrash()
    {
        var gpuItems = Items
            .Select(item => (Item: item, Type: TryGetGpuCrashAttachmentType(item)))
            .Where(i => i.Type is not null)
            .ToList();
        if (gpuItems.All(i => i.Type != "event.nv_gpudmp") ||
            Items.All(i => i.TryGetHeader("attachment_type") != "event.minidump") ||
            TryGetEvent() is not { } eventItem ||
            eventItem.TryParseAsJson() is not { } payload)
        {
            return null;
        }

        var eventId = DeriveGpuCrashEventId(TryGetEventId() ?? payload.TryGetString("event_id"));
        payload["event_id"] = eventId;
        payload.Remove("exception");
        payload.Remove("threads");
        payload.Remove("debug_meta");
        var payloadBytes = Encoding.UTF8.GetBytes(payload.ToJsonString());

        var eventHeader = eventItem.Header.DeepClone().AsObject();
        if (eventHeader.ContainsKey("length"))
        {
            eventHeader["length"] = payloadBytes.Length;
        }

        var header = Header.DeepClone().AsObject();
        header["event_id"] = eventId;

        var gpuCrashItems = gpuItems.Select(i =>
        {
            var itemHeader = i.Item.Header.DeepClone().AsObject();
            itemHeader["attachment_type"] = i.Type;
            return new EnvelopeItem(itemHeader, i.Item.Payload);
        });

        return new GpuCrashSplit(
            new Envelope(Header, Items.Except(gpuItems.Select(i => i.Item))) { _source = this },
            new Envelope(header, gpuCrashItems.Prepend(new EnvelopeItem(eventHeader, payloadBytes))) { _source = this });
    }

    // derived from the crash event ID so that resubmitting the same crash is deduplicated
    private static string DeriveGpuCrashEventId(string? crashEventId)
    {
        if (!Guid.TryParse(crashEventId, out var crashGuid))
        {
            return Guid.NewGuid().ToString("D");
        }

        var hash = SHA256.HashData(Encoding.UTF8.GetBytes($"gpu_crash:{crashGuid:N}"));
        return new Guid(hash.AsSpan(0, 16)).ToString("D");
    }

    private static string? TryGetGpuCrashAttachmentType(EnvelopeItem item)
    {
        if (item.TryGetType() != "attachment")
        {
            return null;
        }

        var attachmentType = item.TryGetHeader("attachment_type");
        if (attachmentType is "event.nv_gpudmp" or "event.nv_shader_debug")
        {
            return attachmentType;
        }

        // Crashpad does not preserve attachment types
        return System.IO.Path.GetExtension(item.TryGetHeader("filename"))?.ToLowerInvariant() switch
        {
            ".nv-gpudmp" => "event.nv_gpudmp",
            ".nvdbg" => "event.nv_shader_debug",
            _ => null
        };
    }

    public EnvelopeException? TryGetException()
    {
        var payload = TryGetEvent()?.TryParseAsJson();
        var os = payload?.TryGetString("contexts.os.name");

        if (payload?.TryGetProperty("exception.values")?.AsArray().FirstOrDefault()?.AsObject() is { } inproc)
        {
            return new EnvelopeException(inproc.TryGetString("type"), inproc.TryGetString("value"));
        }

        if (TryGetStream<Minidump.ExceptionStream>(Minidump.StreamTypes.Exception) is { } minidump)
        {
            var code = minidump.ExceptionRec.Code.AsExceptionCode(os ?? string.Empty);
            return new EnvelopeException(code?.Type, code?.Value);
        }

        return null;
    }

    public uint? TryGetCrashedThreadId()
    {
        return TryGetStream<Minidump.ExceptionStream>(Minidump.StreamTypes.Exception)?.ThreadId;
    }

    public Minidump.StacktraceStream? TryGetStacktrace()
    {
        return TryGetStream<Minidump.StacktraceStream>(Minidump.StreamTypes.SentryStacktrace);
    }

    public Minidump.ModuleList? TryGetModuleList()
    {
        return TryGetStream<Minidump.ModuleList>(Minidump.StreamTypes.ModuleList);
    }

    private T? TryGetStream<T>(Minidump.StreamTypes type) where T : class
    {
        try
        {
            return TryGetMinidump()?.Streams
                .Where(s => s.StreamType == type)
                .Select(s => (T)s.Data)
                .FirstOrDefault();
        }
        catch
        {
            return null;
        }
    }

    public FormattedEnvelope Format(JsonSerializerOptions? options = null)
    {
        options ??= new JsonSerializerOptions { WriteIndented = true };
        var header = Header.ToJsonString(options);

        var items = new List<FormattedEnvelopeItem>();
        foreach (var item in Items)
        {
            items.Add(item.Format(options));
        }

        return new FormattedEnvelope(header, items);
    }

    public async Task SerializeAsync(
        Stream stream,
        CancellationToken cancellationToken = default)
    {
        var json = Encoding.UTF8.GetBytes(Header.ToJsonString());
        await stream.WriteLineAsync(json.AsMemory(), cancellationToken).ConfigureAwait(false);

        foreach (var item in Items)
        {
            await item.SerializeAsync(stream, cancellationToken).ConfigureAwait(false);
        }
    }

    public static async Task<Envelope> FromStorageFileAsync(
        IStorageFile storageFile,
        CancellationToken cancellationToken = default)
    {
        await using var stream = await storageFile.OpenStreamForReadAsync();
        var envelope = await DeserializeAsync(stream, cancellationToken);
        envelope.FilePath = storageFile.Path;
        return envelope;
    }

    public static async Task<Envelope> FromFileStreamAsync(
        FileStream fileStream,
        CancellationToken cancellationToken = default)
    {
        var envelope = await DeserializeAsync(fileStream, cancellationToken);
        envelope.FilePath = fileStream.Name;
        return envelope;
    }

    public static async Task<Envelope> DeserializeAsync(
        Stream stream,
        CancellationToken cancellationToken = default)
    {
        var buffer = await stream.ReadLineAsync(cancellationToken).ConfigureAwait(false) ??
                     throw new InvalidOperationException("Envelope header is malformed.");
        var header = JsonNode.Parse(buffer)?.AsObject() ?? throw new InvalidOperationException("Envelope header is malformed.");

        var items = new List<EnvelopeItem>();
        while (stream.Position < stream.Length)
        {
            var item = await EnvelopeItem.DeserializeAsync(stream, cancellationToken).ConfigureAwait(false);
            items.Add(item);
            await stream.ConsumeEmptyLinesAsync(cancellationToken);
        }

        return new Envelope(header, items);
    }

    public static Envelope FromJson(JsonObject header, IEnumerable<(JsonObject Header, JsonObject Payload)> items)
    {
        var envelopeItems = items.Select(item => new EnvelopeItem(item.Header, Encoding.UTF8.GetBytes(item.Payload.ToJsonString())));
        return new Envelope(header, envelopeItems.ToList());
    }
}

internal static class StreamExtensions
{
    private const byte NewLine = (byte)'\n';

    public static async Task<string?> ReadLineAsync(this Stream stream, CancellationToken cancellationToken = default)
    {
        var line = new List<byte>();
        var buffer = new byte[1];
        while (true)
        {
            var read = await stream.ReadAsync(buffer, 0, 1, cancellationToken).ConfigureAwait(false);
            if (read == 0 || buffer[0] == NewLine)
            {
                break;
            }
            line.Add(buffer[0]);
        }
        return Encoding.UTF8.GetString(line.ToArray());
    }

    public static async Task WriteLineAsync(this Stream stream, ReadOnlyMemory<byte> line, CancellationToken cancellationToken = default)
    {
        await stream.WriteAsync(line, cancellationToken).ConfigureAwait(false);
        await stream.WriteAsync(new byte[] { NewLine }, cancellationToken).ConfigureAwait(false);
    }

    public static async Task ConsumeEmptyLinesAsync(this Stream stream, CancellationToken cancellationToken = default)
    {
        while (await stream.PeekAsync(cancellationToken) == NewLine)
        {
            await stream.ReadLineAsync(cancellationToken).ConfigureAwait(false);
        }
    }

    public static async Task<int> PeekAsync(this Stream stream, CancellationToken cancellationToken = default)
    {
        var pos = stream.Position;
        var buffer = new byte[1];
        var read = await stream.ReadAsync(buffer, 0, 1, cancellationToken).ConfigureAwait(false);
        stream.Position = pos;
        return read == 0 ? -1 : buffer[0];
    }
}
