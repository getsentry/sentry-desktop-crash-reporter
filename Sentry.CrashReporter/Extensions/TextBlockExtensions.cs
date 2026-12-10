namespace Sentry.CrashReporter.Extensions;

public static class TextBlockExtensions
{
    private const string SourceCodePro = "ms-appx:///Assets/Fonts/SourceCodePro/SourceCodePro-Regular.ttf#Source Code Pro";

    public static TextBlock WithTextSelection(this TextBlock textBlock, bool enabled = true)
    {
        return textBlock
            .IsTextSelectionEnabled(enabled)
            .SelectionHighlightColor(ThemeResource.Get<SolidColorBrush>("SelectedTextBackgroundColorBrush"));
    }

    public static TextBlock WithSourceCodePro(this TextBlock textBlock)
    {
        return textBlock
            .FontFamily(SourceCodePro);
    }

    public static TextBox WithSourceCodePro(this TextBox textBox)
    {
        return textBox
            .FontFamily(SourceCodePro);
    }
}
