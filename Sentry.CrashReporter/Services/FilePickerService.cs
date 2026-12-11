using Windows.Storage.Pickers;

namespace Sentry.CrashReporter.Services;

public interface IFilePickerService
{
    Task<IReadOnlyList<EnvelopeItem>> PickFilesAsync();
}

public class FilePickerService : IFilePickerService
{
    // https://develop.sentry.dev/sdk/telemetry/attachments/upload/
    private const long LargeAttachmentSize = 100 * 1024 * 1024;

    public async Task<IReadOnlyList<EnvelopeItem>> PickFilesAsync()
    {
        var picker = new FileOpenPicker { ViewMode = PickerViewMode.List };
        picker.FileTypeFilter.Add("*");

        IReadOnlyList<StorageFile>? files;
        try
        {
            files = await picker.PickMultipleFilesAsync();
        }
        // TODO: remove (https://github.com/unoplatform/uno/issues/23071)
        catch (AccessViolationException)
        {
            return Array.Empty<EnvelopeItem>();
        }

        if (files is null || files.Count == 0)
        {
            return Array.Empty<EnvelopeItem>();
        }

        var result = new List<EnvelopeItem>(files.Count);
        foreach (var file in files)
        {
            var length = new FileInfo(file.Path).Length;
            if (length >= LargeAttachmentSize)
            {
                result.Add(EnvelopeItem.CreateAttachmentRef(file.Path, length));
                continue;
            }

            await using var stream = await file.OpenStreamForReadAsync();
            using var ms = new MemoryStream();
            await stream.CopyToAsync(ms);
            result.Add(EnvelopeItem.CreateAttachment(file.Name, ms.ToArray()));
        }
        return result;
    }
}
