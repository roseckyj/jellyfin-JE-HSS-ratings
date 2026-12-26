using System.Globalization;
using Jellyfin.Database.Implementations.Entities;
using Jellyfin.Plugin.RecentlyRated.Models;
using MediaBrowser.Controller.Dto;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Library;
using MediaBrowser.Model.Dto;
using MediaBrowser.Model.Entities;
using MediaBrowser.Model.Querying;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.RecentlyRated.Services;

public sealed class RecentlyRatedSectionResults
{
    public const string SectionId = "JellyfinEnhancedRecentlyRated";
    public const string AdditionalData = "recently-rated";
    public const int DefaultMaximumItems = 20;

    private readonly JellyfinEnhancedReviewStore _reviewStore;
    private readonly LibraryItemResolver _itemResolver;
    private readonly IUserManager _userManager;
    private readonly IDtoService _dtoService;
    private readonly ILogger<RecentlyRatedSectionResults> _logger;

    public RecentlyRatedSectionResults(
        JellyfinEnhancedReviewStore reviewStore,
        LibraryItemResolver itemResolver,
        IUserManager userManager,
        IDtoService dtoService,
        ILogger<RecentlyRatedSectionResults> logger)
    {
        _reviewStore = reviewStore;
        _itemResolver = itemResolver;
        _userManager = userManager;
        _dtoService = dtoService;
        _logger = logger;
    }

    public QueryResult<BaseItemDto> GetResults(SectionRequest request)
    {
        var user = request.UserId == Guid.Empty ? null : _userManager.GetUserById(request.UserId);
        if (user is null)
        {
            return Empty();
        }

        var (settings, reviews) = _reviewStore.Read();
        if (!settings.Enabled || reviews.Count == 0)
        {
            return Empty();
        }

        var maximumItems = Math.Clamp(
            Plugin.Instance?.Configuration.MaximumItems ?? DefaultMaximumItems,
            1,
            50);
        var authors = new Dictionary<Guid, User?>();
        var seenItems = new HashSet<Guid>();
        var selected = new List<(BaseItem Item, UserReview Review, User? Author)>();

        foreach (var pair in OrderRecentFirst(reviews))
        {
            var review = pair.Value;
            if (!ReviewPolicy.HasRating(review))
            {
                continue;
            }

            try
            {
                var author = ResolveAuthor(review.UserId, authors);
                if (!ReviewPolicy.IsVisible(review, user, author, settings))
                {
                    continue;
                }

                var item = _itemResolver.Resolve(user, review.MediaType, review.TmdbId);
                if (item is null || !seenItems.Add(item.Id))
                {
                    continue;
                }

                selected.Add((item, review, author));
                if (selected.Count >= maximumItems)
                {
                    break;
                }
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                _logger.LogWarning(ex, "Skipping Jellyfin Enhanced review {ReviewKey}", pair.Key);
            }
        }

        var options = new DtoOptions
        {
            Fields = new List<ItemFields> { ItemFields.PrimaryImageAspectRatio },
            ImageTypeLimit = 1,
            ImageTypes = new List<ImageType>
            {
                ImageType.Thumb,
                ImageType.Backdrop,
                ImageType.Primary
            }
        };
        var dtos = _dtoService.GetBaseItemDtos(selected.Select(entry => entry.Item).ToArray(), options, user);
        for (var index = 0; index < dtos.Count; index++)
        {
            Annotate(dtos[index], selected[index].Review, selected[index].Author);
        }

        return new QueryResult<BaseItemDto>(dtos);
    }

    internal static IReadOnlyList<KeyValuePair<string, UserReview>> OrderRecentFirst(
        IEnumerable<KeyValuePair<string, UserReview>> reviews)
        => reviews
            .OrderByDescending(pair => ReviewPolicy.ParseTimestamp(pair.Value.UpdatedAt) ?? DateTimeOffset.MinValue)
            .ThenBy(pair => pair.Key, StringComparer.Ordinal)
            .ToArray();

    internal static void Annotate(BaseItemDto dto, UserReview review, User? author)
    {
        dto.ProviderIds ??= new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        dto.ProviderIds["RecentlyRatedReview"] = review.Content ?? string.Empty;
        dto.ProviderIds["RecentlyRatedAuthor"] = author?.Username ?? review.UserId;
        dto.ProviderIds["RecentlyRatedRating"] = review.Rating!.Value.ToString("0.0", CultureInfo.InvariantCulture);
        dto.ProviderIds["RecentlyRatedUpdatedAt"] = review.UpdatedAt ?? string.Empty;
        dto.ProviderIds["RecentlyRatedItemKey"] = $"{review.MediaType}:{review.TmdbId}";

        // Keep the review in a standard DTO field as well. The web enhancement
        // reads the namespaced ProviderIds values; no library metadata is changed.
        dto.Overview = review.Content ?? string.Empty;
    }

    private User? ResolveAuthor(string value, IDictionary<Guid, User?> cache)
    {
        if (!Guid.TryParseExact(value, "N", out var id))
        {
            return null;
        }

        if (!cache.TryGetValue(id, out var author))
        {
            author = _userManager.GetUserById(id);
            cache[id] = author;
        }

        return author;
    }

    private static QueryResult<BaseItemDto> Empty()
        => new(Array.Empty<BaseItemDto>());
}
