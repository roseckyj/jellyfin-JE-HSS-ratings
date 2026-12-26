using System.Text.Json;
using Jellyfin.Plugin.RecentlyRated.Services;
using Xunit;

namespace Jellyfin.Plugin.RecentlyRated.Tests;

public sealed class ReviewStoreTests
{
    [Fact]
    public void DeserializeReadsRealJellyfinEnhancedShape()
    {
        const string json = """
        {
          "Reviews": {
            "0123456789abcdef0123456789abcdef:movie:603": {
              "UserId": "0123456789abcdef0123456789abcdef",
              "TmdbId": "603",
              "MediaType": "movie",
              "Content": "A <great> & thoughtful review.\nSecond line.",
              "Rating": 4.5,
              "CreatedAt": "2026-12-25T10:00:00.0000000Z",
              "UpdatedAt": "2026-12-26T10:00:00.0000000Z"
            }
          }
        }
        """;

        var store = JellyfinEnhancedReviewStore.Deserialize(json);
        Assert.NotNull(store.Reviews);
        var review = Assert.Single(store.Reviews!).Value;
        Assert.Equal("603", review.TmdbId);
        Assert.Equal(4.5, review.Rating);
        Assert.Equal("A <great> & thoughtful review.\nSecond line.", review.Content);
        Assert.Equal("2026-12-26T10:00:00.0000000Z", review.UpdatedAt);
    }

    [Theory]
    [InlineData("")]
    [InlineData("null")]
    [InlineData("{}")]
    [InlineData("not json")]
    public void DeserializeRejectsMissingOrInvalidStores(string json)
    {
        Assert.ThrowsAny<JsonException>(() => JellyfinEnhancedReviewStore.Deserialize(json));
    }
}
