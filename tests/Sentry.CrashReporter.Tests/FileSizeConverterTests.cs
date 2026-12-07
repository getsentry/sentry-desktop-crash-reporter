using Sentry.CrashReporter.Converters;

namespace Sentry.CrashReporter.Tests;

public class FileSizeConverterTests
{
    [TestCase(0, "0.0 B")]
    [TestCase(512, "512.0 B")]
    [TestCase(1024, "1.0 KiB")]
    [TestCase(1536, "1.5 KiB")]
    [TestCase(97480704, "93.0 MiB")]
    [TestCase(65588928512, "61.1 GiB")]
    [TestCase(1099511627776, "1.0 TiB")]
    public void Format_UsesBase2Units(long bytes, string expected)
    {
        Assert.That(FileSizeConverter.Format(bytes), Is.EqualTo(expected));
    }
}
