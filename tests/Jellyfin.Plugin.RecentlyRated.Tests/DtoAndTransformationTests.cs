using Jellyfin.Database.Implementations.Entities;
using Jellyfin.Plugin.RecentlyRated.Models;
using Jellyfin.Plugin.RecentlyRated.Services;
using MediaBrowser.Model.Dto;
using Xunit;

namespace Jellyfin.Plugin.RecentlyRated.Tests;

public sealed class DtoAndTransformationTests
{
    [Fact]
    public void AnnotateAddsReviewWithoutChangingTheLibraryItem()
    {
        var author = new User("alice", "test", "test") { Id = Guid.NewGuid() };
        var review = new UserReview
        {
            UserId = author.Id.ToString("N"),
            MediaType = "movie",
            TmdbId = "603",
            Content = "<script>alert('not html')</script>",
            Rating = 4.5,
            UpdatedAt = "2026-12-26T00:00:00Z"
        };
        var dto = new BaseItemDto();

        RecentlyRatedSectionResults.Annotate(dto, review, author);

        Assert.Equal(review.Content, dto.Overview);
        Assert.Equal(review.Content, dto.ProviderIds["RecentlyRatedReview"]);
        Assert.Equal("alice", dto.ProviderIds["RecentlyRatedAuthor"]);
        Assert.Equal("4.5", dto.ProviderIds["RecentlyRatedRating"]);
        Assert.Equal(review.UpdatedAt, dto.ProviderIds["RecentlyRatedUpdatedAt"]);
        Assert.Equal("movie:603", dto.ProviderIds["RecentlyRatedItemKey"]);
    }

    [Fact]
    public void TransformationInjectsAssetsExactlyOnce()
    {
        var input = new PatchRequestPayload { Contents = "<html><head></head><body><main></main></body></html>" };
        var transformed = WebTransformation.IndexHtml(input);
        var transformedAgain = WebTransformation.IndexHtml(new PatchRequestPayload { Contents = transformed });

        Assert.Equal(transformed, transformedAgain);
        Assert.Contains("/RecentlyRated/recently-rated.css", transformed);
        Assert.Contains("/RecentlyRated/recently-rated.js", transformed);
        Assert.EndsWith("</body></html>", transformed);
    }
}
