using Microsoft.Extensions.DependencyInjection;
using Sentry.CrashReporter.Views;

namespace Sentry.CrashReporter.Tests;

public class MainViewModelTests
{
    [SetUp]
    public void SetUp()
    {
        var services = new ServiceCollection();
        services.AddSingleton(new AppConfig());
        App.Services = services.BuildServiceProvider();
    }

    [Test]
    public void MainViewModel_Defaults()
    {
        // Arrange
        var mockReporter = new Mock<ICrashReporter>();
        mockReporter.Setup(x => x.LoadAsync(It.IsAny<CancellationToken>()))
            .Returns(Task.FromResult<Envelope?>(null));

        // Act
        var viewModel = new MainViewModel(mockReporter.Object, new FakeWindowService());

        // Assert
        Assert.That(viewModel.IsExecuting, Is.False);
        Assert.That(viewModel.SelectedIndex, Is.EqualTo(0));
        Assert.That(viewModel.Envelope, Is.Null.Or.Empty);
        Assert.That(viewModel.Event, Is.Null.Or.Empty);
        Assert.That(viewModel.Payload, Is.Null.Or.Empty);
        Assert.That(viewModel.Tags, Is.Null.Or.Empty);
        Assert.That(viewModel.Contexts, Is.Null.Or.Empty);
        Assert.That(viewModel.Extra, Is.Null.Or.Empty);
        Assert.That(viewModel.Sdk, Is.Null.Or.Empty);
        Assert.That(viewModel.Attachments, Is.Null.Or.Empty);
        Assert.That(viewModel.HasStacktrace, Is.False);
        mockReporter.Verify(r => r.LoadAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Test]
    public void MainViewModel_IsExecuting()
    {
        // Arrange
        var taskCompletionSource = new TaskCompletionSource<Envelope?>();
        var mockReporter = new Mock<ICrashReporter>();
        mockReporter.Setup(x => x.LoadAsync(It.IsAny<CancellationToken>()))
            .Returns(taskCompletionSource.Task);

        // Act
        var viewModel = new MainViewModel(mockReporter.Object, new FakeWindowService());

        // Assert
        Assert.That(viewModel.IsExecuting, Is.True);
        mockReporter.Verify(r => r.LoadAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Test]
    public async Task MainViewModel_IsExecuting_False()
    {
        // Arrange
        var envelope = new TaskCompletionSource<Envelope?>();
        var mockReporter = new Mock<ICrashReporter>();
        mockReporter.Setup(x => x.LoadAsync(It.IsAny<CancellationToken>()))
            .Returns(envelope.Task);

        // Act
        var viewModel = new MainViewModel(mockReporter.Object, new FakeWindowService());
        var isExecuting = new TaskCompletionSource();
        viewModel.IsExecutingChanged += (_, _) =>
        {
            if (!viewModel.IsExecuting)
                isExecuting.TrySetResult();
        };
        envelope.SetResult(null);
        await isExecuting.Task;

        // Assert
        Assert.That(viewModel.IsExecuting, Is.False);
        mockReporter.Verify(r => r.LoadAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Test]
    public void MainViewModel_Event()
    {
        // Arrange
        var eventPayload = new JsonObject
        {
            ["tags"] = new JsonObject { ["tag_key"] = "tag_value" },
            ["contexts"] = new JsonObject { ["context_key"] = new JsonObject { ["inner_key"] = "context_value" } },
            ["extra"] = new JsonObject { ["extra_key"] = "extra_value" },
            ["sdk"] = new JsonObject { ["name"] = "Sentry.Test", ["version"] = "1.0" }
        };
        var eventItem = new EnvelopeItem(
            new JsonObject { ["type"] = "event" },
            Encoding.UTF8.GetBytes(eventPayload.ToJsonString())
        );
        var envelope = new Envelope(
            new JsonObject(),
            new List<EnvelopeItem> { eventItem }
        );
        var mockReporter = new Mock<ICrashReporter>();
        mockReporter.Setup(x => x.LoadAsync(It.IsAny<CancellationToken>()))
            .Returns(Task.FromResult<Envelope?>(envelope));

        // Act
        var viewModel = new MainViewModel(mockReporter.Object, new FakeWindowService());

        // Assert
        Assert.That(viewModel.Envelope, Is.EqualTo(envelope));
        Assert.That(viewModel.Event, Is.EqualTo(eventItem));
        Assert.That(viewModel.Payload?.ToJsonString(), Is.EqualTo(eventPayload.ToJsonString()));
        Assert.That(viewModel.Tags?.ToJsonString(), Is.EqualTo("{\"tag_key\":\"tag_value\"}"));
        Assert.That(viewModel.Contexts?.ToJsonString(), Is.EqualTo("{\"context_key.inner_key\":\"context_value\"}"));
        Assert.That(viewModel.Extra?.ToJsonString(), Is.EqualTo("{\"extra_key\":\"extra_value\"}"));
        Assert.That(viewModel.Sdk?.ToJsonString(), Is.EqualTo("{\"name\":\"Sentry.Test\",\"version\":\"1.0\"}"));
    }

    [Test]
    public void MainViewModel_Attachments()
    {
        // Arrange
        var attachment1 = new Attachment("attachment1.txt", [0x01, 0x02, 0x03]);
        var attachment2 = new Attachment("attachment2.txt", [0x04, 0x05, 0x06]);

         var envelope = new Envelope(
            new JsonObject(),
            [
                new EnvelopeItem(
                    new JsonObject { ["type"] = "attachment", ["filename"] = attachment1.Filename },
                    attachment1.Data),
                new EnvelopeItem(
                    new JsonObject { ["type"] = "attachment", ["filename"] = attachment2.Filename },
                    attachment2.Data)
            ]);

        var mockReporter = new Mock<ICrashReporter>();
        mockReporter.Setup(x => x.LoadAsync(It.IsAny<CancellationToken>()))
            .Returns(Task.FromResult<Envelope?>(envelope));

         // Act
        var viewModel = new MainViewModel(mockReporter.Object, new FakeWindowService());

         // Assert
        Assert.That(viewModel.Attachments, Is.Not.Null);
        Assert.That(viewModel.Attachments, Has.Count.EqualTo(2));
        Assert.That(viewModel.Attachments![0].Filename, Is.EqualTo(attachment1.Filename));
        Assert.That(viewModel.Attachments[0].Data, Is.EqualTo(attachment1.Data));
        Assert.That(viewModel.Attachments[1].Filename, Is.EqualTo(attachment2.Filename));
        Assert.That(viewModel.Attachments[1].Data, Is.EqualTo(attachment2.Data));
        mockReporter.Verify(r => r.LoadAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Test]
    public async Task MainViewModel_Error()
    {
        // Arrange
        var mockReporter = new Mock<ICrashReporter>();
        var exception = new Exception("test");
        mockReporter.Setup(x => x.LoadAsync(It.IsAny<CancellationToken>()))
            .ThrowsAsync(exception);

        // Act
        var viewModel = new MainViewModel(mockReporter.Object, new FakeWindowService());
        await Task.Yield();

        // Assert
        Assert.That(viewModel.Error, Is.EqualTo(exception));
        mockReporter.Verify(r => r.LoadAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Test]
    public async Task MainViewModel_Closing_WithEnvelope_CachesEnvelope()
    {
        // Arrange
        var envelope = new Envelope(new JsonObject(), []);
        var mockReporter = new Mock<ICrashReporter>();
        mockReporter.Setup(x => x.LoadAsync(It.IsAny<CancellationToken>()))
            .Returns(Task.FromResult<Envelope?>(envelope));
        var windowService = new FakeWindowService();
        var viewModel = new MainViewModel(mockReporter.Object, windowService);
        await Task.Yield();

        // Act
        await windowService.RequestCloseAsync();

        // Assert
        Assert.That(viewModel.Envelope, Is.EqualTo(envelope));
        mockReporter.Verify(r => r.CacheAsync(envelope, It.IsAny<CancellationToken>()), Times.Once);
    }

    [TestCase(null, true, "feedback")]
    [TestCase(new string[0], true, "feedback")]
    [TestCase(new[] { "stacktrace", "feedback" }, true, "stacktrace")]
    [TestCase(new[] { "stacktrace", "feedback" }, false, "feedback")]
    [TestCase(new[] { "StackTrace" }, true, "stacktrace")]
    [TestCase(new[] { "unknown", "tags" }, false, "tags")]
    [TestCase(new[] { "stacktrace", "envelope" }, false, "envelope")]
    [TestCase(new[] { "stacktrace" }, false, "feedback")]
    [TestCase(new[] { "unknown" }, true, "feedback")]
    public void MainViewModel_InitialView(string[]? views, bool hasStacktrace, string expected)
    {
        // Arrange
        var payload = new JsonObject { ["tags"] = new JsonObject { ["tag_key"] = "tag_value" } };
        if (hasStacktrace)
        {
            payload["threads"] = new JsonObject { ["values"] = new JsonArray(new JsonObject()) };
        }
        var envelope = new Envelope(new JsonObject(), [
            new EnvelopeItem(new JsonObject { ["type"] = "event" }, Encoding.UTF8.GetBytes(payload.ToJsonString()))
        ]);
        var mockReporter = new Mock<ICrashReporter>();
        mockReporter.Setup(x => x.LoadAsync(It.IsAny<CancellationToken>()))
            .Returns(Task.FromResult<Envelope?>(envelope));

        var config = new AppConfig { Views = views };

        // Act
        var viewModel = new MainViewModel(mockReporter.Object, new FakeWindowService(), config);

        // Assert
        Assert.That(viewModel.HasStacktrace, Is.EqualTo(hasStacktrace));
        Assert.That(MainPage.GetViews(config)[viewModel.SelectedIndex].Region, Is.EqualTo(expected));
    }

    [TestCase(null, "feedback")]
    [TestCase(new[] { "stacktrace", "feedback" }, "feedback")]
    [TestCase(new[] { "stacktrace", "envelope" }, "envelope")]
    [TestCase(new[] { "stacktrace" }, "feedback")]
    public void MainViewModel_InitialView_NoEnvelope(string[]? views, string expected)
    {
        // Arrange
        var mockReporter = new Mock<ICrashReporter>();
        mockReporter.Setup(x => x.LoadAsync(It.IsAny<CancellationToken>()))
            .Returns(Task.FromResult<Envelope?>(null));

        var config = new AppConfig { Views = views };

        // Act
        var viewModel = new MainViewModel(mockReporter.Object, new FakeWindowService(), config);

        // Assert
        Assert.That(viewModel.Envelope, Is.Null);
        Assert.That(MainPage.GetViews(config)[viewModel.SelectedIndex].Region, Is.EqualTo(expected));
    }

    [Test]
    public void MainViewModel_NoEnvelope_AllowsClosing()
    {
        // Arrange
        var mockReporter = new Mock<ICrashReporter>();
        mockReporter.Setup(x => x.LoadAsync(It.IsAny<CancellationToken>()))
            .Returns(Task.FromResult<Envelope?>(null));
        var mockWindow = new Mock<IWindowService>();

        // Act
        _ = new MainViewModel(mockReporter.Object, mockWindow.Object);

        // Assert
        mockWindow.Verify(x => x.SetClosable(true), Times.Once);
    }

    [Test]
    public void MainViewModel_NoDsn_AllowsClosing()
    {
        // Arrange
        var envelope = new Envelope(new JsonObject(), []);
        var mockReporter = new Mock<ICrashReporter>();
        mockReporter.Setup(x => x.LoadAsync(It.IsAny<CancellationToken>()))
            .Returns(Task.FromResult<Envelope?>(envelope));
        var mockWindow = new Mock<IWindowService>();

        // Act
        _ = new MainViewModel(mockReporter.Object, mockWindow.Object);

        // Assert
        mockWindow.Verify(x => x.SetClosable(true), Times.Once);
    }

    [Test]
    public void MainViewModel_WithDsn_KeepsClosable()
    {
        // Arrange
        var envelope = new Envelope(new JsonObject { ["dsn"] = "https://foo@bar.com/123" }, []);
        var mockReporter = new Mock<ICrashReporter>();
        mockReporter.Setup(x => x.LoadAsync(It.IsAny<CancellationToken>()))
            .Returns(Task.FromResult<Envelope?>(envelope));
        var mockWindow = new Mock<IWindowService>();

        // Act
        _ = new MainViewModel(mockReporter.Object, mockWindow.Object);

        // Assert
        mockWindow.Verify(x => x.SetClosable(It.IsAny<bool>()), Times.Never);
    }

    [Test]
    public async Task MainViewModel_Error_AllowsClosing()
    {
        // Arrange
        var mockReporter = new Mock<ICrashReporter>();
        mockReporter.Setup(x => x.LoadAsync(It.IsAny<CancellationToken>()))
            .ThrowsAsync(new Exception("test"));
        var mockWindow = new Mock<IWindowService>();

        // Act
        _ = new MainViewModel(mockReporter.Object, mockWindow.Object);
        await Task.Yield();

        // Assert
        mockWindow.Verify(x => x.SetClosable(true), Times.Once);
    }

    [Test]
    public async Task MainViewModel_UpdateTags()
    {
        // Arrange
        var payload = new JsonObject { ["tags"] = new JsonObject { ["tag_key"] = "tag_value" } };
        var eventItem = new EnvelopeItem(new JsonObject { ["type"] = "event" },
            Encoding.UTF8.GetBytes(payload.ToJsonString()));
        var viewModel = CreateViewModel(new Envelope(new JsonObject(), [eventItem]));

        // Act
        viewModel.Tags!["tag_key"] = "edited";
        viewModel.Tags["ticket"] = "ABC-123";
        await viewModel.UpdateTagsCommand.Execute();

        // Assert
        Assert.That(eventItem.TryParseAsJson()?.ToJsonString(),
            Is.EqualTo("""{"tags":{"tag_key":"edited","ticket":"ABC-123"}}"""));
    }

    [Test]
    public async Task MainViewModel_UpdateTags_WithoutTags()
    {
        // Arrange
        var payload = new JsonObject { ["level"] = "fatal" };
        var eventItem = new EnvelopeItem(new JsonObject { ["type"] = "event" },
            Encoding.UTF8.GetBytes(payload.ToJsonString()));
        var viewModel = CreateViewModel(new Envelope(new JsonObject(), [eventItem]));

        // Act
        Assert.That(viewModel.Tags, Is.Empty);
        viewModel.Tags!["ticket"] = "ABC-123";
        await viewModel.UpdateTagsCommand.Execute();

        // Assert
        Assert.That(eventItem.TryParseAsJson()?.ToJsonString(),
            Is.EqualTo("""{"level":"fatal","tags":{"ticket":"ABC-123"}}"""));
    }

    [Test]
    public void MainViewModel_Tags_ListOfPairs()
    {
        // Arrange
        var payload = new JsonObject { ["tags"] = new JsonArray(new JsonArray("tag_key", "tag_value")) };
        var eventItem = new EnvelopeItem(new JsonObject { ["type"] = "event" },
            Encoding.UTF8.GetBytes(payload.ToJsonString()));

        // Act
        var viewModel = CreateViewModel(new Envelope(new JsonObject(), [eventItem]));

        // Assert
        Assert.That(viewModel.Tags, Is.Null);
    }

    [Test]
    public async Task MainViewModel_TagCount()
    {
        // Arrange
        var eventItem = new EnvelopeItem(new JsonObject { ["type"] = "event" }, Encoding.UTF8.GetBytes("{}"));
        var viewModel = CreateViewModel(new Envelope(new JsonObject(), [eventItem]));
        Assert.That(viewModel.TagCount, Is.EqualTo(0));

        // Act
        viewModel.Tags!["ticket"] = "ABC-123";
        await viewModel.UpdateTagsCommand.Execute();

        // Assert
        Assert.That(viewModel.TagCount, Is.EqualTo(1));
        viewModel.Tags.Remove("ticket");
        await viewModel.UpdateTagsCommand.Execute();
        Assert.That(viewModel.TagCount, Is.EqualTo(0));
    }

    [Test]
    public void MainViewModel_AttachmentCount()
    {
        // Arrange
        var envelope = new Envelope(new JsonObject(), []);
        var viewModel = CreateViewModel(envelope);
        Assert.That(viewModel.AttachmentCount, Is.EqualTo(0));

        // Act
        var attachment = EnvelopeItem.CreateAttachment("a.bin", [0x01]);
        envelope.AddItem(attachment);

        // Assert
        Assert.That(viewModel.AttachmentCount, Is.EqualTo(1));
        envelope.RemoveItem(attachment);
        Assert.That(viewModel.AttachmentCount, Is.EqualTo(0));
    }

    [Test]
    public async Task MainViewModel_UpdateUser()
    {
        // Arrange
        var payload = new JsonObject { ["user"] = new JsonObject { ["username"] = "nobody", ["ip_address"] = "{{auto}}" } };
        var eventItem = new EnvelopeItem(new JsonObject { ["type"] = "event" },
            Encoding.UTF8.GetBytes(payload.ToJsonString()));
        var viewModel = CreateViewModel(new Envelope(new JsonObject(), [eventItem]));

        // Act
        viewModel.User!["email"] = "nobody@example.com";
        viewModel.User.Remove("ip_address");
        await viewModel.UpdateUserCommand.Execute();

        // Assert
        Assert.That(eventItem.TryParseAsJson()?.ToJsonString(),
            Is.EqualTo("""{"user":{"username":"nobody","email":"nobody@example.com"}}"""));
    }

    private static MainViewModel CreateViewModel(Envelope envelope)
    {
        var mockReporter = new Mock<ICrashReporter>();
        mockReporter.Setup(x => x.LoadAsync(It.IsAny<CancellationToken>()))
            .Returns(Task.FromResult<Envelope?>(envelope));
        return new MainViewModel(mockReporter.Object, new FakeWindowService());
    }
}

internal class FakeWindowService : IWindowService
{
    public event Func<Task>? Closing;

    public void Register(Window window)
    {
    }

    public void SetClosable(bool closable)
    {
    }

    public Task RequestCloseAsync()
    {
        if (Closing is null)
        {
            return Task.CompletedTask;
        }

        var handlers = Closing.GetInvocationList()
            .Cast<Func<Task>>()
            .Select(handler => handler());
        return Task.WhenAll(handlers);
    }

    public void Close()
    {
    }
}
