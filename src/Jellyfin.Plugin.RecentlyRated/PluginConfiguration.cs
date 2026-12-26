using MediaBrowser.Model.Plugins;

namespace Jellyfin.Plugin.RecentlyRated;

public sealed class PluginConfiguration : BasePluginConfiguration
{
    public int MaximumItems { get; set; } = 20;
}
