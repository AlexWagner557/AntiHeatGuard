using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Dispatching;
using SysTempControl;

namespace AntiHeatGuard.WinUI;

/// <summary>Единственная точка составления зависимостей приложения и фонового обнаружения оборудования.</summary>
internal static class AppComposition
{
    internal static async Task<ServiceProvider> CreateAsync(DispatcherQueue dispatcher)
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

        var sensors = await SensorService.CreateAsync(Log);
        var fans = await FanService.CreateAsync(Log, strings.T("fan.name"));
        settings.ApplyTo(sensors.Readings);
        settings.ApplyToFans(fans.Readings);

        var services = new ServiceCollection();
        services.AddSingleton(settings);
        services.AddSingleton<ISettingsStore>(store);
        services.AddSingleton<IDiagnosticLog>(log);
        services.AddSingleton(strings);
        services.AddSingleton<ISensorService>(sensors);
        services.AddSingleton<IFanService>(fans);
        services.AddSingleton<IFanControlService>(fans);
        services.AddSingleton(sensors.Readings);
        services.AddSingleton(fans.Readings);

        services.AddSingleton<ICoolingModeCoordinator, CoolingModeCoordinator>();
        services.AddSingleton<IGroupProfileMonitor, GroupProfileMonitor>();
        services.AddSingleton<IPowerService, PowerService>();
        services.AddSingleton<WidgetLifecycleController>();
        services.AddSingleton(new ReadingUpdateCoordinator(sensors, fans,
            action => dispatcher.TryEnqueue(() => action())));

        return services.BuildServiceProvider(new ServiceProviderOptions { ValidateOnBuild = true });
    }
}
