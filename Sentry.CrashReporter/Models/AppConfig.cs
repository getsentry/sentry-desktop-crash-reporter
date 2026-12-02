using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.UI.Xaml.Media.Imaging;
using Sentry.CrashReporter.Extensions;
using Sentry.CrashReporter.Services;
using Path = System.IO.Path;

namespace Sentry.CrashReporter.Models;

[JsonSourceGenerationOptions(PropertyNameCaseInsensitive = true)]
[JsonSerializable(typeof(AppConfig))]
internal partial class AppConfigJsonContext : JsonSerializerContext;

public record AppConfig
{
    public string? Environment { get; init; }
    public string? WindowTitle { get; init; }
    public string? HeaderText { get; init; }
    public string? HeaderDescription { get; init; }
    public string? CancelButton { get; init; }
    public string? SubmitButton { get; init; }
    public string? Accent { get; init; }
    public string? AccentLight { get; init; }
    public string? AccentDark { get; init; }
    public string? SystemAccentColor { get; init; }
    public string? SystemAccentColorLight1 { get; init; }
    public string? SystemAccentColorLight2 { get; init; }
    public string? SystemAccentColorLight3 { get; init; }
    public string? SystemAccentColorDark1 { get; init; }
    public string? SystemAccentColorDark2 { get; init; }
    public string? SystemAccentColorDark3 { get; init; }
    public string? AccentButtonForeground { get; init; }
    public string? Background { get; init; }
    public string? BackgroundLight { get; init; }
    public string? BackgroundDark { get; init; }
    public bool? WindowClosable { get; init; }
    public string? Logo { get; init; }
    public string? LogoLight { get; init; }
    public string? LogoDark { get; init; }
    public string? AppIcon { get; init; }
    [JsonConverter(typeof(JsonStringEnumConverter<CacheKeep>))]
    public CacheKeep? CacheKeep { get; init; }
    public string[]? Views { get; init; }
    [JsonConverter(typeof(JsonStringEnumConverter<AppTheme>))]
    public AppTheme? Theme { get; init; }

    private const string FileName = "appsettings.json";

    public static AppConfig? Load(params string?[] searchPaths)
    {
        foreach (var dir in searchPaths)
        {
            if (string.IsNullOrEmpty(dir))
            {
                continue;
            }
            var path = Path.Combine(dir, FileName);
            if (!File.Exists(path))
            {
                continue;
            }
            try
            {
                using var stream = File.OpenRead(path);
                using var doc = JsonDocument.Parse(stream);
                if (doc.RootElement.TryGetProperty("AppConfig", out var section))
                {
                    return JsonSerializer.Deserialize(section.GetRawText(), AppConfigJsonContext.Default.AppConfig);
                }
            }
            catch (Exception ex)
            {
                // never fail to launch due to custom config parsing
                typeof(AppConfig).Log().LogWarning(ex, "Failed to load config: {Path}", path);
            }
        }
        return null;
    }

    public void Apply(ResourceDictionary resources)
    {
        ApplyTheme(resources, "Light", AccentLight, BackgroundLight, Colors.White);
        ApplyTheme(resources, "Dark", AccentDark, BackgroundDark, Colors.Black);

        if (WindowTitle is not null)
        {
            resources["WindowTitle"] = WindowTitle;
        }

        if (HeaderText is not null)
        {
            resources["HeaderText"] = HeaderText;
        }

        if (HeaderDescription is not null)
        {
            resources["HeaderDescription"] = HeaderDescription;
        }

        if (CancelButton is not null)
        {
            resources["CancelButton"] = CancelButton;
        }

        if (SubmitButton is not null)
        {
            resources["SubmitButton"] = SubmitButton;
        }

        if (WindowClosable is not null)
        {
            resources["WindowClosable"] = WindowClosable;
        }

        ApplyLogoOverride(resources, string.IsNullOrEmpty(LogoLight) ? Logo : LogoLight, "Light");
        ApplyLogoOverride(resources, string.IsNullOrEmpty(LogoDark) ? Logo : LogoDark, "Dark");
    }

    public string? GetAppIconPath() =>
        string.IsNullOrEmpty(AppIcon) ? null : ResolvePath(AppIcon);

    public ApplicationTheme? GetRequestedTheme() => Theme switch
    {
        AppTheme.Light => ApplicationTheme.Light,
        AppTheme.Dark => ApplicationTheme.Dark,
        _ => null
    };

    private static string ResolvePath(string path) =>
        Path.IsPathRooted(path)
            ? path
            : Path.Combine(AppContext.BaseDirectory, path);

    private void ApplyTheme(ResourceDictionary resources, string themeKey, string? accentOverride, string? backgroundOverride, Color defaultBackground)
    {
        var background = ColorExtensions.TryParseHex(backgroundOverride) ?? ColorExtensions.TryParseHex(Background);
        if (background is { } bg)
        {
            ApplyThemeColor(resources, "BackgroundColor", bg, themeKey);
        }

        if ((ColorExtensions.TryParseHex(accentOverride) ?? ColorExtensions.TryParseHex(Accent) ?? ColorExtensions.TryParseHex(SystemAccentColor)) is { } accent)
        {
            var light2 = ColorExtensions.TryParseHex(SystemAccentColorLight2) ?? ColorExtensions.Lighten(accent, 0.20f);
            var dark1 = ColorExtensions.TryParseHex(SystemAccentColorDark1) ?? ColorExtensions.Darken(accent, 0.10f);
            ApplyThemeColor(resources, "SystemAccentColor", accent, themeKey);
            ApplyThemeColor(resources, "SystemAccentColorLight1", ColorExtensions.TryParseHex(SystemAccentColorLight1) ?? ColorExtensions.Lighten(accent, 0.10f), themeKey);
            ApplyThemeColor(resources, "SystemAccentColorLight2", light2, themeKey);
            ApplyThemeColor(resources, "SystemAccentColorLight3", ColorExtensions.TryParseHex(SystemAccentColorLight3) ?? ColorExtensions.Lighten(accent, 0.30f), themeKey);
            ApplyThemeColor(resources, "SystemAccentColorDark1", dark1, themeKey);
            ApplyThemeColor(resources, "SystemAccentColorDark2", ColorExtensions.TryParseHex(SystemAccentColorDark2) ?? ColorExtensions.Darken(accent, 0.20f), themeKey);
            ApplyThemeColor(resources, "SystemAccentColorDark3", ColorExtensions.TryParseHex(SystemAccentColorDark3) ?? ColorExtensions.Darken(accent, 0.35f), themeKey);

            // Fluent fills accent buttons with Dark1 in light theme and Light2 in dark theme,
            // so contrast against that fill as rendered over the theme's page background
            var fill = themeKey == "Dark" ? light2 : dark1;
            var fg = ColorExtensions.TryParseHex(AccentButtonForeground);
            ApplyThemeColor(resources, "AccentButtonForegroundColor", fg ?? ColorExtensions.ContrastForeground(ColorExtensions.Composite(fill, background ?? defaultBackground)), themeKey);

            // Uno draws selected text in white, so darken the accent behind it until white contrasts
            ApplyThemeColor(resources, "SelectedTextBackgroundColor", ColorExtensions.DarkenForWhiteText(ColorExtensions.Composite(accent, background ?? defaultBackground)), themeKey);
        }
    }

    private static void ApplyThemeColor(ResourceDictionary resources, string key, Color color, string themeKey)
    {
        if (!resources.ThemeDictionaries.TryGetValue(themeKey, out var themeObj) ||
            themeObj is not ResourceDictionary themeDict)
        {
            themeDict = new ResourceDictionary();
            resources.ThemeDictionaries[themeKey] = themeDict;
        }

        themeDict[key] = color;
    }

    private static void ApplyLogoOverride(ResourceDictionary resources, string? logoPath, string themeKey)
    {
        if (string.IsNullOrEmpty(logoPath))
        {
            return;
        }

        var fullPath = ResolvePath(logoPath);

        try
        {
            var imageSource = new BitmapImage(new Uri(fullPath));

            var imagesDict = resources.MergedDictionaries
                .FirstOrDefault(d => d.Source?.OriginalString.Contains("Images.xaml") == true);

            if (imagesDict?.ThemeDictionaries.TryGetValue(themeKey, out var themeObj) == true &&
                themeObj is ResourceDictionary themeDict)
            {
                themeDict["AppLogoIcon"] = imageSource;
            }
        }
        catch (Exception ex)
        {
            typeof(AppConfig).Log().LogWarning(ex, "Failed to load {Theme} logo: {Path}", themeKey, fullPath);
        }
    }
}
