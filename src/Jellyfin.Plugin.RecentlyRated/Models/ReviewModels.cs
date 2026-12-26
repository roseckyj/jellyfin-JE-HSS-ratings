namespace Jellyfin.Plugin.RecentlyRated.Models;

public sealed class AllReviewsStore
{
    public Dictionary<string, UserReview>? Reviews { get; set; }
}

public sealed class UserReview
{
    public string UserId { get; set; } = string.Empty;

    public string TmdbId { get; set; } = string.Empty;

    public string MediaType { get; set; } = string.Empty;

    public string Content { get; set; } = string.Empty;

    public double? Rating { get; set; }

    public string CreatedAt { get; set; } = string.Empty;

    public string UpdatedAt { get; set; } = string.Empty;
}

public sealed record EnhancedReviewSettings(
    bool Enabled,
    bool HideHiddenAuthors,
    bool HideDisabledAuthors);

public sealed record SectionRequest
{
    public Guid UserId { get; init; }

    public string? AdditionalData { get; init; }
}

public sealed class PatchRequestPayload
{
    public string? Contents { get; set; }
}
