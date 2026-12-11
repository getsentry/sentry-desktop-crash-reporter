using System.Globalization;

namespace Sentry.CrashReporter.Converters;

public partial class FileSizeConverter : IValueConverter
{
    private static readonly string[] Units = ["KiB", "MiB", "GiB", "TiB", "PiB", "EiB"];

    // https://github.com/getsentry/sentry/blob/master/static/app/utils/bytes/formatBytesBase2.tsx
    public static string Format(long bytes)
    {
        double size = bytes;
        var unit = "B";
        for (var i = 0; Math.Abs(size) >= 1024; i++)
        {
            size /= 1024;
            unit = Units[i];
        }

        return $"{size.ToString("F1", CultureInfo.InvariantCulture)} {unit}";
    }

    public object Convert(object value, Type targetType, object parameter, string language)
        => value is long length ? Format(length) : string.Empty;

    public object ConvertBack(object value, Type targetType, object parameter, string language)
        => throw new NotSupportedException();
}
