using Enlight.Plugin.Abstractions;

namespace Enlight.Plugin.Hosting;

/// <summary>A module compiled into the application. Nothing of it runs until it is activated.</summary>
public sealed record BundledPlugin(PluginManifest Manifest, Func<IEnlightPlugin> Create);

public static class BundledPlugins
{
    /// <summary>
    /// The registry of this build, written out so that Native AOT keeps what it names and no assembly is
    /// searched or loaded. No module ships yet.
    /// </summary>
    public static IReadOnlyList<BundledPlugin> All { get; } = [];
}
