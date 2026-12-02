using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Ttu.FiberImgApp.Core.Abstractions;
using Ttu.FiberImgApp.Core.Configuration;

namespace Ttu.FiberImgApp.Integrations.Thorlabs;

public static class ThorlabsServiceCollectionExtensions
{
    public static IServiceCollection AddThorlabsIntegration(this IServiceCollection services)
    {
        services.AddSingleton<SimulatedThorlabsClient>();
        services.AddSingleton<XaThorlabsClient>();
        services.AddSingleton(sp => new SwitchableThorlabsClient(
            () => sp.GetRequiredService<SimulatedThorlabsClient>(),
            () => sp.GetRequiredService<XaThorlabsClient>(),
            sp.GetRequiredService<IOptions<ThorlabsOptions>>()));
        services.AddSingleton<IThorlabsClient>(sp => sp.GetRequiredService<SwitchableThorlabsClient>());
        services.AddSingleton<ILiveReconfigurable>(sp => sp.GetRequiredService<SwitchableThorlabsClient>());
        return services;
    }
}
