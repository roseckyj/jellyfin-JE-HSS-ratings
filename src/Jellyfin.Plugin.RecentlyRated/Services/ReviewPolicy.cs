using System.Globalization;
using Jellyfin.Data;
using Jellyfin.Database.Implementations.Entities;
using Jellyfin.Database.Implementations.Enums;
using Jellyfin.Plugin.RecentlyRated.Models;

namespace Jellyfin.Plugin.RecentlyRated.Services;

internal static class ReviewPolicy
{
    public static bool HasRating(UserReview review)
        => review.Rating is >= 0.5 and <= 5 && double.IsFinite(review.Rating.Value);

    public static bool IsVisible(
        UserReview review,
        User viewer,
        User? author,
        EnhancedReviewSettings settings)
    {
        if (viewer.HasPermission(PermissionKind.IsAdministrator))
        {
            return true;
        }

        var isOwnReview = author is not null
            && Guid.TryParseExact(review.UserId, "N", out var authorId)
            && authorId == viewer.Id;
        if (isOwnReview)
        {
            return true;
        }

        // Match Jellyfin Enhanced: unknown authors fail closed when either
        // moderation filter is enabled.
        if (author is null)
        {
            return !settings.HideHiddenAuthors && !settings.HideDisabledAuthors;
        }

        if (settings.HideHiddenAuthors && author.HasPermission(PermissionKind.IsHidden))
        {
            return false;
        }

        if (settings.HideDisabledAuthors && author.HasPermission(PermissionKind.IsDisabled))
        {
            return false;
        }

        return true;
    }

    public static DateTimeOffset? ParseTimestamp(string value)
        => DateTimeOffset.TryParse(
            value,
            CultureInfo.InvariantCulture,
            DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal,
            out var timestamp)
            ? timestamp
            : null;
}
