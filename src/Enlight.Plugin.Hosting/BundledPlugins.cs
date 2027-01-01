using Enlight.Plugin.Abstractions;

namespace Enlight.Plugin.Hosting;

/// <summary>A module compiled into the application. Nothing of it runs until it is activated.</summary>
public sealed record BundledPlugin(PluginManifest Manifest, Func<IEnlightPlugin> Create);

/// <summary>Static registration for stateless modules. Contributions are created only on activation.</summary>
public static class BundledPlugins
{
    public static BundledPlugin Define(PluginManifest manifest, Func<Contribution[]> contributions) =>
        new(manifest, () => new StaticPlugin(contributions));

    private sealed class StaticPlugin(Func<Contribution[]> contributions) : IEnlightPlugin
    {
        public ValueTask ActivateAsync(IPluginContext context, CancellationToken cancellation)
        {
            foreach (var item in contributions())
            {
                cancellation.ThrowIfCancellationRequested();
                context.Add(item);
            }
            return ValueTask.CompletedTask;
        }

        public ValueTask DeactivateAsync() => ValueTask.CompletedTask;
    }
}
