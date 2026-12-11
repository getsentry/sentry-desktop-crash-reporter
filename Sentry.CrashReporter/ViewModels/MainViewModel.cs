using System.Text;
using System.Text.Json.Nodes;
using Sentry.CrashReporter.Extensions;
using Sentry.CrashReporter.Services;
using Sentry.CrashReporter.Views;

namespace Sentry.CrashReporter.ViewModels;

public partial class MainViewModel : ReactiveObject, ILoadable
{
    [Reactive] private Envelope? _envelope;
    [Reactive] private bool _isExecuting;
    [Reactive] private int _selectedIndex;
    [Reactive] private Exception? _error;
    [ObservableAsProperty] public partial EnvelopeItem? Event { get; }
    [ObservableAsProperty] public partial JsonObject? Payload { get; }
    [ObservableAsProperty] public partial JsonObject? User { get; }
    [ObservableAsProperty] public partial JsonObject? Tags { get; }
    [ObservableAsProperty] public partial JsonObject? Contexts { get; }
    [ObservableAsProperty] public partial JsonObject? Extra { get; }
    [ObservableAsProperty] public partial JsonObject? Sdk { get; }
    [ObservableAsProperty] public partial List<Attachment>? Attachments { get; }
    [ObservableAsProperty] public partial bool HasStacktrace { get; }
    [ObservableAsProperty] public partial int TagCount { get; }
    [ObservableAsProperty] public partial int AttachmentCount { get; }

    public event EventHandler? IsExecutingChanged;

    public MainViewModel(ICrashReporter? reporter = null, IWindowService? windowService = null,
        AppConfig? config = null)
    {
        reporter ??= App.Services.GetRequiredService<ICrashReporter>();
        windowService ??= App.Services.GetRequiredService<IWindowService>();
        config ??= App.Services.GetRequiredService<AppConfig>();
        windowService.Closing += async () =>
        {
            if (Envelope is not null)
            {
                await reporter.CacheAsync(Envelope);
            }
        };

        this.WhenAnyValue(x => x.IsExecuting)
            .Subscribe(x => IsExecutingChanged?.Invoke(this, EventArgs.Empty));

        _eventHelper = this.WhenAnyValue(x => x.Envelope)
            .Select(envelope => envelope?.TryGetEvent())
            .ToProperty(this, x => x.Event);

        _payloadHelper = this.WhenAnyValue(x => x.Event)
            .Select(ev => ev?.TryParseAsJson())
            .ToProperty(this, x => x.Payload);

        _userHelper = this.WhenAnyValue(x => x.Payload)
            .Select(payload => payload?.TryGetProperty("user")?.AsObject())
            .ToProperty(this, x => x.User);

        _tagsHelper = this.WhenAnyValue(x => x.Payload)
            .Select(payload => payload?.TryGetProperty("tags") switch
            {
                JsonObject tags => tags,
                null when payload is not null => new JsonObject(),
                _ => null
            })
            .ToProperty(this, x => x.Tags);

        _contextsHelper = this.WhenAnyValue(x => x.Payload)
            .Select(payload => payload?.TryGetProperty("contexts")?.AsFlatObject())
            .ToProperty(this, x => x.Contexts);

        _extraHelper = this.WhenAnyValue(x => x.Payload)
            .Select(payload => payload?.TryGetProperty("extra")?.AsFlatObject())
            .ToProperty(this, x => x.Extra);

        _sdkHelper = this.WhenAnyValue(x => x.Payload)
            .Select(payload => payload?.TryGetProperty("sdk")?.AsFlatObject())
            .ToProperty(this, x => x.Sdk);

        _attachmentsHelper = this.WhenAnyValue(x => x.Envelope)
            .Select(envelope => envelope?.TryGetAttachments())
            .ToProperty(this, x => x.Attachments);

        _hasStacktraceHelper = this.WhenAnyValue(x => x.Envelope)
            .Select(envelope =>
            {
                if (envelope?.TryGetStacktrace() is not null) return true;
                var payload = envelope?.TryGetEvent()?.TryParseAsJson();
                if (payload?.TryGetProperty("threads.values") is JsonArray { Count: > 0 }) return true;
                return payload?.TryGetProperty("exception.values") is JsonArray exceptions &&
                       exceptions.OfType<JsonObject>().Any(ex =>
                           ex.TryGetProperty("stacktrace.frames") is JsonArray { Count: > 0 });
            })
            .ToProperty(this, x => x.HasStacktrace);

        var envelopes = this.WhenAnyValue(x => x.Envelope)
            .Select(env => env is null
                ? Observable.Return<Envelope?>(null)
                : Observable.FromEventPattern(
                        h => env.ItemsChanged += h,
                        h => env.ItemsChanged -= h)
                    .Select(_ => (Envelope?)env)
                    .StartWith(env));
        var changes = Observable.Switch(envelopes);

        // Tags are edited in place
        _tagCountHelper = this.WhenAnyValue(x => x.Tags)
            .CombineLatest(changes, (tags, _) => tags?.Count ?? 0)
            .ToProperty(this, x => x.TagCount);

        _attachmentCountHelper = changes
            .Select(env => env?.TryGetAttachments().Count ?? 0)
            .ToProperty(this, x => x.AttachmentCount);

        // Select the initial view from the properties that decide view availability. This also runs
        // without an envelope, so a configured view without data is never selected.
        this.WhenAnyValue(x => x.Tags, x => x.Contexts, x => x.Extra, x => x.Sdk, x => x.User,
                x => x.Attachments, x => x.HasStacktrace)
            .Subscribe(_ => SelectInitialView(config));

        IsExecuting = true;

        Observable.FromAsync(() => reporter.LoadAsync())
            .ObserveOn(RxApp.MainThreadScheduler)
            .Subscribe(
                onNext: value =>
                {
                    Envelope = value;
                    Error = null;
                    IsExecuting = false;
                    // Can't submit without a DSN, allow closing
                    if (string.IsNullOrWhiteSpace(value?.TryGetDsn()))
                    {
                        windowService.SetClosable(true);
                    }
                },
                onError: ex =>
                {
                    Error = ex;
                    IsExecuting = false;
                    // Can't submit, allow closing
                    windowService.SetClosable(true);
                });
    }

    [ReactiveCommand]
    private void UpdateTags()
    {
        if (Envelope is null || Event is null || Payload is null || Tags is null)
        {
            return;
        }

        if (Tags.Parent is null)
        {
            Payload["tags"] = Tags;
        }

        Envelope.SetPayload(Event, Encoding.UTF8.GetBytes(Payload.ToJsonString()));
    }

    [ReactiveCommand]
    private void UpdateUser()
    {
        if (Envelope is null || Event is null || Payload is null || User is null)
        {
            return;
        }

        Envelope.SetPayload(Event, Encoding.UTF8.GetBytes(Payload.ToJsonString()));
    }

    // The first view with data, in the configured order
    private void SelectInitialView(AppConfig config)
    {
        var views = MainPage.GetViews(config);
        SelectedIndex = Enumerable.Range(0, views.Length)
            .Where(i => views[i].IsAvailable(this))
            .DefaultIfEmpty(SelectedIndex)
            .First();
    }
}
