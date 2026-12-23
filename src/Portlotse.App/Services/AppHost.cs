using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Portlotse.App.ViewModels;
using Portlotse.Core.AutoAttach;
using Portlotse.Core.Demo;
using Portlotse.Core.Devices;
using Portlotse.Core.Logging;
using Portlotse.Core.Platform;
using Portlotse.Core.Prerequisites;
using Portlotse.Core.Processes;
using Portlotse.Core.ServiceControl;
using Portlotse.Core.Settings;
using Portlotse.Core.Startup;
using Portlotse.Core.Updates;
using Portlotse.Core.Usbipd;
using Portlotse.Core.Wsl;
using Portlotse.Windows.Devices;
using Portlotse.Windows.Processes;
using Portlotse.Windows.ServiceControl;
using Portlotse.Windows.Startup;
using Portlotse.Windows.Updates;

namespace Portlotse.App.Services;

/// <summary>Builds the DI container and logging.</summary>
public static class AppHost
{
    public static IHost Build(CommandLineOptions options, IAppLifetime lifetime)
    {
        ArgumentNullException.ThrowIfNull(options);

        var builder = Host.CreateApplicationBuilder(new HostApplicationBuilderSettings
        {
            DisableDefaults = true,
            ApplicationName = "Portlotse",
            ContentRootPath = AppContext.BaseDirectory,
        });

        var level = options.Verbose ? LogLevel.Debug : LogLevel.Information;
        builder.Logging.ClearProviders();
        builder.Logging.SetMinimumLevel(level);
        builder.Logging.AddProvider(new FileLoggerProvider(new FileLoggerOptions
        {
            Directory = AppPaths.LogDirectory,
            MinimumLevel = level,
        }));

        var services = builder.Services;
        services.AddSingleton(options);
        services.AddSingleton(lifetime);
        services.AddSingleton(sp => options.CaptureFolder is not null
            ? new SettingsService(CaptureSettings.Create(options.CaptureLanguage ?? AppLanguage.English))
            : new SettingsService(
                options.Demo ? AppPaths.DemoSettingsFile : AppPaths.SettingsFile, sp.GetRequiredService<ILogger<SettingsService>>()));
        services.AddSingleton<AppInfo>();
        services.AddSingleton(TimeProvider.System);
        services.AddSingleton<ISystemEnvironment, SystemEnvironment>();
        services.AddSingleton<IProcessRunner, ProcessRunner>();
        services.AddSingleton<IElevatedRunner, ElevatedRunner>();
        services.AddSingleton<IVisibleProcessRunner, VisibleProcessRunner>();
        services.AddSingleton<UsbipdClientOptions>();

        if (options.Demo)
        {
            services.AddSingleton(new DemoPrerequisiteState(options.DemoStatus));
            // Factory: DI would otherwise inject an empty IEnumerable<UsbDevice> instead of the sample devices.
            services.AddSingleton<IUsbipdClient>(sp => new FakeUsbipdClient(sp.GetRequiredService<TimeProvider>()));
            services.AddSingleton<IPrerequisiteChecker, DemoPrerequisiteChecker>();
            services.AddSingleton<IServiceController, DemoServiceController>();
            services.AddSingleton<IWingetInstaller, DemoWingetInstaller>();
            services.AddSingleton(new DemoWsl(options.DemoWslStopped));
            services.AddSingleton<IWslStatusService>(sp => sp.GetRequiredService<DemoWsl>());
            services.AddSingleton<IWslStarter>(sp => sp.GetRequiredService<DemoWsl>());
            services.AddSingleton<IDeviceChangeSource, NullDeviceChangeSource>();
            services.AddSingleton<IDeviceClassProvider, NullDeviceClassProvider>();
            services.AddSingleton<IReportedNameProvider, DemoReportedNameProvider>();
            services.AddSingleton<IAutostartService, DemoAutostartService>();
            services.AddSingleton<IReleaseSource>(new DemoReleaseSource(options.DemoUpdate));
            services.AddSingleton<IInstallationSource, DemoInstallationSource>();
            services.AddSingleton(sp => FakeUsbipdClient.SampleLastSeen(sp.GetRequiredService<TimeProvider>()));
        }
        else
        {
            services.AddSingleton<IUsbipdClient, UsbipdClient>();
            services.AddSingleton<UsbipdLocator>();
            services.AddSingleton<IServiceStatusSource, WindowsServiceStatusSource>();
            services.AddSingleton<IServiceController, ScServiceController>();
            services.AddSingleton<IWslStatusService, WslStatusService>();
            services.AddSingleton<IWingetInstaller, WingetInstaller>();
            services.AddSingleton<IPrerequisiteChecker, PrerequisiteChecker>();
            services.AddSingleton<IDeviceChangeSource, DeviceChangeWatcher>();
            services.AddSingleton<IDeviceClassProvider, DeviceClassProvider>();
            services.AddSingleton<IReportedNameProvider, ReportedNameProvider>();
            services.AddSingleton<IAutostartService>(_ => new RegistryAutostartService());
            services.AddSingleton<IHeldProcessStarter, HeldProcessStarter>();
            services.AddSingleton<IWslStarter, WslStarter>();
            services.AddSingleton<IReleaseSource, GitHubReleaseSource>();
            services.AddSingleton<IInstallationSource>(_ => new RegistryInstallationSource());
            services.AddSingleton(sp => new LastSeenStore(
                AppPaths.LastSeenFile, sp.GetRequiredService<TimeProvider>(), sp.GetRequiredService<ILogger<LastSeenStore>>()));
        }

        services.AddSingleton(sp => new UsbVendors(() => File.OpenText(AppPaths.UsbIdsFile), sp.GetRequiredService<ILogger<UsbVendors>>()));
        services.AddSingleton<DeviceDetailsResolver>();
        services.AddSingleton<DeviceStateService>();
        services.AddSingleton<RecentDevices>();
        services.AddSingleton<DeviceActionService>();
        services.AddSingleton<DeviceMonitor>();
        services.AddSingleton<InputDeviceDetector>();
        services.AddSingleton<WslStatusMonitor>();
        services.AddSingleton<DeviceAliases>();
        services.AddSingleton<AutoAttachService>();
        services.AddSingleton<ServiceMonitor>();
        services.AddSingleton(sp => new AutostartManager(
            sp.GetRequiredService<IAutostartService>(),
            sp.GetRequiredService<SettingsService>(),
            Environment.ProcessPath ?? Path.Combine(AppContext.BaseDirectory, "Portlotse.exe"),
            sp.GetRequiredService<ILogger<AutostartManager>>()));

        services.AddSingleton(_ => GitHubReleaseSource.CreateClient());
        services.AddSingleton(new UpdatePaths(AppContext.BaseDirectory, AppPaths.UpdateDirectory, AppPaths.SetupLogFile));
        services.AddSingleton<UpdateInstaller>();
        services.AddSingleton(sp => new UpdateChecker(
            sp.GetRequiredService<IReleaseSource>(),
            sp.GetRequiredService<SettingsService>(),
            sp.GetRequiredService<TimeProvider>(),
            sp.GetRequiredService<AppInfo>().Version,
            sp.GetRequiredService<ILogger<UpdateChecker>>()));

        services.AddSingleton<ILocalizer, ResourceLocalizer>();
        services.AddSingleton<AppLanguageService>();
        services.AddSingleton<ThemeService>();
        services.AddSingleton<PrerequisiteMonitor>();
        services.AddSingleton<UsbipdServiceStarter>();

        services.AddSingleton<BackgroundMonitors>();
        services.AddSingleton<TrayService>();
        services.AddSingleton<NotificationService>();
        services.AddSingleton<DialogService>();
        services.AddSingleton<RuleEditor>();
        services.AddSingleton<ScreenshotService>();

        services.AddSingleton<SetupViewModel>();
        services.AddSingleton<DevicesViewModel>();
        services.AddSingleton<AutoAttachViewModel>();
        services.AddSingleton<SettingsViewModel>();
        services.AddSingleton<AboutViewModel>();
        services.AddSingleton<UpdateViewModel>();
        services.AddSingleton<MainWindow>();

        // Fail at startup (not on first use) if a registration is missing.
        builder.ConfigureContainer(new DefaultServiceProviderFactory(new ServiceProviderOptions
        {
            ValidateOnBuild = true,
            ValidateScopes = true,
        }));

        return builder.Build();
    }
}
