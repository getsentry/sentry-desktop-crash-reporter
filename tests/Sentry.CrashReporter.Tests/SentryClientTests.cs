using Microsoft.Extensions.DependencyInjection;

namespace Sentry.CrashReporter.Tests;

using Path = System.IO.Path;

public class SentryClientTests
{
    private Mock<HttpMessageHandler> _messageHandler = null!;
    private SentryClient _client = null!;

    [SetUp]
    public void Setup()
    {
        _messageHandler = new Mock<HttpMessageHandler>();

        var services = new ServiceCollection();
        services.AddHttpClient("SentryClient")
            .ConfigurePrimaryHttpMessageHandler(() => _messageHandler.Object)
            .AddStandardResilienceHandler(options =>
            {
                App.ConfigureResilience(options);
                options.Retry.Delay = TimeSpan.FromMilliseconds(1);
            });
        var serviceProvider = services.BuildServiceProvider();
        var httpClientFactory = serviceProvider.GetRequiredService<IHttpClientFactory>();

        _client = new SentryClient(httpClientFactory);
    }

    [Test]
    [TestCase("data/two_items.envelope")]
    public async Task SubmitEnvelope_Sends_Request(string filePath)
    {
        await using var file = File.OpenRead(filePath);
        var envelope = await Envelope.FromFileStreamAsync(file);
        var dsn = envelope.TryGetDsn()!;
        var expectedContent = await File.ReadAllTextAsync(filePath);

        var requestContent = "";
        _messageHandler.Protected()
            .Setup<Task<HttpResponseMessage>>("SendAsync", ItExpr.IsAny<HttpRequestMessage>(), ItExpr.IsAny<CancellationToken>())
            .Callback<HttpRequestMessage, CancellationToken>((request, cancellationToken) =>
            {
                requestContent = request.Content!.ReadAsStringAsync(cancellationToken).GetAwaiter().GetResult();
            })
            .ReturnsAsync(new HttpResponseMessage { StatusCode = HttpStatusCode.OK });

        await _client.SubmitEnvelopeAsync(dsn, envelope);

        Assert.That(requestContent.RemoveBlankLines(), Is.EqualTo(expectedContent.RemoveBlankLines()));
    }

    [Test]
    [TestCase("data/two_items.envelope")]
    public async Task SubmitEnvelope_Retries_On_HttpRequestException(string filePath)
    {
        await using var file = File.OpenRead(filePath);
        var envelope = await Envelope.DeserializeAsync(file);
        var dsn = envelope.TryGetDsn()!;
        var expectedContent = await File.ReadAllTextAsync(filePath);

        var requestContents = new List<string>();
        _messageHandler.Protected()
            .Setup<Task<HttpResponseMessage>>("SendAsync", ItExpr.IsAny<HttpRequestMessage>(), ItExpr.IsAny<CancellationToken>())
            .Callback<HttpRequestMessage, CancellationToken>((request, cancellationToken) =>
            {
                var content = request.Content!.ReadAsStringAsync(cancellationToken).GetAwaiter().GetResult();
                requestContents.Add(content);
            })
            .ThrowsAsync(new HttpRequestException("Network error"));

        var exception = await Assert.ThrowsAsync<HttpRequestException>(() => _client.SubmitEnvelopeAsync(dsn, envelope));

        Assert.That(exception!.Message, Is.EqualTo("Network error"));
        Assert.That(requestContents, Has.Count.EqualTo(4)); // 1 initial + 3 retries
        foreach (var requestContent in requestContents)
        {
            Assert.That(requestContent.RemoveBlankLines(), Is.EqualTo(expectedContent.RemoveBlankLines()));
        }
    }

    [Test]
    [TestCase("data/two_items.envelope")]
    public async Task SubmitEnvelope_Retries_On_InternalServerError(string filePath)
    {
        await using var file = File.OpenRead(filePath);
        var envelope = await Envelope.DeserializeAsync(file);
        var dsn = envelope.TryGetDsn()!;
        var expectedContent = await File.ReadAllTextAsync(filePath);

        var requestContents = new List<string>();
        _messageHandler.Protected()
            .Setup<Task<HttpResponseMessage>>("SendAsync", ItExpr.IsAny<HttpRequestMessage>(), ItExpr.IsAny<CancellationToken>())
            .Callback<HttpRequestMessage, CancellationToken>((request, cancellationToken) =>
            {
                var content = request.Content!.ReadAsStringAsync(cancellationToken).GetAwaiter().GetResult();
                requestContents.Add(content);
            })
            .ReturnsAsync(() => new HttpResponseMessage
            {
                StatusCode = HttpStatusCode.InternalServerError,
                Content = new StringContent("Internal Server Error")
            });

        await Assert.ThrowsAsync<HttpRequestException>(() => _client.SubmitEnvelopeAsync(dsn, envelope));

        Assert.That(requestContents, Has.Count.EqualTo(4)); // 1 initial + 3 retries
        foreach (var requestContent in requestContents)
        {
            Assert.That(requestContent.RemoveBlankLines(), Is.EqualTo(expectedContent.RemoveBlankLines()));
        }
    }

    [Test]
    [TestCase("data/two_items.envelope")]
    public async Task SubmitEnvelope_Retries_On_BadGateway(string filePath)
    {
        await using var file = File.OpenRead(filePath);
        var envelope = await Envelope.DeserializeAsync(file);
        var dsn = envelope.TryGetDsn()!;
        var expectedContent = await File.ReadAllTextAsync(filePath);

        var requestContents = new List<string>();
        _messageHandler.Protected()
            .Setup<Task<HttpResponseMessage>>("SendAsync", ItExpr.IsAny<HttpRequestMessage>(), ItExpr.IsAny<CancellationToken>())
            .Callback<HttpRequestMessage, CancellationToken>((request, cancellationToken) =>
            {
                var content = request.Content!.ReadAsStringAsync(cancellationToken).GetAwaiter().GetResult();
                requestContents.Add(content);
            })
            .ReturnsAsync(() => new HttpResponseMessage
            {
                StatusCode = HttpStatusCode.BadGateway,
                Content = new StringContent("Bad Gateway")
            });

        await Assert.ThrowsAsync<HttpRequestException>(() => _client.SubmitEnvelopeAsync(dsn, envelope));
        Assert.That(requestContents, Has.Count.EqualTo(4)); // 1 initial + 3 retries
        foreach (var requestContent in requestContents)
        {
            Assert.That(requestContent.RemoveBlankLines(), Is.EqualTo(expectedContent.RemoveBlankLines()));
        }
    }

    [Test]
    [TestCase("data/two_items.envelope")]
    public async Task SubmitEnvelope_Retries_On_RequestTimeout(string filePath)
    {
        await using var file = File.OpenRead(filePath);
        var envelope = await Envelope.DeserializeAsync(file);
        var dsn = envelope.TryGetDsn()!;
        var expectedContent = await File.ReadAllTextAsync(filePath);

        var requestContents = new List<string>();
        _messageHandler.Protected()
            .Setup<Task<HttpResponseMessage>>("SendAsync", ItExpr.IsAny<HttpRequestMessage>(), ItExpr.IsAny<CancellationToken>())
            .Callback<HttpRequestMessage, CancellationToken>((request, cancellationToken) =>
            {
                var content = request.Content!.ReadAsStringAsync(cancellationToken).GetAwaiter().GetResult();
                requestContents.Add(content);
            })
            .ReturnsAsync(() => new HttpResponseMessage
            {
                StatusCode = HttpStatusCode.RequestTimeout,
                Content = new StringContent("Request Timeout")
            });

        await Assert.ThrowsAsync<HttpRequestException>(() => _client.SubmitEnvelopeAsync(dsn, envelope));

        Assert.That(requestContents, Has.Count.EqualTo(4)); // 1 initial + 3 retries
        foreach (var requestContent in requestContents)
        {
            Assert.That(requestContent.RemoveBlankLines(), Is.EqualTo(expectedContent.RemoveBlankLines()));
        }
    }

    [Test]
    [TestCase("data/two_items.envelope")]
    public async Task SubmitEnvelope_DoesNot_Retry_On_BadRequest(string filePath)
    {
        await using var file = File.OpenRead(filePath);
        var envelope = await Envelope.DeserializeAsync(file);
        var dsn = envelope.TryGetDsn()!;
        var expectedContent = await File.ReadAllTextAsync(filePath);

        var requestContents = new List<string>();
        _messageHandler.Protected()
            .Setup<Task<HttpResponseMessage>>("SendAsync", ItExpr.IsAny<HttpRequestMessage>(), ItExpr.IsAny<CancellationToken>())
            .Callback<HttpRequestMessage, CancellationToken>((request, cancellationToken) =>
            {
                var content = request.Content!.ReadAsStringAsync(cancellationToken).GetAwaiter().GetResult();
                requestContents.Add(content);
            })
            .ReturnsAsync(new HttpResponseMessage { StatusCode = HttpStatusCode.BadRequest });

        await Assert.ThrowsAsync<HttpRequestException>(() => _client.SubmitEnvelopeAsync(dsn, envelope));

        Assert.That(requestContents, Has.Count.EqualTo(1)); // No retries for client errors
        Assert.That(requestContents[0].RemoveBlankLines(), Is.EqualTo(expectedContent.RemoveBlankLines()));
    }

    [Test]
    [TestCase("data/two_items.envelope")]
    public async Task SubmitEnvelope_On_TooManyRequests_Succeeds_Without_Throwing(string filePath)
    {
        await using var file = File.OpenRead(filePath);
        var envelope = await Envelope.DeserializeAsync(file);
        var dsn = envelope.TryGetDsn()!;

        var requestContents = new List<string>();
        _messageHandler.Protected()
            .Setup<Task<HttpResponseMessage>>("SendAsync", ItExpr.IsAny<HttpRequestMessage>(), ItExpr.IsAny<CancellationToken>())
            .Callback<HttpRequestMessage, CancellationToken>((request, cancellationToken) =>
            {
                requestContents.Add(request.Content!.ReadAsStringAsync(cancellationToken).GetAwaiter().GetResult());
            })
            .ReturnsAsync(new HttpResponseMessage { StatusCode = HttpStatusCode.TooManyRequests });

        // Relay drops only the rate-limited items and accepts the rest, so a 429 is treated
        // as a successful submit: it must not throw or retry (the window then closes).
        await _client.SubmitEnvelopeAsync(dsn, envelope);

        Assert.That(requestContents, Has.Count.EqualTo(1));
    }

    [Test]
    [TestCase("data/two_items.envelope")]
    public async Task SubmitEnvelope_DoesNot_Retry_On_NotFound(string filePath)
    {
        await using var file = File.OpenRead(filePath);
        var envelope = await Envelope.DeserializeAsync(file);
        var dsn = envelope.TryGetDsn()!;
        var expectedContent = await File.ReadAllTextAsync(filePath);

        var requestContents = new List<string>();
        _messageHandler.Protected()
            .Setup<Task<HttpResponseMessage>>("SendAsync", ItExpr.IsAny<HttpRequestMessage>(), ItExpr.IsAny<CancellationToken>())
            .Callback<HttpRequestMessage, CancellationToken>((request, cancellationToken) =>
            {
                var content = request.Content!.ReadAsStringAsync(cancellationToken).GetAwaiter().GetResult();
                requestContents.Add(content);
            })
            .ReturnsAsync(new HttpResponseMessage { StatusCode = HttpStatusCode.NotFound });

        await Assert.ThrowsAsync<HttpRequestException>(() => _client.SubmitEnvelopeAsync(dsn, envelope));

        Assert.That(requestContents, Has.Count.EqualTo(1)); // No retries for client errors
        Assert.That(requestContents[0].RemoveBlankLines(), Is.EqualTo(expectedContent.RemoveBlankLines()));
    }

    [Test]
    [TestCase("data/two_items.envelope")]
    public async Task SubmitEnvelope_Succeeds_After_Retry(string filePath)
    {
        await using var file = File.OpenRead(filePath);
        var envelope = await Envelope.DeserializeAsync(file);
        var dsn = envelope.TryGetDsn()!;
        var expectedContent = await File.ReadAllTextAsync(filePath);

        var requestContents = new List<string>();
        var attemptCount = 0;
        _messageHandler.Protected()
            .Setup<Task<HttpResponseMessage>>("SendAsync", ItExpr.IsAny<HttpRequestMessage>(), ItExpr.IsAny<CancellationToken>())
            .Callback<HttpRequestMessage, CancellationToken>((request, cancellationToken) =>
            {
                attemptCount++;
                var content = request.Content!.ReadAsStringAsync(cancellationToken).GetAwaiter().GetResult();
                requestContents.Add(content);
            })
            .Returns<HttpRequestMessage, CancellationToken>((_, _) =>
            {
                // Fail the first two attempts, succeed on the third
                if (attemptCount < 3)
                {
                    return Task.FromResult(new HttpResponseMessage { StatusCode = HttpStatusCode.InternalServerError });
                }
                return Task.FromResult(new HttpResponseMessage { StatusCode = HttpStatusCode.OK });
            });

        // Should not throw - succeeds on third attempt
        await _client.SubmitEnvelopeAsync(dsn, envelope);

        Assert.That(requestContents, Has.Count.EqualTo(3)); // 1 initial + 2 retries before success
        foreach (var requestContent in requestContents)
        {
            Assert.That(requestContent.RemoveBlankLines(), Is.EqualTo(expectedContent.RemoveBlankLines()));
        }
    }

    [Test]
    [TestCase("data/two_items.envelope")]
    public async Task SubmitEnvelope_Retry_Preserves_Request_Content(string filePath)
    {
        await using var file = File.OpenRead(filePath);
        var envelope = await Envelope.DeserializeAsync(file);
        var dsn = envelope.TryGetDsn()!;
        var expectedContent = await File.ReadAllTextAsync(filePath);

        var requestContents = new List<string>();
        var attemptCount = 0;

        _messageHandler.Protected()
            .Setup<Task<HttpResponseMessage>>("SendAsync", ItExpr.IsAny<HttpRequestMessage>(), ItExpr.IsAny<CancellationToken>())
            .Callback<HttpRequestMessage, CancellationToken>((request, cancellationToken) =>
            {
                attemptCount++;
                var content = request.Content!.ReadAsStringAsync(cancellationToken).GetAwaiter().GetResult();
                requestContents.Add(content);
            })
            .Returns<HttpRequestMessage, CancellationToken>((_, _) =>
            {
                // Fail first attempt, succeed on second
                if (attemptCount == 1)
                {
                    return Task.FromResult(new HttpResponseMessage { StatusCode = HttpStatusCode.InternalServerError });
                }
                return Task.FromResult(new HttpResponseMessage { StatusCode = HttpStatusCode.OK });
            });

        await _client.SubmitEnvelopeAsync(dsn, envelope);

        Assert.That(requestContents, Has.Count.EqualTo(2));
        foreach (var requestContent in requestContents)
        {
            Assert.That(requestContent.RemoveBlankLines(), Is.EqualTo(expectedContent.RemoveBlankLines()));
        }
    }

    [Test]
    public async Task SubmitEnvelope_WithAttachmentRef_UploadsChunksAndSendsPlaceholder()
    {
        var data = Enumerable.Range(0, 10).Select(i => (byte)i).ToArray();
        var path = await CreateTempFileAsync(data);
        var envelope = CreateEnvelope(EnvelopeItem.CreateAttachmentRef(path, data.Length));
        var requests = SetupHandler((request, content) => request.Method.Method switch
        {
            "POST" when request.RequestUri!.AbsolutePath == "/api/42/upload/" => Respond(HttpStatusCode.Created,
                ("Location", "/api/42/upload/abc/"),
                ("Upload-Chunk-Granularity", "4"),
                ("Upload-Min-Chunk-Size", "4"),
                ("Upload-Max-Chunk-Size", "6")),
            "PATCH" => RespondToPatch(request, content, data.Length, "/api/42/upload/abc/?upload_length=10&upload_signature=final"),
            _ => Respond(HttpStatusCode.OK)
        });
        var progress = new ListProgress();

        await _client.SubmitEnvelopeAsync(Dsn, envelope, progress);

        progress.Values.Should().OnlyContain(p => p.Count == 2);
        progress.Values.Where(p => p.Index == 0).Select(p => (p.Transferred, p.Length))
            .Should().Equal((0, 10), (4, 10), (8, 10), (10, 10));
        var submit = progress.Values.Where(p => p.Index == 1).ToList();
        submit[0].Transferred.Should().Be(0);
        submit[^1].Transferred.Should().Be(submit[^1].Length);

        var create = requests[0].Request;
        create.Headers.GetValues("Tus-Resumable").Should().Equal("1.0.0");
        create.Headers.GetValues("X-Sentry-Auth").Should().Equal("Sentry sentry_key=e12d836b15bb49d7bbf99e64295d995b, sentry_version=7");
        create.Headers.GetValues("Upload-Length").Should().Equal("10");
        create.Headers.GetValues("Upload-Metadata").Should().Equal(
            $"sentry {Convert.ToBase64String(Encoding.UTF8.GetBytes("{\"attachment_type\":\"event.attachment\"}"))}");

        var patches = requests.Where(r => r.Request.Method == HttpMethod.Patch).ToList();
        patches.Select(r => r.Request.RequestUri!.PathAndQuery).Should().AllBe("/api/42/upload/abc/");
        patches.Select(r => r.Request.Content!.Headers.ContentType!.MediaType).Should().AllBe("application/offset+octet-stream");
        patches.Select(r => r.Request.Headers.GetValues("Upload-Offset").Single()).Should().Equal("0", "4", "8");
        patches.SelectMany(r => r.Content).Should().Equal(data);

        var posted = await Envelope.DeserializeAsync(new MemoryStream(requests[^1].Content));
        var placeholder = posted.Items.Single(i => i.IsAttachmentRef);
        Encoding.UTF8.GetString(placeholder.Payload).Should().Be("{\"location\":\"/api/42/upload/abc/?upload_length=10&upload_signature=final\"}");
        placeholder.Header["length"]!.GetValue<int>().Should().Be(placeholder.Payload.Length);
        placeholder.Size.Should().Be(data.Length);
        envelope.Items.Single(i => i.IsAttachmentRef).TryGetAttachmentRefPath().Should().Be(path);
    }

    [Test]
    public async Task SubmitEnvelope_WithAttachmentRef_ResumesOnConflict()
    {
        var data = Enumerable.Range(0, 8).Select(i => (byte)i).ToArray();
        var path = await CreateTempFileAsync(data);
        var envelope = CreateEnvelope(EnvelopeItem.CreateAttachmentRef(path, data.Length));
        var requests = SetupHandler((request, content) => request.Method.Method switch
        {
            "POST" when request.RequestUri!.AbsolutePath == "/api/42/upload/" => Respond(HttpStatusCode.Created,
                ("Location", "/api/42/upload/abc/")),
            "PATCH" when request.Headers.GetValues("Upload-Offset").Single() == "0" => Respond(HttpStatusCode.Conflict),
            "HEAD" => Respond(HttpStatusCode.OK, ("Upload-Offset", "4")),
            "PATCH" => RespondToPatch(request, content, data.Length, "/api/42/upload/abc/?signature=final"),
            _ => Respond(HttpStatusCode.OK)
        });

        await _client.SubmitEnvelopeAsync(Dsn, envelope);

        var patches = requests.Where(r => r.Request.Method == HttpMethod.Patch).ToList();
        patches.Select(r => r.Request.Headers.GetValues("Upload-Offset").Single()).Should().Equal("0", "4");
        patches[1].Content.Should().Equal(data[4..]);

        var posted = await Envelope.DeserializeAsync(new MemoryStream(requests[^1].Content));
        posted.Items.Single(i => i.IsAttachmentRef).TryParseAsJson()!.TryGetString("location")
            .Should().Be("/api/42/upload/abc/?signature=final");
    }

    [Test]
    public async Task SubmitEnvelope_WithAttachmentRef_ResumesWithoutUploadOffset()
    {
        var data = Enumerable.Range(0, 8).Select(i => (byte)i).ToArray();
        var path = await CreateTempFileAsync(data);
        var envelope = CreateEnvelope(EnvelopeItem.CreateAttachmentRef(path, data.Length));
        var requests = SetupHandler((request, content) => request.Method.Method switch
        {
            "POST" when request.RequestUri!.AbsolutePath == "/api/42/upload/" => Respond(HttpStatusCode.Created,
                ("Location", "/api/42/upload/abc/")),
            "PATCH" when request.Headers.GetValues("Upload-Offset").Single() == "0" => Respond(HttpStatusCode.NoContent),
            "HEAD" => Respond(HttpStatusCode.NoContent, ("Upload-Offset", "8")),
            "PATCH" => RespondToPatch(request, content, data.Length, "/api/42/upload/abc/?signature=final"),
            _ => Respond(HttpStatusCode.OK)
        });

        await _client.SubmitEnvelopeAsync(Dsn, envelope);

        var patches = requests.Where(r => r.Request.Method == HttpMethod.Patch).ToList();
        patches.Select(r => r.Request.Headers.GetValues("Upload-Offset").Single()).Should().Equal("0", "8");
        patches[1].Content.Should().BeEmpty();

        var posted = await Envelope.DeserializeAsync(new MemoryStream(requests[^1].Content));
        posted.Items.Single(i => i.IsAttachmentRef).TryParseAsJson()!.TryGetString("location")
            .Should().Be("/api/42/upload/abc/?signature=final");
    }

    [Test]
    public async Task SubmitEnvelope_WithUploadedAttachmentRef_SendsPlaceholder()
    {
        var placeholder = new EnvelopeItem(
            new JsonObject
            {
                ["type"] = "attachment",
                ["content_type"] = "application/vnd.sentry.attachment-ref+json",
                ["filename"] = "large.bin",
                ["attachment_length"] = 10
            },
            Encoding.UTF8.GetBytes("{\"location\":\"/api/42/upload/abc/?signature=final\"}"));
        var envelope = CreateEnvelope(placeholder);
        var requests = SetupHandler((_, _) => Respond(HttpStatusCode.OK));

        await _client.SubmitEnvelopeAsync(Dsn, envelope);

        requests.Should().ContainSingle();
        var posted = await Envelope.DeserializeAsync(new MemoryStream(requests[0].Content));
        posted.Items.Single(i => i.IsAttachmentRef).Payload.Should().Equal(placeholder.Payload);
    }

    [Test]
    public async Task SubmitEnvelope_WithAttachmentRef_KeepsRefOnUnsupportedUpload()
    {
        var path = await CreateTempFileAsync([0x01]);
        var envelope = CreateEnvelope(EnvelopeItem.CreateAttachmentRef(path, 1));
        var requests = SetupHandler((request, _) => request.RequestUri!.AbsolutePath == "/api/42/upload/"
            ? Respond(HttpStatusCode.NotImplemented)
            : Respond(HttpStatusCode.OK));

        var errors = await _client.SubmitEnvelopeAsync(Dsn, envelope);

        errors.Single().Item.Should().BeSameAs(envelope.Items.Single(i => i.IsAttachmentRef));
        errors.Single().Exception.StatusCode.Should().Be(HttpStatusCode.NotImplemented);
        requests.Should().HaveCount(2);
        var posted = await Envelope.DeserializeAsync(new MemoryStream(requests[^1].Content));
        posted.Items.Single(i => i.IsAttachmentRef).TryGetAttachmentRefPath().Should().Be(path);
    }

    [Test]
    public async Task SubmitEnvelope_WithAttachmentRef_KeepsRefOnMissingFile()
    {
        var path = Path.Combine(TestContext.CurrentContext.WorkDirectory, Guid.NewGuid().ToString("N"));
        var envelope = CreateEnvelope(EnvelopeItem.CreateAttachmentRef(path, 1));
        var requests = SetupHandler((_, _) => Respond(HttpStatusCode.OK));

        await _client.SubmitEnvelopeAsync(Dsn, envelope);

        requests.Should().ContainSingle();
        var posted = await Envelope.DeserializeAsync(new MemoryStream(requests[0].Content));
        posted.Items.Single(i => i.IsAttachmentRef).TryGetAttachmentRefPath().Should().Be(path);
    }

    [Test]
    public async Task SubmitEnvelope_WithAttachmentRef_ThrowsOnServiceUnavailable()
    {
        var path = await CreateTempFileAsync([0x01]);
        var envelope = CreateEnvelope(EnvelopeItem.CreateAttachmentRef(path, 1));
        var requests = SetupHandler((_, _) => Respond(HttpStatusCode.ServiceUnavailable));

        await Assert.ThrowsAsync<HttpRequestException>(() => _client.SubmitEnvelopeAsync(Dsn, envelope));

        requests.Should().OnlyContain(r => r.Request.RequestUri!.AbsolutePath == "/api/42/upload/");
    }

    private const string Dsn = "https://e12d836b15bb49d7bbf99e64295d995b:@sentry.io/42";

    private static Envelope CreateEnvelope(EnvelopeItem attachment) =>
        new(new JsonObject { ["dsn"] = Dsn },
        [
            new EnvelopeItem(new JsonObject { ["type"] = "event" }, Encoding.UTF8.GetBytes("{}")),
            attachment
        ]);

    private static async Task<string> CreateTempFileAsync(byte[] data)
    {
        var path = Path.Combine(TestContext.CurrentContext.WorkDirectory, Guid.NewGuid().ToString("N"));
        await File.WriteAllBytesAsync(path, data);
        return path;
    }

    private List<(HttpRequestMessage Request, byte[] Content)> SetupHandler(
        Func<HttpRequestMessage, byte[], HttpResponseMessage> respond)
    {
        var requests = new List<(HttpRequestMessage, byte[])>();
        _messageHandler.Protected()
            .Setup<Task<HttpResponseMessage>>("SendAsync", ItExpr.IsAny<HttpRequestMessage>(), ItExpr.IsAny<CancellationToken>())
            .Returns<HttpRequestMessage, CancellationToken>(async (request, cancellationToken) =>
            {
                var content = request.Content is null
                    ? []
                    : await request.Content.ReadAsByteArrayAsync(cancellationToken);
                requests.Add((request, content));
                return respond(request, content);
            });
        return requests;
    }

    private static HttpResponseMessage RespondToPatch(HttpRequestMessage request, byte[] content, long length, string location)
    {
        var offset = long.Parse(request.Headers.GetValues("Upload-Offset").Single()) + content.Length;
        return offset == length
            ? Respond(HttpStatusCode.NoContent, ("Upload-Offset", $"{offset}"), ("Location", location))
            : Respond(HttpStatusCode.NoContent, ("Upload-Offset", $"{offset}"));
    }

    private sealed class ListProgress : IProgress<TransferProgress>
    {
        public List<TransferProgress> Values { get; } = [];
        public void Report(TransferProgress value) => Values.Add(value);
    }

    private static HttpResponseMessage Respond(HttpStatusCode statusCode, params (string Name, string Value)[] headers)
    {
        var response = new HttpResponseMessage(statusCode);
        foreach (var (name, value) in headers)
        {
            response.Headers.TryAddWithoutValidation(name, value);
        }
        return response;
    }
}

internal static class TestExtensions
{
    public static string RemoveBlankLines(this string str)
    {
        return string.Join('\n', str.Split('\n', StringSplitOptions.RemoveEmptyEntries));
    }
}
