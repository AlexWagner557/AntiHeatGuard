using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Dispatching;
using SysTempControl;

namespace AntiHeatGuard.WinUI;

internal sealed record AppBootstrap(AppSettings Settings, ISettingsStore Store,
    IDiagnosticLog Log, Strings Strings);

/// <summary>Отдельно загружает лёгкую оболочку и в фоне обнаруживает оборудование.</summary>
internal static class AppComposition
{
    internal static async Task<AppBootstrap> LoadAsync()
    {
        var store = SettingsStore.Default;
        var log = new DiagnosticLog(Path.Combine(AppContext.BaseDirectory, "AntiHeatGuard.log"));
        void Log(string message)
        {
            System.Diagnostics.Debug.WriteLine(message);
            log.Write(message);
        }

        var settings = await store.LoadAsync();
        SettingsNormalization.Apply(settings);
        log.SetEnabled(settings.LoggingEnabled);
        var strings = Strings.Load(settings.Language, Log);
        Strings.EnsureDefaultFiles(Log);
        return new AppBootstrap(settings, store, log, strings);
    }

    internal static async Task<ServiceProvider> CreateAsync(
        AppBootstrap bootstrap, DispatcherQueue dispatcher, UiStallMonitor uiDiagnostics)
    {
        var settings = bootstrap.Settings;
        var strings = bootstrap.Strings;
        void Log(string message)
        {
            System.Diagnostics.Debug.WriteLine(message);
            bootstrap.Log.Write(message);
        }

        var sensors = await SensorService.CreateAsync(Log);
        var fans = await FanService.CreateAsync(sensors.Emergency, Log, strings.T("fan.name"));
        settings.ApplyTo(sensors.Readings);
        settings.ApplyToFans(fans.Readings);

        var services = new ServiceCollection();
        services.AddSingleton(settings);
        services.AddSingleton(bootstrap.Store);
        services.AddSingleton(bootstrap.Log);
        services.AddSingleton(strings);
        services.AddSingleton<ISensorService>(sensors);
        services.AddSingleton<IFanService>(fans);
        services.AddSingleton<IFanControlService>(fans);
        services.AddSingleton(sensors.Readings);
        services.AddSingleton(fans.Readings);

        services.AddSingleton(uiDiagnostics);
        services.AddSingleton<ICoolingModeCoordinator, CoolingModeCoordinator>();
        services.AddSingleton<IGroupProfileMonitor, GroupProfileMonitor>();
        services.AddSingleton<IPowerService, PowerService>();
        services.AddSingleton(new ReadingUpdateCoordinator(sensors, fans,
            action => dispatcher.TryEnqueue(() => action()), uiDiagnostics));

        return services.BuildServiceProvider(new ServiceProviderOptions { ValidateOnBuild = true });
    }
}
