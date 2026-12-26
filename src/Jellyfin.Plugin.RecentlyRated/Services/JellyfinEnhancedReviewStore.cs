using System.Reflection;
using System.Runtime.Loader;
using System.Text.Json;
using Jellyfin.Plugin.RecentlyRated.Models;
using MediaBrowser.Common.Configuration;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.RecentlyRated.Services;

public sealed class JellyfinEnhancedReviewStore
{
    private static readonly JsonSerializerOptions SerializerOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true
    };

    private readonly string _reviewsPath;
    private readonly ILogger<JellyfinEnhancedReviewStore> _logger;

    public JellyfinEnhancedReviewStore(
        IApplicationPaths applicationPaths,
        ILogger<JellyfinEnhancedReviewStore> logger)
    {
        _reviewsPath = Path.Combine(
            applicationPaths.PluginConfigurationsPath,
            "Jellyfin.Plugin.JellyfinEnhanced",
            "reviews.json");
        _logger = logger;
    }

    public (EnhancedReviewSettings Settings, IReadOnlyList<KeyValuePair<string, UserReview>> Reviews) Read()
    {
        var settings = ReadSettings();
        if (!settings.Enabled || !File.Exists(_reviewsPath))
        {
            return (settings, Array.Empty<KeyValuePair<string, UserReview>>());
        }

        try
        {
            // Jellyfin Enhanced replaces this file atomically. Sharing reads also keeps
            // this reader compatible with older versions that write in place.
            using var stream = new FileStream(
                _reviewsPath,
                FileMode.Open,
                FileAccess.Read,
                FileShare.ReadWrite | FileShare.Delete);
            var store = JsonSerializer.Deserialize<AllReviewsStore>(stream, SerializerOptions);
            if (store?.Reviews is null)
            {
                throw new JsonException("The review store has no Reviews collection.");
            }

            var reviews = store.Reviews
                .Where(pair => pair.Value is not null)
                .ToArray();
            return (settings, reviews);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            _logger.LogWarning(ex, "Could not read Jellyfin Enhanced reviews from {ReviewsPath}", _reviewsPath);
            return (settings, Array.Empty<KeyValuePair<string, UserReview>>());
        }
    }

    internal static AllReviewsStore Deserialize(string json)
    {
        var store = JsonSerializer.Deserialize<AllReviewsStore>(json, SerializerOptions)
            ?? throw new JsonException("The review store is null.");
        if (store.Reviews is null)
        {
            throw new JsonException("The review store has no Reviews collection.");
        }

        return store;
    }

    private static EnhancedReviewSettings ReadSettings()
    {
        try
        {
            var assembly = AssemblyLoadContext.All
                .SelectMany(context => context.Assemblies)
                .FirstOrDefault(candidate => candidate.GetName().Name == "Jellyfin.Plugin.JellyfinEnhanced");
            var pluginType = assembly?.GetType("Jellyfin.Plugin.JellyfinEnhanced.JellyfinEnhanced");
            var plugin = pluginType?.GetProperty("Instance", BindingFlags.Public | BindingFlags.Static)?.GetValue(null);
            var configuration = pluginType?.GetProperty("Configuration")?.GetValue(plugin);
            if (configuration is null)
            {
                return new EnhancedReviewSettings(false, true, true);
            }

            return new EnhancedReviewSettings(
                GetBoolean(configuration, "ShowUserReviews", false),
                GetBoolean(configuration, "HideReviewsFromHiddenUsers", true),
                GetBoolean(configuration, "HideReviewsFromDisabledUsers", true));
        }
        catch (Exception ex) when (ex is AmbiguousMatchException or TargetInvocationException or InvalidOperationException)
        {
            // Fail closed: an unreadable Jellyfin Enhanced configuration must not
            // accidentally make moderated reviews visible.
            return new EnhancedReviewSettings(false, true, true);
        }
    }

    private static bool GetBoolean(object configuration, string propertyName, bool defaultValue)
        => configuration.GetType().GetProperty(propertyName)?.GetValue(configuration) is bool value
            ? value
            : defaultValue;
}
