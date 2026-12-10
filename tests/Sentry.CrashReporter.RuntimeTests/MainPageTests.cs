using CommunityToolkit.WinUI.Controls;
using Sentry.CrashReporter.ViewModels;
using Uno.Extensions.Navigation.UI;

namespace Sentry.CrashReporter.RuntimeTests;

[TestClass]
[RunsOnUIThread]
public class MainPageTests : RuntimeTestBase
{
    [TestMethod]
    public async Task MainPage_IsLoaded()
    {
        // Arrange
        _ = MockRuntime();

        // Act
        var page = new MainPage();
        await LoadTestContent(page);

        var loadingView = page.FindFirstDescendant<LoadingView>();
        var progressRing = loadingView?.FindFirstDescendant<ProgressRing>();
        var headerView = loadingView?.FindFirstDescendant<HeaderView>();
        var segmented = page.FindFirstDescendant<Segmented>();
        var feedbackView = loadingView?.FindFirstDescendant<FeedbackView>();
        var footerView = loadingView?.FindFirstDescendant<FooterView>();
        var errorView = loadingView?.FindFirstDescendant<ErrorView>();

        // Assert
        Assert.IsNotNull(loadingView);
        Assert.IsNotNull(progressRing);
        Assert.IsNotNull(headerView);
        Assert.IsNotNull(segmented);
        Assert.IsNotNull(feedbackView);
        Assert.IsNotNull(footerView);
        Assert.IsNotNull(errorView);
    }

    [TestMethod]
    public async Task MainPage_Normal()
    {
        // Arrange
        var mockRuntime = MockRuntime();
        var viewModel = new MainViewModel(mockRuntime.Reporter.Object);

        // Act
        var page = new MainPage { DataContext = viewModel };
        await LoadTestContent(page);

        // Assert
        var errorView = page.FindFirstDescendant<ErrorView>();
        Assert.IsNotNull(errorView);
        Assert.AreEqual(Visibility.Collapsed, errorView.Visibility);
    }

    [TestMethod]
    public async Task MainPage_Error()
    {
        // Arrange
        var mockRuntime = MockRuntime();
        var viewModel = new MainViewModel(mockRuntime.Reporter.Object)
        {
            Error = new Exception("Something went wrong")
        };

        // Act
        var page = new MainPage { DataContext = viewModel };
        await LoadTestContent(page);

        // Assert
        var errorView = page.FindFirstDescendant<ErrorView>();
        Assert.IsNotNull(errorView);
        Assert.AreEqual(Visibility.Visible, errorView.Visibility);
    }

    [TestMethod]
    public async Task MainPage_Tags()
    {
        // Arrange
        var envelope = new Envelope(new JsonObject(), [
            new EnvelopeItem(new JsonObject { ["type"] = "event" },
                System.Text.Encoding.UTF8.GetBytes(new JsonObject
                {
                    ["tags"] = new JsonObject { ["tag_key"] = "tag_value" },
                }.ToJsonString()))
        ]);
        var mockRuntime = MockRuntime(envelope);
        var viewModel = new MainViewModel(mockRuntime.Reporter.Object)
        {
            SelectedIndex = Array.FindIndex(MainPage.Views, v => v.Region == "tags")
        };

        // Act
        var page = new MainPage { DataContext = viewModel };
        await LoadTestContent(page);

        // Assert
        Assert.IsNotNull(page.FindFirstDescendant<TextBlock>(tb => tb.Text == "tag_key"));
        Assert.IsNotNull(page.FindFirstDescendant<TextBlock>(tb => tb.Text == "tag_value"));
    }

    [TestMethod]
    public async Task MainPage_Tags_VisibleWithoutTags()
    {
        // Arrange
        var envelope = new Envelope(new JsonObject(), [
            new EnvelopeItem(new JsonObject { ["type"] = "event" }, System.Text.Encoding.UTF8.GetBytes("{}"))
        ]);
        var mockRuntime = MockRuntime(envelope);
        var viewModel = new MainViewModel(mockRuntime.Reporter.Object);

        // Act
        var page = new MainPage { DataContext = viewModel };
        await LoadTestContent(page);

        // Assert
        var segmented = page.FindFirstDescendant<Segmented>();
        Assert.IsNotNull(segmented);
        var item = segmented.Items[Array.FindIndex(MainPage.Views, v => v.Region == "tags")] as SegmentedItem;
        Assert.IsNotNull(item);
        Assert.AreEqual(Visibility.Visible, item.Visibility);
    }

    [TestMethod]
    public async Task MainPage_Contexts()
    {
        // Arrange
        var envelope = new Envelope(new JsonObject(), [
            new EnvelopeItem(new JsonObject { ["type"] = "event" },
                System.Text.Encoding.UTF8.GetBytes(new JsonObject
                {
                    ["contexts"] = new JsonObject { ["context_key"] = "context_value" },
                }.ToJsonString()))
        ]);
        var mockRuntime = MockRuntime(envelope);
        var viewModel = new MainViewModel(mockRuntime.Reporter.Object)
        {
            SelectedIndex = Array.FindIndex(MainPage.Views, v => v.Region == "contexts")
        };

        // Act
        var page = new MainPage { DataContext = viewModel };
        await LoadTestContent(page);

        // Assert
        Assert.IsNotNull(page.FindFirstDescendant<TextBlock>(tb => tb.Text == "context_key"));
        Assert.IsNotNull(page.FindFirstDescendant<TextBlock>(tb => tb.Text == "context_value"));
    }

    [TestMethod]
    public async Task MainPage_Extra()
    {
        // Arrange
        var envelope = new Envelope(new JsonObject(), [
            new EnvelopeItem(new JsonObject { ["type"] = "event" },
                System.Text.Encoding.UTF8.GetBytes(new JsonObject
                {
                    ["extra"] = new JsonObject { ["extra_key"] = "extra_value" },
                }.ToJsonString()))
        ]);
        var mockRuntime = MockRuntime(envelope);
        var viewModel = new MainViewModel(mockRuntime.Reporter.Object)
        {
            SelectedIndex = Array.FindIndex(MainPage.Views, v => v.Region == "extra")
        };

        // Act
        var page = new MainPage { DataContext = viewModel };
        await LoadTestContent(page);

        // Assert
        Assert.IsNotNull(page.FindFirstDescendant<TextBlock>(tb => tb.Text == "extra_key"));
        Assert.IsNotNull(page.FindFirstDescendant<TextBlock>(tb => tb.Text == "extra_value"));
    }

    [TestMethod]
    public async Task MainPage_Sdk()
    {
        // Arrange
        var envelope = new Envelope(new JsonObject(), [
            new EnvelopeItem(new JsonObject { ["type"] = "event" },
                System.Text.Encoding.UTF8.GetBytes(new JsonObject
                {
                    ["sdk"] = new JsonObject { ["name"] = "sentry.test", ["version"] = "1.0" }
                }.ToJsonString()))
        ]);
        var mockRuntime = MockRuntime(envelope);
        var viewModel = new MainViewModel(mockRuntime.Reporter.Object)
        {
            SelectedIndex = Array.FindIndex(MainPage.Views, v => v.Region == "sdk")
        };

        // Act
        var page = new MainPage { DataContext = viewModel };
        await LoadTestContent(page);

        // Assert
        Assert.IsNotNull(page.FindFirstDescendant<TextBlock>(tb => tb.Text == "name"));
        Assert.IsNotNull(page.FindFirstDescendant<TextBlock>(tb => tb.Text == "sentry.test"));
        Assert.IsNotNull(page.FindFirstDescendant<TextBlock>(tb => tb.Text == "version"));
        Assert.IsNotNull(page.FindFirstDescendant<TextBlock>(tb => tb.Text == "1.0"));
    }

    [TestMethod]
    public async Task MainPage_User()
    {
        // Arrange
        var envelope = new Envelope(new JsonObject(), [
            new EnvelopeItem(new JsonObject { ["type"] = "event" },
                System.Text.Encoding.UTF8.GetBytes(new JsonObject
                {
                    ["user"] = new JsonObject { ["username"] = "nobody" }
                }.ToJsonString()))
        ]);
        var mockRuntime = MockRuntime(envelope);
        var viewModel = new MainViewModel(mockRuntime.Reporter.Object)
        {
            SelectedIndex = Array.FindIndex(MainPage.Views, v => v.Region == "user")
        };

        // Act
        var page = new MainPage { DataContext = viewModel };
        await LoadTestContent(page);

        // Assert
        Assert.IsNotNull(page.FindFirstDescendant<TextBlock>(tb => tb.Text == "username"));
        Assert.IsNotNull(page.FindFirstDescendant<TextBlock>(tb => tb.Text == "nobody"));
    }

    [TestMethod]
    public async Task MainPage_Attachments()
    {
        // Arrange
        var envelope = new Envelope(new JsonObject(), [
            new EnvelopeItem(new JsonObject { ["type"] = "event" }, [])
        ]);
        var mockRuntime = MockRuntime(envelope);
        var viewModel = new MainViewModel(mockRuntime.Reporter.Object)
        {
            SelectedIndex = Array.FindIndex(MainPage.Views, v => v.Region == "attachments")
        };

        // Act
        var page = new MainPage { DataContext = viewModel };
        await LoadTestContent(page);

        // Assert
        var view = page.FindFirstDescendant<AttachmentView>();
        Assert.IsNotNull(view);
        Assert.AreEqual(Visibility.Visible, view.Visibility);
    }

    [TestMethod]
    public async Task MainPage_Attachments_VisibleWithoutAttachments()
    {
        // Arrange
        var envelope = new Envelope(new JsonObject(), [
            new EnvelopeItem(new JsonObject { ["type"] = "event" }, System.Text.Encoding.UTF8.GetBytes("{}"))
        ]);
        var mockRuntime = MockRuntime(envelope);
        var viewModel = new MainViewModel(mockRuntime.Reporter.Object);

        // Act
        var page = new MainPage { DataContext = viewModel };
        await LoadTestContent(page);

        // Assert
        var segmented = page.FindFirstDescendant<Segmented>();
        Assert.IsNotNull(segmented);
        var item = segmented.Items[Array.FindIndex(MainPage.Views, v => v.Region == "attachments")] as SegmentedItem;
        Assert.IsNotNull(item);
        Assert.AreEqual(Visibility.Visible, item.Visibility);
    }

    [TestMethod]
    public async Task MainPage_Envelope()
    {
        // Arrange
        var envelope = new Envelope(new JsonObject(), [
            new EnvelopeItem(new JsonObject { ["type"] = "event" }, [])
        ]);
        var mockRuntime = MockRuntime(envelope);
        var viewModel = new MainViewModel(mockRuntime.Reporter.Object)
        {
            SelectedIndex = Array.FindIndex(MainPage.Views, v => v.Region == "envelope")
        };

        // Act
        var page = new MainPage { DataContext = viewModel };
        await LoadTestContent(page);

        // Assert
        var view = page.FindFirstDescendant<EnvelopeView>();
        Assert.IsNotNull(view);
        Assert.AreEqual(Visibility.Visible, view.Visibility);
    }

    [TestMethod]
    public async Task MainPage_Views()
    {
        // Arrange
        await using var file = OpenTestFile("data/crashpad.envelope");
        var envelope = await Envelope.FromFileStreamAsync(file);
        var config = new AppConfig { Views = ["stacktrace", "feedback"] };
        var mockRuntime = MockRuntime(envelope, config);
        var viewModel = new MainViewModel(mockRuntime.Reporter.Object);

        // Act
        var page = new MainPage { DataContext = viewModel };
        await LoadTestContent(page);

        // Assert
        var views = MainPage.GetViews(config);
        Assert.AreEqual("stacktrace", views[0].Region);
        Assert.AreEqual("feedback", views[1].Region);
        var segmented = page.FindFirstDescendant<Segmented>();
        Assert.IsNotNull(segmented);
        Assert.AreEqual(views.Length, segmented.Items.Count);
        for (var i = 0; i < views.Length; i++)
        {
            var region = views[i].Region;
            var item = segmented.Items[i] as SegmentedItem;
            Assert.IsNotNull(item);
            Assert.AreEqual(region, Navigation.GetRequest(item), region);
            var expected = region is "stacktrace" or "feedback" ? Visibility.Visible : Visibility.Collapsed;
            Assert.AreEqual(expected, item.Visibility, region);
        }
        Assert.AreEqual(0, viewModel.SelectedIndex);
        Assert.AreEqual(0, segmented.SelectedIndex);
        var view = page.FindFirstDescendant<StacktraceView>();
        Assert.IsNotNull(view);
        Assert.AreEqual(Visibility.Visible, view.Visibility);
        Assert.IsTrue(view.KeyboardAccelerators.Count > 0);
        Assert.IsTrue(view.KeyboardAccelerators.All(a => a.IsEnabled));
    }

    [TestMethod]
    public async Task MainPage_Views_Fallback()
    {
        // Arrange
        var envelope = new Envelope(new JsonObject(), [
            new EnvelopeItem(new JsonObject { ["type"] = "event" },
                System.Text.Encoding.UTF8.GetBytes(new JsonObject
                {
                    ["tags"] = new JsonObject { ["tag_key"] = "tag_value" },
                }.ToJsonString()))
        ]);
        var config = new AppConfig { Views = ["stacktrace"] };
        var mockRuntime = MockRuntime(envelope, config);
        var viewModel = new MainViewModel(mockRuntime.Reporter.Object);

        // Act
        var page = new MainPage { DataContext = viewModel };
        await LoadTestContent(page);

        // Assert
        var views = MainPage.GetViews(config);
        var segmented = page.FindFirstDescendant<Segmented>();
        Assert.IsNotNull(segmented);
        for (var i = 0; i < views.Length; i++)
        {
            var region = views[i].Region;
            var item = segmented.Items[i] as SegmentedItem;
            Assert.IsNotNull(item);
            var expected = region is "feedback" ? Visibility.Visible : Visibility.Collapsed;
            Assert.AreEqual(expected, item.Visibility, region);
        }
        Assert.AreEqual("feedback", views[viewModel.SelectedIndex].Region);
        var view = page.FindFirstDescendant<StacktraceView>();
        Assert.IsNotNull(view);
        Assert.AreEqual(Visibility.Collapsed, view.Visibility);
        Assert.IsTrue(view.KeyboardAccelerators.All(a => !a.IsEnabled));
    }

    [TestMethod]
    public async Task MainPage_Stacktrace()
    {
        // Arrange
        await using var file = OpenTestFile("data/crashpad.envelope");
        var envelope = await Envelope.FromFileStreamAsync(file);
        var mockRuntime = MockRuntime(envelope);
        var viewModel = new MainViewModel(mockRuntime.Reporter.Object)
        {
            SelectedIndex = Array.FindIndex(MainPage.Views, v => v.Region == "stacktrace")
        };

        // Act
        var page = new MainPage { DataContext = viewModel };
        await LoadTestContent(page);

        // Assert
        var view = page.FindFirstDescendant<StacktraceView>();
        Assert.IsNotNull(view);
        Assert.AreEqual(Visibility.Visible, view.Visibility);
    }

    [TestMethod]
    public async Task MainPage_ContextSizes()
    {
        // Arrange
        var envelope = new Envelope(new JsonObject(), [
            new EnvelopeItem(new JsonObject { ["type"] = "event" },
                System.Text.Encoding.UTF8.GetBytes(new JsonObject
                {
                    ["contexts"] = new JsonObject
                    {
                        ["device"] = new JsonObject { ["memory_size"] = 65588928512 },
                        ["app"] = new JsonObject { ["app_memory"] = 97480704 }
                    },
                }.ToJsonString()))
        ]);
        var mockRuntime = MockRuntime(envelope);
        var viewModel = new MainViewModel(mockRuntime.Reporter.Object)
        {
            SelectedIndex = Array.FindIndex(MainPage.Views, v => v.Region == "contexts")
        };

        // Act
        var page = new MainPage { DataContext = viewModel };
        await LoadTestContent(page);

        // Assert
        Assert.IsNotNull(page.FindFirstDescendant<TextBlock>(tb => tb.Text == "61.1 GiB"));
        Assert.IsNotNull(page.FindFirstDescendant<TextBlock>(tb => tb.Text == "93.0 MiB"));
    }

    [TestMethod]
    public async Task MainPage_Attachments_Count()
    {
        // Arrange
        var envelope = new Envelope(new JsonObject(), [
            new EnvelopeItem(new JsonObject { ["type"] = "event" }, System.Text.Encoding.UTF8.GetBytes("{}"))
        ]);
        var mockRuntime = MockRuntime(envelope);
        var viewModel = new MainViewModel(mockRuntime.Reporter.Object);
        var page = new MainPage { DataContext = viewModel };
        await LoadTestContent(page);
        var segmented = page.FindFirstDescendant<Segmented>();
        Assert.IsNotNull(segmented);
        var item = segmented.Items[Array.FindIndex(MainPage.Views, v => v.Region == "attachments")] as SegmentedItem;
        Assert.IsNotNull(item);
        var icons = ((Grid)item.Content).Children.Cast<FontAwesomeIcon>().ToArray();
        Assert.AreEqual(Visibility.Collapsed, icons[0].Visibility);
        Assert.AreEqual(Visibility.Visible, icons[1].Visibility);
        Assert.AreEqual("0 attachments", ToolTipService.GetToolTip(item));

        // Act
        envelope.AddItem(EnvelopeItem.CreateAttachment("a.bin", [0x01]));
        await UnitTestsUIContentHelper.WaitForIdle();

        // Assert
        Assert.AreEqual(Visibility.Visible, icons[0].Visibility);
        Assert.AreEqual(Visibility.Collapsed, icons[1].Visibility);
        Assert.AreEqual("1 attachment", ToolTipService.GetToolTip(item));
    }

    [TestMethod]
    public async Task MainPage_ToolTips()
    {
        // Arrange
        var payload = new JsonObject
        {
            ["tags"] = new JsonObject { ["tag_key"] = "tag_value" },
            ["extra"] = new JsonObject { ["a"] = 1, ["b"] = 2 }
        };
        var envelope = new Envelope(new JsonObject(), [
            new EnvelopeItem(new JsonObject { ["type"] = "event" },
                System.Text.Encoding.UTF8.GetBytes(payload.ToJsonString()))
        ]);
        var mockRuntime = MockRuntime(envelope);
        var viewModel = new MainViewModel(mockRuntime.Reporter.Object);

        // Act
        var page = new MainPage { DataContext = viewModel };
        await LoadTestContent(page);

        // Assert
        var segmented = page.FindFirstDescendant<Segmented>();
        Assert.IsNotNull(segmented);
        string? ToolTip(string region) =>
            ToolTipService.GetToolTip((SegmentedItem)segmented.Items[Array.FindIndex(MainPage.Views, v => v.Region == region)]) as string;
        Assert.AreEqual("Feedback", ToolTip("feedback"));
        Assert.AreEqual("1 tag", ToolTip("tags"));
        Assert.AreEqual("2 entries", ToolTip("extra"));
        Assert.AreEqual("0 attachments", ToolTip("attachments"));
    }
}
