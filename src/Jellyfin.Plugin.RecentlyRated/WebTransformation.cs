using System.Net;
using Jellyfin.Plugin.RecentlyRated.Models;
using MediaBrowser.Common.Net;

namespace Jellyfin.Plugin.RecentlyRated;

public static class WebTransformation
{
    public static string IndexHtml(PatchRequestPayload content)
    {
        var html = content.Contents ?? string.Empty;
        if (html.Contains("/RecentlyRated/recently-rated.js", StringComparison.Ordinal))
        {
            return html;
        }

        var baseUrl = Plugin.Instance?.ServerConfigurationManager.GetNetworkConfiguration().BaseUrl;
        var rootPath = string.IsNullOrWhiteSpace(baseUrl)
            ? string.Empty
            : "/" + baseUrl.Trim('/');
        var version = Plugin.Instance?.Version?.ToString() ?? "1.0.0";
        var prefix = WebUtility.HtmlEncode($"{rootPath}/RecentlyRated/recently-rated");
        var stylesheet = $"<link rel=\"stylesheet\" href=\"{prefix}.css?v={version}\" />";
        var script = $"<script src=\"{prefix}.js?v={version}\" defer></script>";

        return html
            .Replace("</head>", $"{stylesheet}</head>", StringComparison.OrdinalIgnoreCase)
            .Replace("</body>", $"{script}</body>", StringComparison.OrdinalIgnoreCase);
    }
}
