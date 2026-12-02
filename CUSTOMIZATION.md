# Customization

This guide explains how to rebrand the crash reporter with your own logo, colors,
and window title.

<img src=".github/screenshots/screenshot-custom.png" alt="Custom crash reporter" width="600">

## Logo / Icon

All paths below are relative to `Sentry.CrashReporter/`.

### Header logo

The header logo is displayed in the top-right corner of the main view
(`Views/HeaderView.cs:43-47`).

Replace the following files:

| File | Description |
|------|-------------|
| `Assets/AppLogo.light.png` | Light theme (1x) |
| `Assets/AppLogo.light.scale-200.png` | Light theme (2x) |
| `Assets/AppLogo.dark.png` | Dark theme (1x) |
| `Assets/AppLogo.dark.scale-200.png` | Dark theme (2x) |
| `Assets/AppLogo.png` | Fallback (1x) |
| `Assets/AppLogo.scale-200.png` | Fallback (2x) |

The theme-to-file mapping is defined in `Styles/Images.xaml` via the
`AppLogoIcon` resource key.

### Window / taskbar icon

Replace `Assets/Icons/icon.svg`. This is set in `App.xaml.cs:115` via
`SetWindowIcon()`.

### Multi-scale conventions

See `Assets/SharedAssets.md` for naming conventions and the scale-to-platform
mapping table (e.g. `scale-100` = iOS @1x, `scale-200` = iOS @2x / Android
xhdpi).

## Colors

All color resources are defined in `App.xaml` inside the `<ResourceDictionary>`.

### Accent color

The primary brand color used for buttons and highlights, defined in both the
`Light` and `Dark` theme dictionaries (`App.xaml:15-21` and `App.xaml:27-33`):

```xml
<Color x:Key="SystemAccentColor">#8866FF</Color>
<Color x:Key="SystemAccentColorLight1">#9C7FFF</Color>
<Color x:Key="SystemAccentColorLight2">#7554FF</Color>
<Color x:Key="SystemAccentColorLight3">#B08CFF</Color>
<Color x:Key="SystemAccentColorDark1">#7554FF</Color>
<Color x:Key="SystemAccentColorDark2">#5A3FCC</Color>
<Color x:Key="SystemAccentColorDark3">#3F2B99</Color>
```

Replace `#8866FF` with your brand color and adjust the Light/Dark variants
accordingly.

### Accent button foreground

The text color on accent-colored buttons for each theme (`App.xaml:13-38`):

```xml
<ResourceDictionary.ThemeDictionaries>
    <ResourceDictionary x:Key="Light">
        ...
        <Color x:Key="AccentButtonForegroundColor">#FFFFFF</Color>
    </ResourceDictionary>
    <ResourceDictionary x:Key="Dark">
        ...
        <Color x:Key="AccentButtonForegroundColor">#FFFFFF</Color>
    </ResourceDictionary>
</ResourceDictionary.ThemeDictionaries>
```

### Selected text background

The highlight behind selected text for each theme (`App.xaml:13-38`). Selected
text is always drawn in white, so keep the highlight dark enough for white text:

```xml
<ResourceDictionary.ThemeDictionaries>
    <ResourceDictionary x:Key="Light">
        ...
        <Color x:Key="SelectedTextBackgroundColor">#8866FF</Color>
    </ResourceDictionary>
    <ResourceDictionary x:Key="Dark">
        ...
        <Color x:Key="SelectedTextBackgroundColor">#8866FF</Color>
    </ResourceDictionary>
</ResourceDictionary.ThemeDictionaries>
```

### Background color

The background color of the window content for each theme (`App.xaml:13-38`):

```xml
<ResourceDictionary.ThemeDictionaries>
    <ResourceDictionary x:Key="Light">
        ...
        <Color x:Key="BackgroundColor">#FFFFFF</Color>
    </ResourceDictionary>
    <ResourceDictionary x:Key="Dark">
        ...
        <Color x:Key="BackgroundColor">#000000</Color>
    </ResourceDictionary>
</ResourceDictionary.ThemeDictionaries>
```

Text colors follow the theme, so keep the light background light and the dark
background dark.

## Window Title, Header Text & Close Behavior

These are defined as resources in `App.xaml`:

```xml
<x:String x:Key="WindowTitle">Sentry Crash Reporter</x:String>
<x:Boolean x:Key="WindowClosable">True</x:Boolean>
<x:String x:Key="HeaderText">Report a Bug</x:String>
```

Setting `WindowClosable` to `False` disables the native close button and hides
the Cancel button. The close button is re-enabled if the report cannot be
submitted.

## Runtime Customization

Instead of editing source files and rebuilding, you can override the look-and-feel
at runtime by placing an `appsettings.json` file in one of the search locations.
Values in this file override the compiled-in defaults from `App.xaml`.

### Search order

The crash reporter looks for `appsettings.json` in the following locations (first
match wins):

1. The envelope's directory (e.g. `.sentry-native/external/`)
2. The envelope's parent directory (e.g. `.sentry-native/`)
3. The application directory (next to the binary)

This allows sentry-native integrations (e.g. sentry-unreal) to write per-project
settings into the sentry-native database directory.

### Example

```
.sentry-native/
├── appsettings.json
└── ...
```

```json
{
  "AppConfig": {
    "WindowTitle": "My Crash Reporter",
    "WindowClosable": false,
    "HeaderText": "Something Went Wrong",
    "HeaderDescription": "Sorry about that! Tell us what you were doing and we'll look into it.",
    "SubmitButton": "Send Report",
    "CacheKeep": "Always",
    "AppIcon": "branding/icon.png",
    "LogoLight": "branding/logo-light.png",
    "AccentLight": "#5E81AC",
    "BackgroundLight": "#ECEFF4",
    "LogoDark": "branding/logo-dark.png",
    "AccentDark": "#88C0D0",
    "BackgroundDark": "#2E3440"
  }
}
```

The colors come from the [Nord](https://www.nordtheme.com/) palette, with its
own accent and background for each theme.

### Supported keys

| Key | Description |
|-----|-------------|
| `WindowTitle` | Window title bar text. |
| `WindowClosable` | Whether the window can be closed by the user. Defaults to `true`. |
| `HeaderText` | Header text shown in the main view. |
| `HeaderDescription` | Description text below the header. Hidden when empty. |
| `CancelButton` | Cancel button label. Set to empty string to hide the button. |
| `SubmitButton` | Submit button label. |
| `CacheKeep` | Initial cache mode when the user has not selected one. Supported values: `None`, `Offline`, `Always`. Defaults to `Offline`. |
| `Views` | Views to show, in tab order. Supported values: `feedback`, `tags`, `contexts`, `extra`, `sdk`, `user`, `attachments`, `stacktrace`, `envelope`. The first listed view that has data is selected at startup. If none of the listed views has data, the feedback view is shown, even when it is not listed. Unknown names are ignored. Shows all views in the default order when omitted. |
| `Theme` | Color theme. Supported values: `System`, `Light`, `Dark`. Defaults to `System` (follows the system theme). |
| `AppIcon` | Path to a custom app icon image, shown in the window title bar and taskbar (relative to the binary or absolute). PNG and ICO are supported. Use a square image; other aspect ratios are stretched to fit. Currently takes effect on Windows only. |
| `Logo`<br>`LogoLight`<br>`LogoDark` | Path to a custom logo image (relative to the binary or absolute). `Logo` applies to both themes, and `LogoLight` and `LogoDark` override it for the light and dark theme. |
| `Accent`<br>`AccentLight`<br>`AccentDark` | Primary brand color (`#RRGGBB` or `#AARRGGBB`). `Accent` applies to both themes, and `AccentLight` and `AccentDark` override it for the light and dark theme. `SystemAccentColor` is a legacy name for `Accent`. |
| `Background`<br>`BackgroundLight`<br>`BackgroundDark` | Page background color (`#RRGGBB`). `Background` applies to both themes, and `BackgroundLight` and `BackgroundDark` override it for the light and dark theme. Text colors follow the theme, so keep the light background light and the dark background dark. |

### Derived colors

These colors are derived from the accent and the background for each theme. A
value set here applies to both themes, so set them only to fine-tune the result.

| Key | Description |
|-----|-------------|
| `SystemAccentColorLight1`<br>`SystemAccentColorLight2`<br>`SystemAccentColorLight3` | Lighter shades of the accent. `SystemAccentColorLight2` fills accent buttons, selection indicators, focused text box underlines, and progress indicators in the dark theme. |
| `SystemAccentColorDark1`<br>`SystemAccentColorDark2`<br>`SystemAccentColorDark3` | Darker shades of the accent. `SystemAccentColorDark1` fills the same elements in the light theme. |
| `AccentButtonForeground` | Accent button text color. Picked for contrast against the button fill if omitted. |
