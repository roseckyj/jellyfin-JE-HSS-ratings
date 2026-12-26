using Jellyfin.Data;
using Jellyfin.Database.Implementations.Entities;
using Jellyfin.Database.Implementations.Enums;
using Jellyfin.Plugin.RecentlyRated.Models;
using Jellyfin.Plugin.RecentlyRated.Services;
using Xunit;

namespace Jellyfin.Plugin.RecentlyRated.Tests;

public sealed class ReviewPolicyTests
{
    private static readonly EnhancedReviewSettings DefaultSettings = new(true, true, true);

    [Theory]
    [InlineData(null, false)]
    [InlineData(0.0, false)]
    [InlineData(0.5, true)]
    [InlineData(4.5, true)]
    [InlineData(5.0, true)]
    [InlineData(5.5, false)]
    [InlineData(double.NaN, false)]
    [InlineData(double.PositiveInfinity, false)]
    public void HasRatingRequiresARealRating(double? rating, bool expected)
    {
        Assert.Equal(expected, ReviewPolicy.HasRating(new UserReview { Rating = rating }));
    }

    [Fact]
    public void AdministratorsCanSeeOrphanedReviews()
    {
        var admin = User("admin");
        admin.SetPermission(PermissionKind.IsAdministrator, true);
        Assert.True(ReviewPolicy.IsVisible(Review(Guid.NewGuid()), admin, null, DefaultSettings));
    }

    [Fact]
    public void UsersCanAlwaysSeeTheirOwnExistingReview()
    {
        var viewer = User("viewer");
        viewer.SetPermission(PermissionKind.IsHidden, true);
        viewer.SetPermission(PermissionKind.IsDisabled, true);
        Assert.True(ReviewPolicy.IsVisible(Review(viewer.Id), viewer, viewer, DefaultSettings));
    }

    [Fact]
    public void HiddenAuthorsHonorTheEnhancedSetting()
    {
        var viewer = User("viewer");
        var author = User("author");
        var review = Review(author.Id);
        author.SetPermission(PermissionKind.IsHidden, true);

        Assert.False(ReviewPolicy.IsVisible(review, viewer, author, DefaultSettings));
        Assert.True(ReviewPolicy.IsVisible(review, viewer, author, new EnhancedReviewSettings(true, false, true)));
    }

    [Fact]
    public void DisabledAuthorsHonorTheEnhancedSetting()
    {
        var viewer = User("viewer");
        var author = User("author");
        var review = Review(author.Id);
        author.SetPermission(PermissionKind.IsDisabled, true);

        Assert.False(ReviewPolicy.IsVisible(review, viewer, author, DefaultSettings));
        Assert.True(ReviewPolicy.IsVisible(review, viewer, author, new EnhancedReviewSettings(true, true, false)));
    }

    [Fact]
    public void OrphansFailClosedWhenEitherModerationFilterIsEnabled()
    {
        var viewer = User("viewer");
        var review = Review(Guid.NewGuid());
        Assert.False(ReviewPolicy.IsVisible(review, viewer, null, DefaultSettings));
        Assert.False(ReviewPolicy.IsVisible(review, viewer, null, new EnhancedReviewSettings(true, false, true)));
        Assert.False(ReviewPolicy.IsVisible(review, viewer, null, new EnhancedReviewSettings(true, true, false)));
        Assert.True(ReviewPolicy.IsVisible(review, viewer, null, new EnhancedReviewSettings(true, false, false)));
    }

    [Fact]
    public void InvalidTimestampsSortLast()
    {
        var reviews = new[]
        {
            Pair("b", "invalid"),
            Pair("c", "2026-12-25T00:00:00Z"),
            Pair("a", "2026-12-26T00:00:00Z")
        };

        var ordered = RecentlyRatedSectionResults.OrderRecentFirst(reviews);
        Assert.Equal(new[] { "a", "c", "b" }, ordered.Select(pair => pair.Key));
    }

    private static User User(string username) => new(username, "test", "test") { Id = Guid.NewGuid() };

    private static UserReview Review(Guid authorId) => new()
    {
        UserId = authorId.ToString("N"),
        Rating = 4,
        MediaType = "movie",
        TmdbId = "603"
    };

    private static KeyValuePair<string, UserReview> Pair(string key, string timestamp)
        => new(key, new UserReview { UpdatedAt = timestamp });
}
