using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Ttu.FiberImgApp.Core.Abstractions;
using Ttu.FiberImgApp.Core.Configuration;
using Ttu.FiberImgApp.Infrastructure.Cameras;

namespace Ttu.FiberImgApp.Integrations.Zen;

public static class ZenServiceCollectionExtensions
{
    public static IServiceCollection AddZenIntegration(this IServiceCollection services)
    {
        services.AddSingleton<PlaceholderCameraService>();
        services.AddSingleton<ZenApiCameraService>();
        services.AddSingleton(sp => new SwitchableCameraService(
            () => sp.GetRequiredService<PlaceholderCameraService>(),
            () => sp.GetRequiredService<ZenApiCameraService>(),
            sp.GetRequiredService<IOptions<ZenOptions>>()));
        services.AddSingleton<ICameraService>(sp => sp.GetRequiredService<SwitchableCameraService>());
        services.AddSingleton<IZenClient>(sp => sp.GetRequiredService<SwitchableCameraService>());
        services.AddSingleton<ILiveReconfigurable>(sp => sp.GetRequiredService<SwitchableCameraService>());
        return services;
    }
}