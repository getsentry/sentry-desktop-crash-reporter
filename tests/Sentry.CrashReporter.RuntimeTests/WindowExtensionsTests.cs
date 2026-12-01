using Sentry.CrashReporter.Extensions;
using File = System.IO.File;
using Path = System.IO.Path;

namespace Sentry.CrashReporter.RuntimeTests;

[TestClass]
[RunsOnUIThread]
public class WindowExtensionsTests
{
    // 1x1 opaque PNG
    private const string PngBase64 =
        "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mPoSPv/HwAGVALt/Cb3qAAAAABJRU5ErkJggg==";

    private string _tempDir = null!;

    [TestInitialize]
    public void CreateTempDir()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName());
        Directory.CreateDirectory(_tempDir);
    }

    [TestCleanup]
    public void DeleteTempDir()
    {
        Directory.Delete(_tempDir, true);
    }

    private static Window TestWindow()
    {
        var window = UnitTestsUIContentHelper.CurrentTestWindow;
        Assert.IsNotNull(window);
        return window!;
    }

    [TestMethod]
    public void SetIconFromFile_NullPath_DoesNotThrow()
    {
        TestWindow().SetIconFromFile(null);
    }

    [TestMethod]
    public void SetIconFromFile_NonExistentFile_DoesNotThrow()
    {
        TestWindow().SetIconFromFile(Path.Combine(_tempDir, "nonexistent.png"));
    }

    [TestMethod]
    public void SetIconFromFile_InvalidImage_DoesNotThrow()
    {
        var path = Path.Combine(_tempDir, "invalid.png");
        File.WriteAllText(path, "not an image");

        TestWindow().SetIconFromFile(path);
    }

    [TestMethod]
    public void SetIconFromFile_ValidImage_DoesNotThrow()
    {
        var path = Path.Combine(_tempDir, "icon.png");
        File.WriteAllBytes(path, Convert.FromBase64String(PngBase64));

        TestWindow().SetIconFromFile(path);
    }
}
