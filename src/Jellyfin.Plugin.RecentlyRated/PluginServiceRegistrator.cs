using Jellyfin.Plugin.RecentlyRated.Services;
using MediaBrowser.Controller;
using MediaBrowser.Controller.Plugins;
using Microsoft.Extensions.DependencyInjection;

namespace Jellyfin.Plugin.RecentlyRated;

public sealed class PluginServiceRegistrator : IPluginServiceRegistrator
{
    public void RegisterServices(IServiceCollection serviceCollection, IServerApplicationHost applicationHost)
    {
        serviceCollection.AddSingleton<JellyfinEnhancedReviewStore>();
        serviceCollection.AddSingleton<LibraryItemResolver>();
        serviceCollection.AddSingleton<RecentlyRatedSectionResults>();
        serviceCollection.AddSingleton<HomeSectionRegistration>();
        serviceCollection.AddHostedService(provider => provider.GetRequiredService<HomeSectionRegistration>());
    }
}
