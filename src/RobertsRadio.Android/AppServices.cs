using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using RobertsRadio.Core.Discovery;
using RobertsRadio.Core.Services;
using RobertsRadio.Core.ViewModels;

namespace RobertsRadio.Android;

public static class AppServices
{
  static IServiceProvider? provider;

    public static IServiceProvider Provider => provider ??= build();

    public static T Get<T>() where T : notnull => Provider.GetRequiredService<T>();

    static IServiceProvider build()
    {
        var services = new ServiceCollection();

        services.AddLogging(builder =>
        {
            builder.AddDebug();
            builder.SetMinimumLevel(LogLevel.Debug);
        });

        // One HttpClient for the app lifetime. FsApiClient instances hold only per-session
        // state (pin/sid) and never dispose this shared client.
        services.AddSingleton(_ => new HttpClient { Timeout = TimeSpan.FromSeconds(8) });
        services.AddSingleton<IRadioDeviceStore>(_ =>
        {
            var dir = global::Android.App.Application.Context.FilesDir?.AbsolutePath
                      ?? Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            return new JsonRadioDeviceStore(Path.Combine(dir, "radios.json"));
        });
        services.AddSingleton<IFmPresetNameStore>(_ =>
        {
            var dir = global::Android.App.Application.Context.FilesDir?.AbsolutePath
                      ?? Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            return new JsonFmPresetNameStore(Path.Combine(dir, "fm-presets.json"));
        });
        services.AddSingleton<IRadioConnectionService>(sp => new RadioConnectionService(
            sp.GetRequiredService<ILogger<RadioConnectionService>>(),
            httpClient: sp.GetRequiredService<HttpClient>()));
        services.AddSingleton<IRadioService, RadioService>();
        services.AddSingleton<IBrowseService, BrowseService>();
        services.AddSingleton<IDeviceDiscovery, SsdpRadioDiscovery>();

        services.AddSingleton<ConnectionViewModel>();
        services.AddSingleton<NowPlayingViewModel>();
        services.AddSingleton<BrowseViewModel>();

        return services.BuildServiceProvider();
    }
}
