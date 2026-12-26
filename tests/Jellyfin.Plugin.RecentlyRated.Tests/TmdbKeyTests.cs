using Jellyfin.Plugin.RecentlyRated.Services;
using Xunit;

namespace Jellyfin.Plugin.RecentlyRated.Tests;

public sealed class TmdbKeyTests
{
    [Theory]
    [InlineData("movie", "603", true, "603", null, null)]
    [InlineData("tv", "1399", false, "1399", null, null)]
    [InlineData("tv", "1399:s0", false, "1399", 0, null)]
    [InlineData("tv", "1399:s2:e10", false, "1399", 2, 10)]
    public void TryParseAcceptsJellyfinEnhancedKeys(
        string mediaType,
        string key,
        bool isMovie,
        string id,
        int? season,
        int? episode)
    {
        Assert.True(LibraryItemResolver.TmdbKey.TryParse(mediaType, key, out var parsed));
        Assert.Equal(isMovie, parsed.IsMovie);
        Assert.Equal(id, parsed.TmdbId);
        Assert.Equal(season, parsed.SeasonNumber);
        Assert.Equal(episode, parsed.EpisodeNumber);
    }

    [Theory]
    [InlineData("movie", "603:s1")]
    [InlineData("tv", "abc")]
    [InlineData("tv", "1399:e1")]
    [InlineData("tv", "1399:s-1")]
    [InlineData("tv", "1399:s1:e-2")]
    [InlineData("tv", "1399:s1:e2:x")]
    [InlineData("book", "1399")]
    [InlineData("tv", "")]
    [InlineData("tv", ":s1")]
    public void TryParseRejectsMalformedKeys(string mediaType, string key)
    {
        Assert.False(LibraryItemResolver.TmdbKey.TryParse(mediaType, key, out _));
    }
}
