using System.Configuration;
using System.Data;
using System.Diagnostics;
using System.IO;
using System.IO.Packaging;
using System.Windows;

using Corathing.Contracts.Services;
using Corathing.Contracts.Utils.Secrets;
using Corathing.Dashboards.WPF.Services;
using Corathing.Organizer.Services;
using Corathing.Organizer.WPF.Controls;
using Corathing.Organizer.WPF.Models;
using Corathing.Organizer.WPF.Resources;
using Corathing.Organizer.WPF.Services;
using Corathing.Organizer.WPF.Utils;
using Corathing.Organizer.WPF.ViewModels;
using Corathing.Organizer.WPF.Views;
using Corathing.Widgets.Basics.Resources;

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

using Wpf.Ui;

using Application = System.Windows.Application;
using INavigationDialogService = Corathing.Contracts.Services.INavigationDialogService;
using IThemeService = Corathing.Contracts.Services.IThemeService;
using MessageBox = System.Windows.MessageBox;
using NavigationDialogService = Corathing.Organizer.WPF.Services.NavigationDialogService;
using ThemeService = Corathing.Organizer.WPF.Services.ThemeService;

namespace Corathing.Organizer.WPF;

/// <summary>
/// Interaction logic for App.xaml
/// </summary>
public partial class App : Application
{

    /// <summary>
    /// Gets the current <see cref="App"/>  instance of the application
    /// </summary>
    public new static App Current => (App)Application.Current;

    /// <summary>
    /// Gets the <see cref="IServiceProvider"/> instance of the application
    /// </summary>
    public IServiceProvider? Services { get; private set; }

    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        // appsettings.json, AppData\Current, 위젯 DLL 등 상대경로가 모두 실행 폴더 기준이므로
        // 바로가기/작업 스케줄러 등으로 다른 작업 디렉토리에서 실행돼도 같은 파일을 보도록 고정한다.
        Environment.CurrentDirectory = AppContext.BaseDirectory;

        // AI/스크립트용 레이아웃 명령 (--export-layout 등). 창을 띄우지 않고 실행 후 종료한다.
        var layoutCommand = LayoutCommandLine.Parse(e.Args);

        // 오류 발생 시 처리
        Application.Current.DispatcherUnhandledException += (sender, args) =>
        {
            // 명령줄 모드에서는 메시지 상자를 띄우면 아무도 닫지 못해 프로세스가 끝나지 않는다 (CI, 스크립트).
            if (layoutCommand.IsLayoutCommand)
            {
                args.Handled = true;
                LayoutCommandLine.ReportUnexpected(args.Exception);
                Shutdown(LayoutCommandLine.ExitUnexpected);
                return;
            }
            MessageBox.Show(args.Exception.Message, "Unhandled exception occured");
            // FIXME:
            // Logger 사용
            //Logger.LogError(args.Exception, "Unhandled exception occured");
        };
        if (layoutCommand.IsLayoutCommand)
        {
            ShutdownMode = ShutdownMode.OnExplicitShutdown;
            if (layoutCommand.WritesState && IsAnotherInstanceRunning())
            {
                LayoutCommandLine.ReportAppRunning();
                Shutdown(LayoutCommandLine.ExitAppRunning);
                return;
            }
        }
        // 같은 이름의 다른 프로세스가 실행중인지 확인하고, 실행중이면 종료
        else if (CheckIfProcessExists())
        {
            MessageBox.Show(
                "Another instance of the application is already running.",
                "Error",
                MessageBoxButton.OK,
                MessageBoxImage.Error);

            Shutdown();
            return;
        }

        Services = ConfigureServices(e.Args);

        var appStateService = Services.GetService<IAppStateService>();
        await appStateService.InitializeAsync();

        var appSettings = appStateService.GetAppSettings();
        var appPreferences = appStateService.GetAppPreferenceState();
        var appPackages = appStateService.GetAppPackageState();
        var appDashboards = appStateService.GetAppDashboardState();

        // Set the theme
        var theme = appStateService.GetAppPreferenceState().Theme ?? ApplicationTheme.Neon;
        var themeService = Services.GetService<IThemeService>();
        // 레이아웃 명령은 창이 없으므로 테마(창 배경 효과 포함)를 적용하지 않는다.
        if (themeService != null && !layoutCommand.IsLayoutCommand)
        {
            themeService.Register(
                "MaterialDesignThemes.Wpf",
                "pack://application:,,,/MaterialDesignThemes.Wpf;component/Themes/MaterialDesignTheme.Light.xaml",
                "pack://application:,,,/MaterialDesignThemes.Wpf;component/Themes/MaterialDesignTheme.Dark.xaml"
                );
            themeService.Register(
                "MahApps.Metro",
                "pack://application:,,,/MahApps.Metro;component/Styles/Themes/Light.Blue.xaml",
                "pack://application:,,,/MahApps.Metro;component/Styles/Themes/Dark.Cyan.xaml"
                );
            themeService.Register(
                "Corathing.UI.WPF",
                "pack://application:,,,/Corathing.UI.WPF;component/Themes/Light.xaml",
                "pack://application:,,,/Corathing.UI.WPF;component/Themes/Dark.xaml",
                "pack://application:,,,/Corathing.UI.WPF;component/Themes/Neon.xaml"
                );
            themeService.RegisterOverlay(
                ApplicationTheme.Neon,
                "pack://application:,,,/Corathing.UI.WPF;component/Themes/NeonOverlay.xaml"
                );

            if (appPreferences.UseSystemTheme)
                themeService.ApplySystemTheme();
            else
                themeService.Apply(theme);
        }

        // --------------------------------------------------------------------------
        // Available Widgets
        // --------------------------------------------------------------------------
        IPackageService? packageService = Services.GetService<IPackageService>();
        packageService?.LoadDLL("Corathing.Widgets.Basics.dll");
        //widgetService.RegisterWidgets(new List<WidgetGenerator> { new WidgetGenerator() });

        LocalizationService.Instance.RegisterStringResourceManager(
            "Corathing.Organizer.WPF",
            CorathingOrganizerLocalizationStringResources.ResourceManager);

        if (layoutCommand.IsLayoutCommand)
        {
            Shutdown(await layoutCommand.RunAsync(Services));
            return;
        }

        // 저장된 언어 적용 (이전에는 저장만 되고 시작 시 반영되지 않았음)
        if (appPreferences.Language is ApplicationLanguage language && language != ApplicationLanguage.Unknown)
            LocalizationService.Instance.Apply(language);

        // --------------------------------------------------------------------------
        // Configure authentication
        // --------------------------------------------------------------------------
        IAuthService? authService = App.Current.Services.GetService<IAuthService>();
        if (authService != null && authService.UseAuthService)
        {
            //var loginWindow = new BaseWindow();
            //loginWindow.Content = new LoginView();
            //loginWindow.Owner = Window.GetWindow(this);
            //loginWindow.ShowDialog();
            //if (loginWindow.DialogResult == false)
            //{
            //    // System.Shutdown
            //}
        }

        // Create a new MainWindow and set its DataContext to a new MainWindowViewModel which binds the view to the viewmodel
        var window = Services.GetService<MainWindow>();
        window.Show();
    }

    private static IConfigurationRoot BuildConfiguration(string[] args)
    {
        // Create and build a configuration builder
        var builder = new ConfigurationBuilder()
            .SetBasePath(Directory.GetCurrentDirectory());
            //.AddAppSettingsJsonFileByEnvironmentVariables()
            //.AddEnvironmentVariables()
            //.AddEntityConfiguration()
            //.AddCommandLine(args);

        return builder.Build();
    }

    private static IServiceProvider ConfigureServices(string[] args)
    {
        var serviceCollection = new ServiceCollection();

        // --------------------------------------------------------------------------
        // Build the configuration
        // --------------------------------------------------------------------------
        var configuration = BuildConfiguration(args);
        serviceCollection.AddSingleton<IConfiguration>(configuration);

        // TODO:
        // Currently, use Wpf.Ui service,
        // This should be implmented with IDialogService (Corathing.Contracts.Services)
        // RoadMap 3, Content Presenter (Binding using Context)
        //serviceCollection.AddSingleton<IContentDialogService, ContentDialogService>();

        serviceCollection.AddSingleton<MainWindow>();
        serviceCollection.AddSingleton<MainViewModel>();
        serviceCollection.AddTransient<BaseWindow>();
        serviceCollection.AddTransient<BaseWindowViewModel>();

        // --------------------------------------------------------------------------
        // Register services
        // --------------------------------------------------------------------------
        serviceCollection.AddSingleton<IApplicationService, ApplicationService>();
        serviceCollection.AddSingleton<IAppStateService, AppStateService>();
        serviceCollection.AddSingleton<IAuthService, AuthService>();
        serviceCollection.AddSingleton<IDataSourceService, DataSourceService>();
        serviceCollection.AddSingleton<IDialogService, DialogService>();
        serviceCollection.AddSingleton<ILocalizationService>(LocalizationService.Instance);
        serviceCollection.AddSingleton<INavigationService, NavigationService>();
        serviceCollection.AddSingleton<IContentDialogService, ContentDialogService>();
        serviceCollection.AddSingleton<INavigationDialogService, NavigationDialogService>();
        serviceCollection.AddSingleton<IPackageService, PackageService>();
        serviceCollection.AddSingleton<IResourceDictionaryService, ResourceDictionaryService>();
        serviceCollection.AddSingleton<ISecretService, DpapiSecretService>();
        serviceCollection.AddSingleton<IStorageService, StorageService>();
        serviceCollection.AddSingleton<IThemeService, ThemeService>();
        serviceCollection.AddSingleton<LayoutTemplateService>();

        // --------------------------------------------------------------------------
        // Navigation Service
        // --------------------------------------------------------------------------
        serviceCollection.AddSingleton<NavigationDialogView>();
        serviceCollection.AddSingleton<NavigationDialogViewModel>();
        serviceCollection.AddTransient<MultiLevelNavigationPage>();
        serviceCollection.AddTransient<MultiLevelNavigationViewModel>();

        // --------------------------------------------------------------------------
        // Register views and viewmodels
        // --------------------------------------------------------------------------
        serviceCollection.AddScoped<PackageManagementViewModel>();
        serviceCollection.AddScoped<OrganizerSettingsViewModel>();
        serviceCollection.AddTransient<TemplateGalleryViewModel>();
        serviceCollection.AddScoped<ProjectSettingsViewModel>();
        serviceCollection.AddScoped<WorkflowSettingsViewModel>();
        serviceCollection.AddScoped<WidgetManagementView>();
        serviceCollection.AddTransient<DataSourceSettingsViewModel>();
        serviceCollection.AddTransient<WidgetSettingsViewModel>();
        serviceCollection.AddTransient<ProjectSettingsContext>();
        serviceCollection.AddTransient<ProjectContext>();
        serviceCollection.AddTransient<WorkflowContext>();

        // TODO:
        // Logger 및 Localizer 설정
        //Logger.Configure(configuration);
        //Localizer.Configure(configuration);

        return serviceCollection.BuildServiceProvider();
    }

    /// <summary>
    /// Checks if there is already an instance of Openhardwaremonitor running and brings up its window
    /// in case its minimized or as icon in taskbar
    /// </summary>
    private static bool IsAnotherInstanceRunning()
    {
        Process thisInstance = Process.GetCurrentProcess();
        return Process.GetProcessesByName(thisInstance.ProcessName).Length > 1;
    }

    private static bool CheckIfProcessExists()
    {
        bool processExists = false;
        Process thisInstance = Process.GetCurrentProcess();
        if (Process.GetProcessesByName(thisInstance.ProcessName).Length > 1)
        {
            processExists = true;
            using (var clientPipe = InterprocessCommunicationFactory.GetClientPipe())
            {
                clientPipe.Connect();
                clientPipe.Write(new byte[] { (byte)SecondInstanceService.SecondInstanceRequest.MaximizeWindow }, 0, 1);
                clientPipe.Flush();
            }
        }

        return processExists;
    }
}
