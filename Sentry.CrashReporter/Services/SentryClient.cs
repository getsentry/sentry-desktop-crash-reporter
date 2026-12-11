using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using Sentry.CrashReporter.Extensions;

namespace Sentry.CrashReporter.Services;

public record TransferProgress(int Index, int Count, long Transferred, long Length);

public record UploadError(EnvelopeItem Item, HttpRequestException Exception);

public interface ISentryClient
{
    // returns the attachments that failed to upload, the envelope is sent without them
    public Task<UploadError[]> SubmitEnvelopeAsync(string dsn, Envelope envelope, IProgress<TransferProgress>? progress = null, CancellationToken cancellationToken = default);
}

public class SentryClient(IHttpClientFactory httpClientFactory) : ISentryClient
{
    public async Task<UploadError[]> SubmitEnvelopeAsync(string dsn, Envelope envelope, IProgress<TransferProgress>? progress = null, CancellationToken cancellationToken = default)
    {
        // <scheme>://<key>@<host>:<port>/<project-id> ->
        // <scheme>://<host>:<port>/api/<project-id>/envelope
        var uri = new Uri(dsn);
        var projectId = uri.LocalPath.Trim('/');
        var uriBuilder = new UriBuilder()
        {
            Scheme = uri.Scheme,
            Host = uri.Host,
            Port = uri.Port,
            Path = $"/api/{projectId}/envelope/"
        };

        using var httpClient = httpClientFactory.CreateClient(nameof(SentryClient));

        UploadError[] uploadErrors = [];
        var count = GetTransferCount(envelope);
        if (count > 1)
        {
            (envelope, uploadErrors) = await UploadAttachmentRefsAsync(httpClient, uri, envelope, count, progress, cancellationToken)
                .ConfigureAwait(false);
        }

        var stream = new MemoryStream();
        await envelope.SerializeAsync(stream, cancellationToken).ConfigureAwait(false);
        await stream.FlushAsync(cancellationToken).ConfigureAwait(false);
        stream.Seek(0, SeekOrigin.Begin);

        var index = count - 1;
        progress?.Report(new TransferProgress(index, count, 0, stream.Length));
        var request = new HttpRequestMessage(HttpMethod.Post, uriBuilder.Uri)
        {
            Content = new ProgressStreamContent(stream,
                bytes => progress?.Report(new TransferProgress(index, count, bytes, stream.Length)))
        };
        using var response = await httpClient.SendAsync(request, cancellationToken).ConfigureAwait(false);

        if (response.StatusCode == HttpStatusCode.TooManyRequests)
        {
            // Relay still accepts the envelope and simply drops the rate-limited items, so a
            // 429 is a successful submit from our side. Log it and return so the report counts
            // as sent (and the window closes) instead of failing the whole submission.
            this.Log().LogInformation("Envelope accepted with rate limiting (HTTP 429).");
            return uploadErrors;
        }

        response.EnsureSuccessStatusCode();

        var content = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
        this.Log().LogInformation(content);
        return uploadErrors;
    }

    // https://develop.sentry.dev/sdk/telemetry/attachments/upload/
    private async Task<(Envelope, UploadError[])> UploadAttachmentRefsAsync(
        HttpClient httpClient,
        Uri dsn,
        Envelope envelope,
        int count,
        IProgress<TransferProgress>? progress,
        CancellationToken cancellationToken)
    {
        var index = 0;
        var items = new List<EnvelopeItem>();
        var errors = new List<UploadError>();
        foreach (var item in envelope.Items)
        {
            var path = envelope.TryGetAttachmentRefPath(item);
            if (path is null)
            {
                items.Add(item);
                continue;
            }

            var transfer = index++;
            EnvelopeItem? placeholder = null;
            try
            {
                placeholder = await UploadAttachmentAsync(httpClient, dsn, item, path,
                    (bytes, length) => progress?.Report(new TransferProgress(transfer, count, bytes, length)),
                    cancellationToken).ConfigureAwait(false);
            }
            catch (HttpRequestException e) when (e.StatusCode is { } status && !IsRetryable(status))
            {
                errors.Add(new UploadError(item, e));
            }
            if (placeholder is null)
            {
                this.Log().LogWarning($"Failed to upload attachment {item.TryGetHeader("filename")}.");
            }
            items.Add(placeholder ?? item);
        }
        return (new Envelope(envelope.Header, items), [.. errors]);
    }

    private async Task<EnvelopeItem?> UploadAttachmentAsync(
        HttpClient httpClient,
        Uri dsn,
        EnvelopeItem item,
        string path,
        Action<long, long>? progress,
        CancellationToken cancellationToken)
    {
        var file = new FileInfo(path);
        if (!file.Exists || file.Length == 0)
        {
            return null;
        }

        progress?.Invoke(0, file.Length);
        var metadata = new JsonObject { ["attachment_type"] = item.TryGetHeader("attachment_type") ?? "event.attachment" };
        var create = CreateUploadRequest(HttpMethod.Post, GetUploadUri(dsn), dsn);
        create.Headers.Add("Upload-Length", file.Length.ToString(CultureInfo.InvariantCulture));
        create.Headers.Add("Upload-Metadata", $"sentry {Convert.ToBase64String(Encoding.UTF8.GetBytes(metadata.ToJsonString()))}");
        using var created = await httpClient.SendAsync(create, cancellationToken).ConfigureAwait(false);
        if (created.StatusCode != HttpStatusCode.Created || GetHeader(created, "Location") is not { } location)
        {
            created.EnsureSuccessStatusCode();
            return null;
        }

        var uploadUri = new Uri(GetUploadUri(dsn), location);
        var chunkSize = GetChunkSize(created, file.Length);
        long offset = 0;
        while (true)
        {
            var start = offset;
            var length = Math.Min(chunkSize, file.Length - start);
            var patch = CreateUploadRequest(HttpMethod.Patch, uploadUri, dsn);
            patch.Headers.Add("Upload-Offset", start.ToString(CultureInfo.InvariantCulture));
            patch.Content = new FileChunkContent(path, start, length,
                bytes => progress?.Invoke(start + bytes, file.Length));
            patch.Content.Headers.ContentType = new MediaTypeHeaderValue("application/offset+octet-stream");
            using var patched = await httpClient.SendAsync(patch, cancellationToken).ConfigureAwait(false);

            // an empty PATCH retrieves the final location of a complete upload
            var next = patched.StatusCode == HttpStatusCode.NoContent ? GetLongHeader(patched, "Upload-Offset") : null;
            if ((next > offset && next <= file.Length) || (next == offset && length == 0))
            {
                offset = next.Value;
                if (offset == file.Length)
                {
                    return GetHeader(patched, "Location") is { } final ? CreatePlaceholder(item, final) : null;
                }
                continue;
            }

            // resume from the server's offset after a failed or inconclusive PATCH
            using var head = await httpClient.SendAsync(CreateUploadRequest(HttpMethod.Head, uploadUri, dsn),
                cancellationToken).ConfigureAwait(false);
            var current = head.IsSuccessStatusCode ? GetLongHeader(head, "Upload-Offset") : null;
            if (current is null || current <= offset || current > file.Length)
            {
                ThrowIfRetryable(head);
                patched.EnsureSuccessStatusCode();
                head.EnsureSuccessStatusCode();
                return null;
            }
            offset = current.Value;
        }
    }

    // attachment-refs with a resolvable path are uploaded before the envelope
    public static int GetTransferCount(Envelope envelope) =>
        envelope.Items.Count(i => envelope.TryGetAttachmentRefPath(i) is not null) + 1;

    private static Uri GetUploadUri(Uri dsn) => new UriBuilder
    {
        Scheme = dsn.Scheme,
        Host = dsn.Host,
        Port = dsn.Port,
        Path = $"/api/{dsn.LocalPath.Trim('/')}/upload/"
    }.Uri;

    private static HttpRequestMessage CreateUploadRequest(HttpMethod method, Uri uri, Uri dsn)
    {
        var request = new HttpRequestMessage(method, uri);
        request.Headers.Add("Tus-Resumable", "1.0.0");
        request.Headers.Add("X-Sentry-Auth", $"Sentry sentry_key={dsn.UserInfo.Split(':')[0]}, sentry_version=7");
        return request;
    }

    // chunk only with a granularity or min chunk size, Relay sends a max chunk size for oneshot uploads too
    private static long GetChunkSize(HttpResponseMessage response, long length)
    {
        if (GetHeader(response, "Upload-Chunk-Granularity") is null && GetHeader(response, "Upload-Min-Chunk-Size") is null)
        {
            return length;
        }

        var granularity = Math.Max(GetLongHeader(response, "Upload-Chunk-Granularity") ?? 1, 1);
        var min = GetLongHeader(response, "Upload-Min-Chunk-Size") ?? 1;
        var max = GetLongHeader(response, "Upload-Max-Chunk-Size") ?? length;
        var size = max - max % granularity;
        return size >= min ? size : min + (granularity - min % granularity) % granularity;
    }

    // the upload spec marks 503 and 504 as retryable
    private static bool IsRetryable(HttpStatusCode status) =>
        status is HttpStatusCode.ServiceUnavailable or HttpStatusCode.GatewayTimeout;

    private static void ThrowIfRetryable(HttpResponseMessage response)
    {
        if (IsRetryable(response.StatusCode))
        {
            response.EnsureSuccessStatusCode();
        }
    }

    private static EnvelopeItem CreatePlaceholder(EnvelopeItem item, string location)
    {
        var payload = item.TryParseAsJson() ?? new JsonObject();
        payload.Remove("path");
        payload["location"] = location;

        // Relay can't parse escaped characters in `location`, so `&` is written as is
        // https://github.com/getsentry/relay/blob/8082583a4fbca6323d86ec3dced41704f97159e3/relay-server/src/envelope/attachment.rs#L95-L100
        var json = payload.ToJsonString(new JsonSerializerOptions { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping });
        var bytes = Encoding.UTF8.GetBytes(json);
        var header = item.Header.DeepClone().AsObject();
        header["length"] = bytes.Length;
        return new EnvelopeItem(header, bytes);
    }

    private static string? GetHeader(HttpResponseMessage response, string name) =>
        response.Headers.NonValidated.TryGetValues(name, out var values) ? values.ToString() : null;

    private static long? GetLongHeader(HttpResponseMessage response, string name) =>
        long.TryParse(GetHeader(response, name), NumberStyles.None, CultureInfo.InvariantCulture, out var value)
            ? value
            : null;

    private sealed class ProgressStreamContent(Stream source, Action<long>? progress)
        : HttpContent
    {
        private const int BufferSize = 81920;
        private readonly Stream _source = source;
        private readonly Action<long>? _progress = progress;

        protected override bool TryComputeLength(out long length)
        {
            length = _source.Length;
            return true;
        }

        protected override async Task SerializeToStreamAsync(Stream stream, TransportContext? context)
        {
            await SerializeToStreamAsyncCore(stream, CancellationToken.None).ConfigureAwait(false);
        }

        protected override async Task SerializeToStreamAsync(
            Stream stream,
            TransportContext? context,
            CancellationToken cancellationToken)
        {
            await SerializeToStreamAsyncCore(stream, cancellationToken).ConfigureAwait(false);
        }

        private async Task SerializeToStreamAsyncCore(Stream stream, CancellationToken cancellationToken)
        {
            if (_source.CanSeek)
            {
                _source.Position = 0;
            }

            var buffer = new byte[BufferSize];
            long uploaded = 0;
            int read;

            while ((read = await _source.ReadAsync(buffer, cancellationToken).ConfigureAwait(false)) > 0)
            {
                await stream.WriteAsync(buffer.AsMemory(0, read), cancellationToken).ConfigureAwait(false);
                uploaded += read;
                _progress?.Invoke(uploaded);
            }
        }
    }

    private sealed class FileChunkContent(string path, long offset, long length, Action<long>? progress)
        : HttpContent
    {
        private const int BufferSize = 81920;
        private readonly string _path = path;
        private readonly long _offset = offset;
        private readonly long _length = length;
        private readonly Action<long>? _progress = progress;

        protected override bool TryComputeLength(out long length)
        {
            length = _length;
            return true;
        }

        protected override async Task SerializeToStreamAsync(Stream stream, TransportContext? context)
        {
            await SerializeToStreamAsyncCore(stream, CancellationToken.None).ConfigureAwait(false);
        }

        protected override async Task SerializeToStreamAsync(
            Stream stream,
            TransportContext? context,
            CancellationToken cancellationToken)
        {
            await SerializeToStreamAsyncCore(stream, cancellationToken).ConfigureAwait(false);
        }

        private async Task SerializeToStreamAsyncCore(Stream stream, CancellationToken cancellationToken)
        {
            await using var source = new FileStream(_path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite,
                BufferSize, useAsync: true);
            source.Seek(_offset, SeekOrigin.Begin);

            var buffer = new byte[BufferSize];
            long uploaded = 0;
            while (uploaded < _length)
            {
                var count = (int)Math.Min(buffer.Length, _length - uploaded);
                var read = await source.ReadAsync(buffer.AsMemory(0, count), cancellationToken).ConfigureAwait(false);
                if (read == 0)
                {
                    throw new EndOfStreamException($"{_path} was truncated during upload.");
                }
                await stream.WriteAsync(buffer.AsMemory(0, read), cancellationToken).ConfigureAwait(false);
                uploaded += read;
                _progress?.Invoke(uploaded);
            }
        }
    }
}
