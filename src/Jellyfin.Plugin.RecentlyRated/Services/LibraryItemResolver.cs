using Jellyfin.Data.Enums;
using Jellyfin.Database.Implementations.Entities;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Library;

namespace Jellyfin.Plugin.RecentlyRated.Services;

public sealed class LibraryItemResolver
{
    private readonly ILibraryManager _libraryManager;

    public LibraryItemResolver(ILibraryManager libraryManager)
    {
        _libraryManager = libraryManager;
    }

    public BaseItem? Resolve(User user, string mediaType, string tmdbKey)
    {
        if (!TmdbKey.TryParse(mediaType, tmdbKey, out var parsed))
        {
            return null;
        }

        var root = _libraryManager.GetItemList(new InternalItemsQuery(user)
        {
            IncludeItemTypes = new[] { parsed.IsMovie ? BaseItemKind.Movie : BaseItemKind.Series },
            HasAnyProviderId = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                ["Tmdb"] = parsed.TmdbId
            },
            Recursive = true,
            IsVirtualItem = false,
            Limit = 1
        }).FirstOrDefault();

        if (root is null || parsed.IsMovie || parsed.SeasonNumber is null)
        {
            return root;
        }

        if (parsed.EpisodeNumber is null)
        {
            return _libraryManager.GetItemList(new InternalItemsQuery(user)
            {
                IncludeItemTypes = new[] { BaseItemKind.Season },
                AncestorIds = new[] { root.Id },
                IndexNumber = parsed.SeasonNumber,
                Recursive = true,
                IsVirtualItem = false,
                Limit = 1
            }).FirstOrDefault();
        }

        return _libraryManager.GetItemList(new InternalItemsQuery(user)
        {
            IncludeItemTypes = new[] { BaseItemKind.Episode },
            AncestorIds = new[] { root.Id },
            ParentIndexNumber = parsed.SeasonNumber,
            IndexNumber = parsed.EpisodeNumber,
            Recursive = true,
            IsVirtualItem = false,
            Limit = 1
        }).FirstOrDefault();
    }

    internal readonly record struct ParsedTmdbKey(
        string TmdbId,
        bool IsMovie,
        int? SeasonNumber,
        int? EpisodeNumber);

    internal static class TmdbKey
    {
        public static bool TryParse(string mediaType, string key, out ParsedTmdbKey parsed)
        {
            parsed = default;
            if (mediaType is not ("movie" or "tv") || string.IsNullOrWhiteSpace(key))
            {
                return false;
            }

            var parts = key.Split(':');
            if (parts.Length > 3 || parts[0].Length == 0 || !parts[0].All(char.IsAsciiDigit))
            {
                return false;
            }

            int? season = null;
            int? episode = null;
            if (parts.Length >= 2)
            {
                if (!TryNumber(parts[1], "s", out var seasonNumber))
                {
                    return false;
                }

                season = seasonNumber;
                if (parts.Length == 3)
                {
                    if (!TryNumber(parts[2], "e", out var episodeNumber))
                    {
                        return false;
                    }

                    episode = episodeNumber;
                }
            }

            if (mediaType == "movie" && season is not null)
            {
                return false;
            }

            parsed = new ParsedTmdbKey(parts[0], mediaType == "movie", season, episode);
            return true;
        }

        private static bool TryNumber(string value, string prefix, out int number)
        {
            number = 0;
            return value.StartsWith(prefix, StringComparison.Ordinal)
                && value.Length > prefix.Length
                && value[prefix.Length..].All(char.IsAsciiDigit)
                && int.TryParse(value[prefix.Length..], out number)
                && number >= 0;
        }
    }
}
