using System.Reflection;
using System.Runtime.Loader;
using System.Text.Json;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.RecentlyRated.Services;

public sealed class HomeSectionRegistration : BackgroundService
{
    private static readonly TimeSpan InitialDelay = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan RetryDelay = TimeSpan.FromSeconds(15);
    private static readonly TimeSpan SlowRetryDelay = TimeSpan.FromMinutes(1);

    private readonly ILogger<HomeSectionRegistration> _logger;
    private bool _sectionRegistered;
    private bool _transformationRegistered;
    private string? _lastWaitingMessage;

    public HomeSectionRegistration(ILogger<HomeSectionRegistration> logger)
    {
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            await Task.Delay(InitialDelay, stoppingToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            return;
        }

        var attempts = 0;
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                var assemblies = AssemblyLoadContext.All.SelectMany(context => context.Assemblies).ToArray();
                if (!_sectionRegistered)
                {
                    var homeSections = FindAssembly(assemblies, "Jellyfin.Plugin.HomeScreenSections");
                    if (homeSections is not null)
                    {
                        RegisterSection(homeSections);
                        _sectionRegistered = true;
                        _logger.LogInformation("Registered the Recently Rated row with Home Screen Sections");
                    }
                }

                if (!_transformationRegistered)
                {
                    var fileTransformation = FindAssembly(assemblies, "Jellyfin.Plugin.FileTransformation");
                    if (fileTransformation is not null)
                    {
                        RegisterTransformation(fileTransformation);
                        _transformationRegistered = true;
                        _logger.LogInformation("Registered the Recently Rated web-card enhancement");
                    }
                }

                if (_sectionRegistered && _transformationRegistered)
                {
                    return;
                }

                var waiting = string.Join(
                    " and ",
                    new[]
                    {
                        _sectionRegistered ? null : "Home Screen Sections",
                        _transformationRegistered ? null : "File Transformation"
                    }.Where(value => value is not null));
                if (!string.Equals(waiting, _lastWaitingMessage, StringComparison.Ordinal))
                {
                    _logger.LogWarning("Recently Rated is waiting for {Dependencies}", waiting);
                    _lastWaitingMessage = waiting;
                }
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Recently Rated dependency registration failed; it will be retried");
            }

            attempts++;
            try
            {
                await Task.Delay(attempts < 8 ? RetryDelay : SlowRetryDelay, stoppingToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                return;
            }
        }
    }

    private static Assembly? FindAssembly(IEnumerable<Assembly> assemblies, string name)
        => assemblies.FirstOrDefault(assembly => assembly.GetName().Name == name);

    private void RegisterSection(Assembly homeSections)
    {
        var payload = new Dictionary<string, object?>
        {
            ["id"] = RecentlyRatedSectionResults.SectionId,
            ["displayText"] = "Recently Rated",
            ["limit"] = 1,
            ["additionalData"] = RecentlyRatedSectionResults.AdditionalData,
            ["resultsAssembly"] = typeof(RecentlyRatedSectionResults).Assembly.FullName,
            ["resultsClass"] = typeof(RecentlyRatedSectionResults).FullName,
            ["resultsMethod"] = nameof(RecentlyRatedSectionResults.GetResults)
        };

        InvokeInterface(
            homeSections,
            "Jellyfin.Plugin.HomeScreenSections.PluginInterface",
            "RegisterSection",
            payload);
        EnsureSectionSettings(homeSections);
        InvalidateSectionCaches(homeSections);
    }

    private static void InvalidateSectionCaches(Assembly homeSections)
    {
        var pluginType = homeSections.GetType("Jellyfin.Plugin.HomeScreenSections.HomeScreenSectionsPlugin")
            ?? throw new InvalidOperationException("Home Screen Sections plugin type was not found");
        var plugin = pluginType.GetProperty("Instance", BindingFlags.Public | BindingFlags.Static)?.GetValue(null)
            ?? throw new InvalidOperationException("Home Screen Sections has not initialized");
        var serviceProvider = pluginType.GetProperty("ServiceProvider", BindingFlags.Instance | BindingFlags.NonPublic)
            ?.GetValue(plugin) as IServiceProvider
            ?? throw new InvalidOperationException("Home Screen Sections service provider was not found");
        var cacheType = homeSections.GetType("Jellyfin.Plugin.HomeScreenSections.Data.UserSectionsDataCache");
        if (cacheType is not null && serviceProvider.GetService(cacheType) is { } cache)
        {
            foreach (var name in new[] { "Cache", "PageHashOwnerIds", "PageHashExpiry" })
            {
                var dictionary = cacheType.GetProperty(name)?.GetValue(cache);
                dictionary?.GetType().GetMethod("Clear", Type.EmptyTypes)?.Invoke(dictionary, null);
            }
        }

        pluginType.GetMethod("BustCache", Type.EmptyTypes)?.Invoke(plugin, null);
    }

    private void RegisterTransformation(Assembly fileTransformation)
    {
        var payload = new Dictionary<string, object?>
        {
            ["id"] = "9d2bc037-aa10-421e-9389-c24dd1886cad",
            ["fileNamePattern"] = "index.html",
            ["callbackAssembly"] = typeof(WebTransformation).Assembly.FullName,
            ["callbackClass"] = typeof(WebTransformation).FullName,
            ["callbackMethod"] = nameof(WebTransformation.IndexHtml)
        };

        InvokeInterface(
            fileTransformation,
            "Jellyfin.Plugin.FileTransformation.PluginInterface",
            "RegisterTransformation",
            payload);
    }

    private static void InvokeInterface(Assembly assembly, string typeName, string methodName, object payload)
    {
        var method = assembly.GetType(typeName)?.GetMethod(methodName, BindingFlags.Public | BindingFlags.Static)
            ?? throw new InvalidOperationException($"{typeName}.{methodName} was not found");
        var parameters = method.GetParameters();
        if (parameters.Length != 1)
        {
            throw new InvalidOperationException($"{typeName}.{methodName} has an unsupported signature");
        }

        var parameterType = parameters[0].ParameterType;
        var argument = parameterType.IsInstanceOfType(payload)
            ? payload
            : parameterType.GetMethod("Parse", new[] { typeof(string) })?.Invoke(
                null,
                new object[] { JsonSerializer.Serialize(payload) })
                ?? throw new InvalidOperationException($"Cannot construct {parameterType.FullName}");
        method.Invoke(null, new[] { argument });
    }

    internal static bool EnsureSectionSettings(Assembly homeSections)
    {
        var pluginType = homeSections.GetType("Jellyfin.Plugin.HomeScreenSections.HomeScreenSectionsPlugin")
            ?? throw new InvalidOperationException("Home Screen Sections plugin type was not found");
        var plugin = pluginType.GetProperty("Instance", BindingFlags.Public | BindingFlags.Static)?.GetValue(null)
            ?? throw new InvalidOperationException("Home Screen Sections has not initialized");
        var configuration = pluginType.GetProperty("Configuration")?.GetValue(plugin)
            ?? throw new InvalidOperationException("Home Screen Sections configuration was not found");
        var property = configuration.GetType().GetProperty("SectionSettings")
            ?? throw new InvalidOperationException("Home Screen Sections SectionSettings was not found");
        var current = property.GetValue(configuration) as Array
            ?? Array.CreateInstance(property.PropertyType.GetElementType()!, 0);
        var entryType = property.PropertyType.GetElementType()
            ?? throw new InvalidOperationException("Home Screen Sections SectionSettings element type was not found");

        foreach (var entry in current)
        {
            if (entry is not null
                && string.Equals(
                    entryType.GetProperty("SectionId")?.GetValue(entry) as string,
                    RecentlyRatedSectionResults.SectionId,
                    StringComparison.Ordinal))
            {
                return false;
            }
        }

        var added = Activator.CreateInstance(entryType)
            ?? throw new InvalidOperationException("Cannot create a Home Screen Sections entry");
        SetProperty(entryType, added, "SectionId", RecentlyRatedSectionResults.SectionId);
        SetProperty(entryType, added, "Enabled", true);
        SetProperty(entryType, added, "AllowUserOverride", true);
        SetProperty(entryType, added, "LowerLimit", 1);
        SetProperty(entryType, added, "UpperLimit", 1);
        SetProperty(entryType, added, "OrderIndex", 990);
        SetProperty(entryType, added, "ViewMode", "Landscape");
        SetProperty(entryType, added, "HideWatchedItems", false);

        var next = Array.CreateInstance(entryType, current.Length + 1);
        Array.Copy(current, next, current.Length);
        next.SetValue(added, current.Length);
        property.SetValue(configuration, next);
        pluginType.GetMethod("SaveConfiguration", Type.EmptyTypes)?.Invoke(plugin, null);
        return true;
    }

    private static void SetProperty(Type type, object instance, string name, object value)
    {
        var property = type.GetProperty(name);
        if (property is null || !property.CanWrite)
        {
            return;
        }

        if (property.PropertyType.IsEnum)
        {
            if (Enum.TryParse(property.PropertyType, value.ToString(), out var parsed))
            {
                property.SetValue(instance, parsed);
            }
        }
        else
        {
            property.SetValue(instance, Convert.ChangeType(value, property.PropertyType));
        }
    }
}
