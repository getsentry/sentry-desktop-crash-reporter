using Sentry.CrashReporter.Services;
using Path = System.IO.Path;

namespace Sentry.CrashReporter.ViewModels;

public partial class AttachmentViewModel : ReactiveObject
{
    private readonly IFilePickerService _filePicker;
    [Reactive] private Envelope? _envelope;
    [ObservableAsProperty] public partial List<Attachment>? Attachments { get; }
    private readonly IObservable<bool> _canAdd;

    public AttachmentViewModel(IFilePickerService? filePicker = null)
    {
        _filePicker = filePicker ?? App.Services.GetRequiredService<IFilePickerService>();

        var envelopes = this.WhenAnyValue(x => x.Envelope)
            .Select(env => env is null
                ? Observable.Return<Envelope?>(null)
                : Observable.FromEventPattern(
                        h => env.ItemsChanged += h,
                        h => env.ItemsChanged -= h)
                    .Select(_ => (Envelope?)env)
                    .StartWith(env));
        _attachmentsHelper = Observable.Switch(envelopes)
            .Select(env => env?.TryGetAttachments())
            .ToProperty(this, x => x.Attachments);

        _canAdd = this.WhenAnyValue(x => x.Envelope).Select(env => env is not null);
        AddCommand.ThrownExceptions.Subscribe(e => this.Log().LogWarning(e, "Failed to add attachments."));
    }

    public async Task Launch(Attachment attachment)
    {
        var filePath = attachment.Path;
        if (filePath is null)
        {
            filePath = Path.Combine(Path.GetTempPath(), attachment.Filename);
            await File.WriteAllBytesAsync(filePath, attachment.Data);
        }
        await Launcher.LaunchUriAsync(new Uri(filePath, UriKind.Absolute));
    }

    public void Remove(Attachment attachment)
    {
        if (attachment.IsMinidump || attachment.Source is null)
        {
            return;
        }
        Envelope?.RemoveItem(attachment.Source);
    }

    [ReactiveCommand(CanExecute = nameof(_canAdd))]
    private async Task Add()
    {
        if (Envelope is null)
        {
            return;
        }
        var items = await _filePicker.PickFilesAsync();
        foreach (var item in items)
        {
            Envelope.AddItem(item);
        }
    }
}
