using System.Reflection;
using System.Runtime.Loader;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Jellyfin.Plugin.RecentlyRated.Controllers;

[ApiController]
[Route("RecentlyRated")]
public sealed class RecentlyRatedController : ControllerBase
{
    [HttpGet("recently-rated.js")]
    [Produces("application/javascript")]
    public ActionResult GetScript() => GetResource("recently-rated.js", "application/javascript");

    [HttpGet("recently-rated.css")]
    [Produces("text/css")]
    public ActionResult GetStylesheet() => GetResource("recently-rated.css", "text/css");

    [HttpGet("status")]
    [Authorize(Roles = "Administrator")]
    public object GetStatus()
    {
        var assemblies = AssemblyLoadContext.All.SelectMany(context => context.Assemblies).ToArray();
        return new
        {
            sectionId = Services.RecentlyRatedSectionResults.SectionId,
            jellyfinEnhancedLoaded = assemblies.Any(assembly => assembly.GetName().Name == "Jellyfin.Plugin.JellyfinEnhanced"),
            homeScreenSectionsLoaded = assemblies.Any(assembly => assembly.GetName().Name == "Jellyfin.Plugin.HomeScreenSections"),
            fileTransformationLoaded = assemblies.Any(assembly => assembly.GetName().Name == "Jellyfin.Plugin.FileTransformation")
        };
    }

    private ActionResult GetResource(string fileName, string contentType)
    {
        var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(
            $"Jellyfin.Plugin.RecentlyRated.Web.{fileName}");
        if (stream is null)
        {
            return NotFound();
        }

        Response.Headers.CacheControl = "public, max-age=3600";
        return File(stream, contentType);
    }
}
