using System.Diagnostics.CodeAnalysis;
using System.Net;
using Microsoft.Extensions.Http.Resilience;
using Polly;
using ReactiveUI.Builder;
using ReactiveUI.Reactive.Builder;
using Sentry.CrashReporter.Extensions;
using Sentry.CrashReporter.Services;
using Path = System.IO.Path;
using Sentry.CrashReporter.ViewModels;
using Sentry.CrashReporter.Views;

namespace Sentry.CrashReporter;

public partial class App : Application
{
    internal const int DefaultWindowWidth = 900;
    internal const int DefaultWindowHeight = 600;
    private const int MinWindowWidth = 600;
    private const int MinWindowHeight = 400;

    /// <summary>
    ///     Initializes the singleton application object. This is the first line of authored code
    ///     executed, and as such is the logical equivalent of main() or WinMain().
    /// </summary>
    public App()
    {
        InitializeComponent();
        // Request the configured theme app-wide before any UI exists
        if (Services.GetRequiredService<AppConfig>().GetRequestedTheme() is { } configTheme)
        {
            RequestedTheme = configTheme;
        }
#if GOLDEN_TEST
        // Request the golden theme app-wide before any UI exists, because C# Markup theme
        // resources follow the app theme rather than a theme requested on the root element
        if (GoldenTestCapture.IsEnabled && GoldenTestCapture.Theme is { } theme)
        {
            RequestedTheme = theme;
        }
#endif
    }

    public static IServiceProvider ConfigureServices(StorageFile? file, ICacheService? cache = null)
    {
        var services = new ServiceCollection();
        services.AddHttpClient()
            .ConfigureHttpClientDefaults(b => b.AddStandardResilienceHandler(ConfigureResilience));
        if (file is not null)
        {
            services.AddSingleton<IStorageFile>(file);
        }
        services.AddSingleton<ISentryClient, SentryClient>();
        services.AddSingleton<ICrashReporter, Services.CrashReporter>();
        if (cache is not null)
        {
            services.AddSingleton<ICacheService>(cache);
        }
        else
        {
            services.AddSingleton<ICacheService, CacheService>();
        }
        var envelopeDir = Path.GetDirectoryName(file?.Path);
        var databaseDir = Path.GetDirectoryName(envelopeDir);
        var config = AppConfig.Load(envelopeDir, databaseDir, AppContext.BaseDirectory);
        services.AddSingleton<AppConfig>(config ?? new AppConfig());
        services.AddSingleton<IWindowService, WindowService>();
        services.AddSingleton<IClipboardService, ClipboardService>();
        services.AddSingleton<IFilePickerService, FilePickerService>();
#if __DESKTOP__
        services.AddSingleton<ISymbolDemangler, SymbolicDemangler>();
#else
        services.AddSingleton<ISymbolDemangler, NullDemangler>();
#endif
        Ioc.Default.ConfigureServices(services.BuildServiceProvider());
        return Services;
    }

    public static void ConfigureResilience(HttpStandardResilienceOptions options)
    {
        var maxRetryAttempts = 3; // default
        var retryDelay = TimeSpan.FromSeconds(2); // exponential: 2, 4, 8...
        var totalRetryDelay = TimeSpan.FromTicks(retryDelay.Ticks * ((1L << maxRetryAttempts) - 1));
        var totalRequestTimeout = TimeSpan.FromHours(24); // max

        options.TotalRequestTimeout.Timeout = totalRequestTimeout;
        options.AttemptTimeout.Timeout = (totalRequestTimeout - totalRetryDelay) / (maxRetryAttempts + 1);
        options.CircuitBreaker.SamplingDuration = totalRequestTimeout;
        options.Retry.BackoffType = DelayBackoffType.Exponential;
        options.Retry.UseJitter = false;
        options.Retry.MaxRetryAttempts = maxRetryAttempts;
        options.Retry.Delay = retryDelay;
        options.Retry.ShouldHandle = args => ValueTask.FromResult(
            args.Outcome.Exception is HttpRequestException ||
            (args.Outcome.Result?.StatusCode >= HttpStatusCode.InternalServerError) ||
            args.Outcome.Result?.StatusCode == HttpStatusCode.BadGateway ||
            args.Outcome.Result?.StatusCode == HttpStatusCode.ServiceUnavailable ||
            args.Outcome.Result?.StatusCode == HttpStatusCode.GatewayTimeout ||
            args.Outcome.Result?.StatusCode == HttpStatusCode.RequestTimeout);
    }

    public static bool CanClose =>
        (Application.Current as App)?.Resources["WindowClosable"] as bool? != false;
    public Window? MainWindow { get; private set; }
    protected IHost? Host { get; private set; }
    public static IServiceProvider Services { get; internal set; } = Ioc.Default;

    [UnconditionalSuppressMessage("Trimming", "IL2026",
        Justification = "Uno startup uses reflection-based configuration and navigation APIs; the app registers concrete routes and roots this assembly for trimmed builds.")]
    protected async override void OnLaunched(LaunchActivatedEventArgs args)
    {
        // Load WinUI Resources
        Resources.Build(r => r.Merged(
            new XamlControlsResources()));

        // Load Uno.UI.Toolkit Resources
        Resources.Build(r => r.Merged(
            new ToolkitResources()));

        var builder = this.CreateBuilder(args)
            .Configure(host => host
                .UseToolkitNavigation()
#if DEBUG
                // Switch to Development environment when running in DEBUG
                .UseEnvironment(Environments.Development)
#endif
                .UseLogging((context, logBuilder) =>
                {
                    // Configure log levels for different categories of logging
                    logBuilder
                        .SetMinimumLevel(
                            context.HostingEnvironment.IsDevelopment() ? LogLevel.Information : LogLevel.Warning)

                        // Default filters for core Uno Platform namespaces
                        .CoreLogLevel(LogLevel.Warning);

                    // Uno Platform namespace filter groups
                    // Uncomment individual methods to see more detailed logging
                    //// Generic Xaml events
                    //logBuilder.XamlLogLevel(LogLevel.Debug);
                    //// Layout specific messages
                    //logBuilder.XamlLayoutLogLevel(LogLevel.Debug);
                    //// Storage messages
                    //logBuilder.StorageLogLevel(LogLevel.Debug);
                    //// Binding related messages
                    //logBuilder.XamlBindingLogLevel(LogLevel.Debug);
                    //// Binder memory references tracking
                    //logBuilder.BinderMemoryReferenceLogLevel(LogLevel.Debug);
                    //// DevServer and HotReload related
                    //logBuilder.HotReloadCoreLogLevel(LogLevel.Information);
                    //// Debug JS interop
                    //logBuilder.WebAssemblyLogLevel(LogLevel.Debug);
                }, true)
                .UseConfiguration(configure: configBuilder =>
                    configBuilder
                        .EmbeddedSource<App>()
                        .ContentSource("appsettings.json")
                        .Section<AppConfig>()
                )
                .UseNavigation(RegisterRoutes)
            );
        MainWindow = builder.Window;

        RxAppBuilder.CreateReactiveUIBuilder()
            .WithUno(MainWindow)
            .BuildApp();

        var config = Services.GetRequiredService<AppConfig>();
        config.Apply(Resources);

        MainWindow.Title = (Resources["WindowTitle"] as string)!;
        MainWindow.Resize(DefaultWindowWidth, DefaultWindowHeight);
        MainWindow.SetPreferredMinSize(MinWindowWidth, MinWindowHeight);
        // Golden captures and a configured theme keep the theme requested at startup instead of following the OS
#if !GOLDEN_TEST
        if (config.GetRequestedTheme() is null)
        {
            MainWindow.UseSystemTheme();
        }
#endif
#if DEBUG
        MainWindow.UseStudio();
#endif
        MainWindow.SetWindowIcon();
        MainWindow.SetIconFromFile(config.GetAppIconPath());

        var windowService = Services.GetRequiredService<IWindowService>();
        windowService.Register(MainWindow);
        windowService.SetClosable(CanClose);

        Host = await MainWindow.InitializeNavigationAsync(
            () => Task.FromResult(builder.Build()),
            initialRoute: "Main");
#if GOLDEN_TEST
        if (GoldenTestCapture.IsEnabled)
        {
            await GoldenTestCapture.CaptureAndExitAsync(MainWindow);
        }
#endif
    }

    private static void RegisterRoutes(IViewRegistry views, IRouteRegistry routes)
    {
        views.Register(
            new ViewMap<MainPage, MainViewModel>()
        );
        routes.Register(
            new RouteMap("Main", View: views.FindByView<MainPage>(), IsDefault: true)
        );
    }
}
