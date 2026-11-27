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

The primary brand color used for buttons and highlights (`App.xaml:22-28`):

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

The text color on accent-colored buttons for each theme (`App.xaml:13-20`):

```xml
<ResourceDictionary.ThemeDictionaries>
    <ResourceDictionary x:Key="Light">
        <Color x:Key="AccentButtonForegroundColor">#FFFFFF</Color>
    </ResourceDictionary>
    <ResourceDictionary x:Key="Dark">
        <Color x:Key="AccentButtonForegroundColor">#FFFFFF</Color>
    </ResourceDictionary>
</ResourceDictionary.ThemeDictionaries>
```

## Window Title, Header Text & Close Behavior

These are defined as resources in `App.xaml`:

```xml
<x:String x:Key="WindowTitle">Sentry Crash Reporter</x:String>
<x:Boolean x:Key="WindowClosable">True</x:Boolean>
<x:String x:Key="HeaderText">Report a Bug</x:String>
```

Setting `WindowClosable` to `False` disables the native close button and hides
the Cancel button.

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
    "CacheKeep": "Always",
    "LogoLight": "branding/logo-light.png",
    "LogoDark": "branding/logo-dark.png",
    "AppIcon": "branding/icon.png",
    "SystemAccentColor": "#4CAF50"
  }
}
```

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
| `LogoLight` | Path to a custom logo image for light theme (relative to the binary or absolute). |
| `LogoDark` | Path to a custom logo image for dark theme (relative to the binary or absolute). |
| `AppIcon` | Path to a custom app icon image, shown in the window title bar and taskbar (relative to the binary or absolute). PNG and ICO are supported. Use a square image; other aspect ratios are stretched to fit. Currently takes effect on Windows only. |
| `SystemAccentColor` | Primary brand color (`#RRGGBB` or `#AARRGGBB`). |
| `SystemAccentColorLight1` – `Light3` | Optional light variants. Auto-derived if omitted. |
| `SystemAccentColorDark1` – `Dark3` | Optional dark variants. Auto-derived if omitted. |
| `AccentButtonForeground` | Button text color. Auto-derived from contrast if omitted. |
