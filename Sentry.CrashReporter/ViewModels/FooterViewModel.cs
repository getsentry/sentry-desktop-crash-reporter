using Sentry.CrashReporter.Services;
using Sentry.CrashReporter.Controls;
using System.Reactive;
using Path = System.IO.Path;

namespace Sentry.CrashReporter.ViewModels;

public enum FooterStatus
{
    Empty,
    Normal,
    Busy,
    Error
}

public partial class FooterViewModel : ReactiveObject
{
    private readonly ICrashReporter _reporter;
    private readonly IWindowService _window;
    private readonly ICacheService _cache;
    private readonly IClipboardService _clipboard;
    private CancellationTokenSource? _submitCts;
    [Reactive] private Envelope? _envelope;
    [ObservableAsProperty] public partial string? Dsn { get; }
    [ObservableAsProperty] public partial string? EventId { get; }
    [ObservableAsProperty] public partial string? ShortEventId { get; }
    [ObservableAsProperty] public partial string? StatusText { get; }
    [ObservableAsProperty] private string[] _statusIcons = [];
    [ObservableAsProperty] public partial string? CacheDirectory { get; }
    [ObservableAsProperty] public partial bool CanCache { get; }
    [Reactive] private CacheKeep _cacheKeep;
    [Reactive] private bool _canResetCacheKeep;
    [Reactive] private int _cacheKeepIndex;
    [ObservableAsProperty] public partial bool IsSubmitting { get; }
    [Reactive] private bool _isSubmitted;
    [Reactive] private double _progress;
    [Reactive] private TransferProgress? _transfer;
    private readonly IObservable<bool> _canSubmit;
    [Reactive] private string? _errorMessage;
    [ObservableAsProperty] public partial FooterStatus Status { get; }

    public ReactiveCommand<Unit, string?> CopyEventIdCommand { get; }
    public ReactiveCommand<CacheKeep, Unit> SetCacheKeepCommand { get; }
    public ReactiveCommand<Unit, Unit> ResetCacheKeepCommand { get; }
    public ReactiveCommand<Unit, Unit> OpenCacheDirectoryCommand { get; }

    public FooterViewModel(
        ICrashReporter? reporter = null,
        IWindowService? windowService = null,
        ICacheService? cache = null,
        IClipboardService? clipboardService = null)
    {
        _reporter = reporter ?? App.Services.GetRequiredService<ICrashReporter>();
        _window = windowService ?? App.Services.GetRequiredService<IWindowService>();
        _cache = cache ?? App.Services.GetRequiredService<ICacheService>();
        _clipboard = clipboardService ?? App.Services.GetRequiredService<IClipboardService>();

        CacheKeep = _reporter.EffectiveCacheKeep;
        CanResetCacheKeep = _cache.CacheKeep is not null;
        CacheKeepIndex = CacheKeepToIndex(CacheKeep);

        _dsnHelper = this.WhenAnyValue(x => x.Envelope,  e => e?.TryGetDsn())
            .ToProperty(this, x => x.Dsn);

        _eventIdHelper = this.WhenAnyValue(x => x.Envelope, e => e?.TryGetEventId())
            .ToProperty(this, x => x.EventId);

        _shortEventIdHelper = this.WhenAnyValue(x => x.EventId)
            .Select(eventId => eventId?.Replace("-", string.Empty)[..8])
            .ToProperty(this, x => x.ShortEventId);

        _cacheDirectoryHelper = this.WhenAnyValue(x => x.Envelope)
            .Select(e => e?.TryGetHeader("cache_dir"))
            .ToProperty(this, x => x.CacheDirectory);

        _canCacheHelper = this.WhenAnyValue(x => x.CacheDirectory)
            .Select(cacheDirectory => !string.IsNullOrWhiteSpace(cacheDirectory))
            .ToProperty(this, x => x.CanCache);

        _statusTextHelper = this.WhenAnyValue(x => x.ShortEventId)
            .Select(eventId => eventId ?? string.Empty)
            .ToProperty(this, x => x.StatusText);

        _statusIconsHelper = this.WhenAnyValue(
                x => x.CanCache,
                x => x.CacheKeep,
                (canCache, cacheKeep) => canCache ? new[] { GetCacheIcon(cacheKeep) } : Array.Empty<string>())
            .ToProperty(this, x => x.StatusIcons);

        this.WhenAnyValue(x => x.CacheKeep)
            .Subscribe(cacheKeep =>
            {
                var cacheKeepIndex = CacheKeepToIndex(cacheKeep);
                if (CacheKeepIndex != cacheKeepIndex)
                {
                    CacheKeepIndex = cacheKeepIndex;
                }
            });

        this.WhenAnyValue(x => x.CacheKeepIndex)
            .Skip(1)
            .Where(index => index >= 0)
            .Select(IndexToCacheKeep)
            .Subscribe(SetCacheKeep);

        _canSubmit = this.WhenAnyValue(x => x.Dsn, x => x.IsSubmitted,
            (dsn, isSubmitted) => !string.IsNullOrWhiteSpace(dsn) && !isSubmitted);
        var canCopyEventId = this.WhenAnyValue(x => x.EventId)
            .Select(eventId => !string.IsNullOrWhiteSpace(eventId));
        var canOpenCacheDirectory = this.WhenAnyValue(x => x.CacheDirectory)
            .Select(cacheDirectory => !string.IsNullOrWhiteSpace(cacheDirectory));
        var canResetCacheKeep = this.WhenAnyValue(x => x.CanResetCacheKeep);

        CopyEventIdCommand = ReactiveCommand.Create(CopyEventId, canCopyEventId);
        SetCacheKeepCommand = ReactiveCommand.Create<CacheKeep>(SetCacheKeep);
        ResetCacheKeepCommand = ReactiveCommand.Create(ResetCacheKeep, canResetCacheKeep);
        OpenCacheDirectoryCommand = ReactiveCommand.CreateFromTask(OpenCacheDirectory, canOpenCacheDirectory);

        _isSubmittingHelper = SubmitCommand.IsExecuting
            .ToProperty(this, x => x.IsSubmitting);

        _statusHelper = this.WhenAnyValue(
                x => x.EventId,
                x => x.IsSubmitting,
                x => x.ErrorMessage,
                (eventId, isSubmitting, errorMessage) =>
                {
                    if (isSubmitting) return FooterStatus.Busy;
                    if (!string.IsNullOrEmpty(errorMessage)) return FooterStatus.Error;
                    if (!string.IsNullOrEmpty(eventId)) return FooterStatus.Normal;
                    return FooterStatus.Empty;
                })
            .ToProperty(this, x => x.Status);
    }

    private static string GetCacheIcon(CacheKeep cacheKeep) =>
        cacheKeep switch
        {
            CacheKeep.None => FA.FileCircleXmark,
            CacheKeep.Always => FA.FileCircleCheck,
            _ => FA.FileCircleExclamation
        };

    private static int CacheKeepToIndex(CacheKeep cacheKeep) =>
        cacheKeep switch
        {
            CacheKeep.None => 0,
            CacheKeep.Always => 2,
            _ => 1
        };

    private static CacheKeep IndexToCacheKeep(int index) =>
        index switch
        {
            0 => CacheKeep.None,
            2 => CacheKeep.Always,
            _ => CacheKeep.Offline
        };

    private void SetCacheKeep(CacheKeep cacheKeep)
    {
        var hasOverride = _cache.CacheKeep is not null || cacheKeep != _reporter.EffectiveCacheKeep;
        _cache.CacheKeep = hasOverride ? cacheKeep : null;
        CanResetCacheKeep = hasOverride;
        CacheKeep = cacheKeep;
    }

    private void ResetCacheKeep()
    {
        _cache.CacheKeep = null;
        CanResetCacheKeep = _cache.CacheKeep is not null;
        CacheKeep = _reporter.EffectiveCacheKeep;
    }

    private string? CopyEventId()
    {
        var eventId = EventId;
        if (string.IsNullOrWhiteSpace(eventId))
        {
            return null;
        }

        _clipboard.SetText(eventId);
        return eventId;
    }

    private async Task OpenCacheDirectory()
    {
        var cacheDirectory = CacheDirectory;
        if (string.IsNullOrWhiteSpace(cacheDirectory))
        {
            return;
        }

        var fullPath = Path.GetFullPath(cacheDirectory);
        System.IO.Directory.CreateDirectory(fullPath);
        await Launcher.LaunchUriAsync(new Uri(fullPath, UriKind.Absolute));
    }

    [ReactiveCommand(CanExecute = nameof(_canSubmit))]
    private async Task Submit()
    {
        ErrorMessage = null;
        Progress = 0;
        Transfer = null;
        _submitCts?.Dispose();
        _submitCts = new CancellationTokenSource();
        var submitCts = _submitCts;
        _window.SetClosable(false);
        try
        {
            var progress = new Progress<TransferProgress>(value =>
            {
                Transfer = value;
                Progress = value.Length > 0 ? Math.Clamp(100.0 * value.Transferred / value.Length, 0, 100) : 0;
            });
            var uploadErrors = await _reporter.SubmitAsync(_envelope!, progress: progress, cancellationToken: submitCts.Token);
            IsSubmitted = true;
            if (uploadErrors.Length > 0)
            {
                foreach (var uploadError in uploadErrors)
                {
                    _envelope!.SetUploadError(uploadError.Item, uploadError.Exception.Message);
                }
                ErrorMessage = uploadErrors[0].Exception.Message;
                _window.SetClosable(true);
                return;
            }
            Progress = 100;
            await Task.Yield();
            _window.Close();
        }
        catch (OperationCanceledException)
        {
            _window.SetClosable(App.CanClose);
        }
        catch (Exception e)
        {
            ErrorMessage = e.Message;
            // Submit failed (e.g. offline), allow closing
            _window.SetClosable(true);
        }
        finally
        {
            if (ReferenceEquals(_submitCts, submitCts))
            {
                submitCts.Dispose();
                _submitCts = null;
            }
        }
    }

    [ReactiveCommand]
    private async Task Cancel()
    {
        if (IsSubmitting)
        {
            _submitCts?.Cancel();
            return;
        }

        if (_envelope is not null)
        {
            await _reporter.CacheAsync(_envelope);
        }

        _window.Close();
    }
}
