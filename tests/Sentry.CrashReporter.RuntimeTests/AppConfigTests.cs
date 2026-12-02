using Windows.UI;
using ColorExtensions = Sentry.CrashReporter.Extensions.ColorExtensions;

namespace Sentry.CrashReporter.RuntimeTests;

[TestClass]
[RunsOnUIThread]
public class AppConfigTests
{
    [TestMethod]
    public void Apply_AccentColor_SetsAccentResources()
    {
        var config = new AppConfig { SystemAccentColor = "#FF6600" };
        var resources = new ResourceDictionary();

        config.Apply(resources);

        var accent = ColorExtensions.ParseHex("#FF6600");
        foreach (var theme in new[] { "Light", "Dark" })
        {
            Assert.AreEqual(accent, GetThemeColor(resources, theme, "SystemAccentColor"));
            Assert.AreEqual(ColorExtensions.Lighten(accent, 0.10f), GetThemeColor(resources, theme, "SystemAccentColorLight1"));
            Assert.AreEqual(ColorExtensions.Lighten(accent, 0.20f), GetThemeColor(resources, theme, "SystemAccentColorLight2"));
            Assert.AreEqual(ColorExtensions.Lighten(accent, 0.30f), GetThemeColor(resources, theme, "SystemAccentColorLight3"));
            Assert.AreEqual(ColorExtensions.Darken(accent, 0.10f), GetThemeColor(resources, theme, "SystemAccentColorDark1"));
            Assert.AreEqual(ColorExtensions.Darken(accent, 0.20f), GetThemeColor(resources, theme, "SystemAccentColorDark2"));
            Assert.AreEqual(ColorExtensions.Darken(accent, 0.35f), GetThemeColor(resources, theme, "SystemAccentColorDark3"));
        }
    }

    [TestMethod]
    public void Apply_AccentLightDark_DerivesShadesPerTheme()
    {
        var config = new AppConfig { AccentLight = "#FF6600", AccentDark = "#0066FF" };
        var resources = new ResourceDictionary();

        config.Apply(resources);

        var light = ColorExtensions.ParseHex("#FF6600");
        var dark = ColorExtensions.ParseHex("#0066FF");
        Assert.AreEqual(light, GetThemeColor(resources, "Light", "SystemAccentColor"));
        Assert.AreEqual(ColorExtensions.Darken(light, 0.10f), GetThemeColor(resources, "Light", "SystemAccentColorDark1"));
        Assert.AreEqual(dark, GetThemeColor(resources, "Dark", "SystemAccentColor"));
        Assert.AreEqual(ColorExtensions.Lighten(dark, 0.20f), GetThemeColor(resources, "Dark", "SystemAccentColorLight2"));
    }

    [TestMethod]
    public void Apply_Accent_MostSpecificWins()
    {
        var config = new AppConfig { SystemAccentColor = "#111111", Accent = "#FF6600", AccentDark = "#0066FF" };
        var resources = new ResourceDictionary();

        config.Apply(resources);

        Assert.AreEqual(ColorExtensions.ParseHex("#FF6600"), GetThemeColor(resources, "Light", "SystemAccentColor"));
        Assert.AreEqual(ColorExtensions.ParseHex("#0066FF"), GetThemeColor(resources, "Dark", "SystemAccentColor"));
    }

    [TestMethod]
    public void Apply_DarkAccentColor_SetsWhiteForeground()
    {
        var config = new AppConfig { SystemAccentColor = "#000000" };
        var resources = new ResourceDictionary();

        config.Apply(resources);

        Assert.AreEqual(Color.FromArgb(0xFF, 0xFF, 0xFF, 0xFF), GetForeground(resources, "Light"));
        Assert.AreEqual(Color.FromArgb(0xFF, 0xFF, 0xFF, 0xFF), GetForeground(resources, "Dark"));
    }

    [TestMethod]
    public void Apply_LightAccentColor_SetsBlackForeground()
    {
        var config = new AppConfig { SystemAccentColor = "#FFFF00" };
        var resources = new ResourceDictionary();

        config.Apply(resources);

        Assert.AreEqual(Color.FromArgb(0xFF, 0x00, 0x00, 0x00), GetForeground(resources, "Light"));
        Assert.AreEqual(Color.FromArgb(0xFF, 0x00, 0x00, 0x00), GetForeground(resources, "Dark"));
    }

    [TestMethod]
    public void Apply_TranslucentAccentColor_SetsForegroundPerTheme()
    {
        var config = new AppConfig { SystemAccentColor = "#40FF0000" };
        var resources = new ResourceDictionary();

        config.Apply(resources);

        Assert.AreEqual(Color.FromArgb(0xFF, 0x00, 0x00, 0x00), GetForeground(resources, "Light"));
        Assert.AreEqual(Color.FromArgb(0xFF, 0xFF, 0xFF, 0xFF), GetForeground(resources, "Dark"));
    }

    [TestMethod]
    public void Apply_MidtoneAccentColor_ContrastsWithButtonFill()
    {
        var config = new AppConfig { Accent = "#5E81AC", AccentDark = "#88C0D0" };
        var resources = new ResourceDictionary();

        config.Apply(resources);

        Assert.AreEqual(Color.FromArgb(0xFF, 0xFF, 0xFF, 0xFF), GetForeground(resources, "Light"));
        Assert.AreEqual(Color.FromArgb(0xFF, 0x00, 0x00, 0x00), GetForeground(resources, "Dark"));
    }

    [TestMethod]
    public void Apply_LightAccentColor_DarkensSelectedTextBackground()
    {
        var config = new AppConfig { Accent = "#88C0D0" };
        var resources = new ResourceDictionary();

        config.Apply(resources);

        foreach (var theme in new[] { "Light", "Dark" })
        {
            var selection = GetThemeColor(resources, theme, "SelectedTextBackgroundColor");
            Assert.AreNotEqual(ColorExtensions.ParseHex("#88C0D0"), selection);
            Assert.AreEqual(Color.FromArgb(0xFF, 0xFF, 0xFF, 0xFF), ColorExtensions.ContrastForeground(selection));
        }
    }

    [TestMethod]
    public void Apply_AccentButtonForeground_SetsForegroundForBothThemes()
    {
        var config = new AppConfig { SystemAccentColor = "#40FF0000", AccentButtonForeground = "#123456" };
        var resources = new ResourceDictionary();

        config.Apply(resources);

        Assert.AreEqual(ColorExtensions.ParseHex("#123456"), GetForeground(resources, "Light"));
        Assert.AreEqual(ColorExtensions.ParseHex("#123456"), GetForeground(resources, "Dark"));
    }

    [TestMethod]
    public void Apply_Background_MostSpecificWins()
    {
        var config = new AppConfig { Background = "#FFF8E1", BackgroundDark = "#1A237E" };
        var resources = new ResourceDictionary();

        config.Apply(resources);

        Assert.AreEqual(ColorExtensions.ParseHex("#FFF8E1"), GetThemeColor(resources, "Light", "BackgroundColor"));
        Assert.AreEqual(ColorExtensions.ParseHex("#1A237E"), GetThemeColor(resources, "Dark", "BackgroundColor"));
    }

    [TestMethod]
    public void Apply_InvalidThemeVariant_FallsBack()
    {
        var config = new AppConfig { Accent = "#FF6600", AccentDark = "", Background = "#FFF8E1", BackgroundLight = "nope" };
        var resources = new ResourceDictionary();

        config.Apply(resources);

        Assert.AreEqual(ColorExtensions.ParseHex("#FF6600"), GetThemeColor(resources, "Dark", "SystemAccentColor"));
        Assert.AreEqual(ColorExtensions.ParseHex("#FFF8E1"), GetThemeColor(resources, "Light", "BackgroundColor"));
    }

    [TestMethod]
    public void Apply_TranslucentAccentColor_ContrastsWithBackground()
    {
        var config = new AppConfig { SystemAccentColor = "#40FF0000", BackgroundLight = "#000000", BackgroundDark = "#FFFFFF" };
        var resources = new ResourceDictionary();

        config.Apply(resources);

        Assert.AreEqual(Color.FromArgb(0xFF, 0xFF, 0xFF, 0xFF), GetForeground(resources, "Light"));
        Assert.AreEqual(Color.FromArgb(0xFF, 0x00, 0x00, 0x00), GetForeground(resources, "Dark"));
    }

    [TestMethod]
    public void Apply_NoAccentColor_DoesNotSetAccentResources()
    {
        var config = new AppConfig { WindowTitle = "Test" };
        var resources = new ResourceDictionary();

        config.Apply(resources);

        Assert.AreEqual(1, resources.Count);
        Assert.AreEqual(0, resources.ThemeDictionaries.Count);
    }

    [TestMethod]
    public void Apply_WindowTitle_SetsResource()
    {
        var config = new AppConfig { WindowTitle = "Custom Title" };
        var resources = new ResourceDictionary();

        config.Apply(resources);

        Assert.AreEqual("Custom Title", resources["WindowTitle"]);
    }

    [TestMethod]
    public void Apply_NoWindowTitle_DoesNotSetResource()
    {
        var config = new AppConfig();
        var resources = new ResourceDictionary
        {
            ["WindowTitle"] = "Original"
        };

        config.Apply(resources);

        Assert.AreEqual("Original", resources["WindowTitle"]);
    }

    [TestMethod]
    public void Apply_HeaderText_SetsResource()
    {
        var config = new AppConfig { HeaderText = "Custom Header" };
        var resources = new ResourceDictionary();

        config.Apply(resources);

        Assert.AreEqual("Custom Header", resources["HeaderText"]);
    }

    [TestMethod]
    public void Apply_NoHeaderText_DoesNotSetResource()
    {
        var config = new AppConfig();
        var resources = new ResourceDictionary
        {
            ["HeaderText"] = "Original"
        };

        config.Apply(resources);

        Assert.AreEqual("Original", resources["HeaderText"]);
    }

    [TestMethod]
    public void Apply_HeaderDescription_SetsResource()
    {
        var config = new AppConfig { HeaderDescription = "Please describe what happened." };
        var resources = new ResourceDictionary();

        config.Apply(resources);

        Assert.AreEqual("Please describe what happened.", resources["HeaderDescription"]);
    }

    [TestMethod]
    public void Apply_NoHeaderDescription_DoesNotSetResource()
    {
        var config = new AppConfig();
        var resources = new ResourceDictionary
        {
            ["HeaderDescription"] = "Original"
        };

        config.Apply(resources);

        Assert.AreEqual("Original", resources["HeaderDescription"]);
    }

    [TestMethod]
    public void Apply_CancelButtonText_SetsResource()
    {
        var config = new AppConfig { CancelButton = "Dismiss" };
        var resources = new ResourceDictionary();

        config.Apply(resources);

        Assert.AreEqual("Dismiss", resources["CancelButton"]);
    }

    [TestMethod]
    public void Apply_EmptyCancelButtonText_SetsEmptyString()
    {
        var config = new AppConfig { CancelButton = "" };
        var resources = new ResourceDictionary();

        config.Apply(resources);

        Assert.AreEqual("", resources["CancelButton"]);
    }

    [TestMethod]
    public void Apply_NoCancelButtonText_DoesNotSetResource()
    {
        var config = new AppConfig();
        var resources = new ResourceDictionary
        {
            ["CancelButton"] = "Original"
        };

        config.Apply(resources);

        Assert.AreEqual("Original", resources["CancelButton"]);
    }

    [TestMethod]
    public void Apply_SubmitButtonText_SetsResource()
    {
        var config = new AppConfig { SubmitButton = "Send" };
        var resources = new ResourceDictionary();

        config.Apply(resources);

        Assert.AreEqual("Send", resources["SubmitButton"]);
    }

    [TestMethod]
    public void Apply_NoSubmitButtonText_DoesNotSetResource()
    {
        var config = new AppConfig();
        var resources = new ResourceDictionary
        {
            ["SubmitButton"] = "Original"
        };

        config.Apply(resources);

        Assert.AreEqual("Original", resources["SubmitButton"]);
    }

    [TestMethod]
    public void Apply_EmptyConfig_DoesNotModifyResources()
    {
        var config = new AppConfig();
        var resources = new ResourceDictionary
        {
            ["WindowTitle"] = "Original",
            ["HeaderText"] = "Original"
        };

        config.Apply(resources);

        Assert.AreEqual(2, resources.Count);
        Assert.AreEqual("Original", resources["WindowTitle"]);
        Assert.AreEqual("Original", resources["HeaderText"]);
    }

    [TestMethod]
    public void Apply_NonExistentLogo_DoesNotThrow()
    {
        var config = new AppConfig { LogoLight = "/nonexistent/logo.png" };
        var resources = new ResourceDictionary();

        config.Apply(resources);
    }

    private static Color GetForeground(ResourceDictionary resources, string theme) =>
        GetThemeColor(resources, theme, "AccentButtonForegroundColor");

    private static Color GetThemeColor(ResourceDictionary resources, string theme, string key) =>
        (Color)((ResourceDictionary)resources.ThemeDictionaries[theme])[key];
}
