namespace Lyt.Jigsaw;

using Lyt.Avalonia.Mvvm.Input;
using Lyt.Avalonia.Mvvm.Notifying;
using Lyt.Framework.Interfaces.Notifying;

public partial class App : ApplicationBase
{
    public const string Organization = "Lyt";
    public const string Application = "Jigsaw";
    public const string RootNamespace = "Lyt.Jigsaw";
    public const string AssemblyName = "Lyt.Jigsaw";
    public const string AssetsFolder = "Assets";

    public App() : base(
        App.Organization,
        App.Application,
        App.RootNamespace,
        InitializeHosting,
        GetModelTypes,
        singleInstanceRequested: false,
        splashImageUri: null,
        appSplashWindow: new SplashWindow()
        )
    {
        // This should be empty, use the OnStartup override
        Instance = this;
        Debug.WriteLine("App Instance created");
    }

#pragma warning disable CS8618 
    // Non-nullable field must contain a non-null value when exiting constructor. 
    public static App Instance { get; private set; }
#pragma warning restore CS8618 

    private static Tuple<Type, Type> LoggerService =>
            Debugger.IsAttached ?
                Service<ILogger, LogViewerWindow>() :
                Service<ILogger, Logger>();

    public bool RestartRequired { get; set; }

    public static List<Type> GetModelTypes()
        => [typeof(FileManagerModel), typeof(JigsawModel)];

    public static IHost InitializeHosting()
    {
        IServiceCollection? registeredServices = null;
        var host = Host.CreateDefaultBuilder()
            .ConfigureServices((_0, services) =>
            {
                // Register the app
                _ = services.AddSingleton<IApplicationBase>(App.Instance);

                // Always Main Window 
                _ = services.AddSingleton<Window, MainWindow>();

                // The Application Model, also  a singleton, no need here to also add it without the inferface  
                _ = services.AddSingleton<IApplicationModel, ApplicationModelBase>(); // Top level model

                // Models 
                _ = services.AddSingleton<FileManagerModel>();
                _ = services.AddSingleton<JigsawModel>();

                // Singletons, they do not need an interface. 
                //
                // Shell 
                _ = services.AddSingleton<Keyboard>();
                _ = services.AddSingleton<ShellViewModel>();
                //
                // Views and ViewModels 
                _ = services.AddSingleton<PuzzleViewModel>();
                _ = services.AddSingleton<PuzzleToolbarViewModel>();
                _ = services.AddSingleton<CollectionViewModel>();
                _ = services.AddSingleton<CollectionToolbarViewModel>();
                _ = services.AddSingleton<IntroViewModel>();
                _ = services.AddSingleton<IntroToolbarViewModel>();
                _ = services.AddSingleton<LanguageViewModel>();
                _ = services.AddSingleton<LanguageToolbarViewModel>();

                // Logging Services, pick one 
#if DEBUG
                if (Debugger.IsAttached)
                {
                    _ = services.AddSingleton<ILogger, BasicLogger>();
                }
                else
                {
                    _ = services.AddSingleton<ILogger, LogViewerWindow>();
                }
#else
                Lyt.FileLogger.FileLogger.AppName = Application; 
                _ = services.AddSingleton<ILogger, Lyt.FileLogger.FileLogger>();
#endif

                // Services, all must comply to a specific interface 
                _ = services.AddSingleton<IAnimationService, AnimationService>();
                _ = services.AddSingleton<ILocalizer, LocalizerModel>();
                _ = services.AddSingleton<IDialogService, DialogService>();
                _ = services.AddSingleton<IDispatch, Dispatch>();
                _ = services.AddSingleton<IProfiler, Profiler>();
                _ = services.AddSingleton<IToaster, Toaster>();
                _ = services.AddSingleton<IRandomizer, Randomizer>();

                registeredServices = services;

            }).Build();

        return host;
    }



    protected override async Task OnStartupBegin()
    {
        ViewModel.TypeInitialize(ApplicationBase.AppHost);

        var logger = App.GetRequiredService<ILogger>();
        logger.Debug("OnStartupBegin begins");

        // This needs to complete before all models are initialized.
        var fileManager = App.GetRequiredService<FileManagerModel>();
        await fileManager.Configure(
            new FileManagerConfiguration(
                App.Organization, App.Application, App.RootNamespace, App.AssemblyName, App.AssetsFolder));

        // The localizer needs the File Manager, do not change the order.
        var localizer = App.GetRequiredService<ILocalizer>();
        await localizer.Configure(
            new LocalizerConfiguration
            {
                Assembly = Assembly.GetExecutingAssembly(),
                AssemblyName = App.AssemblyName,
                Languages =
                [
                    // Not supported by Libre: "hy-AM", Will be maybe Replaced by Vietnamese ("vi-VI")

                    // Master, See *Languages.json in Tools folder 
                    "en-US", 

                    // Human Translated, with some machine help
                    "fr-FR", "it-IT",

                    // Partially Human Translated, with a lot of machine help
                    "es-ES", 

                    // Fully Auto Translated
                    "uk-UA", "bg-BG", "el-GR", "de-DE",
                    "jp-JP", "ko-KO", "zh-CN", "zh-TW",
                    "hi-IN", "bn-BD", "hu-HU", 
                    
                    // LATER maybe 
                    // "vi-VI",

                    // LATER maybe 
                    // New 
                    // "pt-PT", "th-TH"
                ],
                // Use default for all other config parameters of the Localizer 
            });

        logger.Debug("OnStartupBegin complete");
    }

    protected override Task OnShutdownComplete()
    {
        var logger = App.GetRequiredService<ILogger>();
        logger.Debug("On Shutdown Complete");

        if (this.RestartRequired)
        {
            logger.Debug("On Shutdown Complete: Restart Required");
            var process = Process.GetCurrentProcess();
            if ((process is not null) && (process.MainModule is not null))
            {
                Process.Start(process.MainModule.FileName);
            }
        }

        return Task.CompletedTask;
    }

    // Why does it need to be there ??? 
    public override void Initialize() => AvaloniaXamlLoader.Load(this);
}
