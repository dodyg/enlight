using System.Text.Json;
using Enlight.Plugin.Abstractions;

namespace Enlight.Plugin.Hosting;

/// <summary>What went wrong and how often, without any project content.</summary>
public sealed record PluginFailure(string ModuleId, string Category, string Detail, int Count = 1);

/// <summary>A contribution of an active module with what its manifest says of it.</summary>
public sealed record Registered<T>(string ModuleId, ContributionDeclaration Declaration, T Contribution)
    where T : Contribution;

/// <summary>
/// Activates the bundled modules. What a manifest says is checked before any code of its module runs.
/// A module's registrations appear all together or not at all and a failure in it stays in it. None of
/// its code runs on the caller's thread. A module that keeps failing or does not come back in time is
/// turned off. A module starts only after the modules it needs and stops before them.
/// </summary>
public sealed class PluginHost : IAsyncDisposable
{
    /// <summary>Failures in a row of one contribution after which its module is turned off.</summary>
    public const int Patience = 3;

    private const int KeptFailures = 100;

    /// <summary>Events a listener can have waiting. More are dropped.</summary>
    private const int Queue = 32;

    private readonly bool safeMode;
    private readonly TimeProvider time;
    private readonly TimeSpan activationLimit;
    private readonly TimeSpan workLimit;
    private readonly TimeSpan releaseLimit = TimeSpan.FromSeconds(2);
    private readonly Lock gate = new();
    private readonly Dictionary<string, BundledPlugin> bundled = new(StringComparer.Ordinal);
    private readonly Dictionary<string, Module> modules = new(StringComparer.Ordinal);

    /// <summary>Manifests whose modules are starting. Their names are taken already.</summary>
    private readonly Dictionary<string, PluginManifest> starting = new(StringComparer.Ordinal);

    private readonly List<PluginFailure> failures = [];
    private readonly Dictionary<Contribution, Listening> listening = new(ReferenceEqualityComparer.Instance);
    private bool disposed;

    /// <exception cref="ArgumentException">Two bundled modules have one ID.</exception>
    public PluginHost(
        IReadOnlyList<BundledPlugin> registry, bool safeMode, TimeProvider? time = null,
        TimeSpan? activationLimit = null, TimeSpan? workLimit = null)
    {
        this.safeMode = safeMode;
        this.time = time ?? TimeProvider.System;
        this.activationLimit = activationLimit ?? TimeSpan.FromSeconds(5);
        this.workLimit = workLimit ?? TimeSpan.FromSeconds(10);
        foreach (var plugin in registry)
        {
            // A copy, so that what is checked is what is shown.
            bundled.Add(plugin.Manifest.Id, plugin with { Manifest = Copy(plugin.Manifest) });
        }
    }

    /// <summary>Every bundled module, active or not, without running any of them.</summary>
    public IReadOnlyList<PluginManifest> Manifests =>
        [.. bundled.Values.Select(p => Copy(p.Manifest)).OrderBy(m => m.Id, StringComparer.Ordinal)];

    /// <summary>Each kind of failure once, with how often it happened.</summary>
    public IReadOnlyList<PluginFailure> Failures
    {
        get
        {
            lock (gate)
            {
                return [.. failures];
            }
        }
    }

    /// <summary>A module was turned off because it or one that it needs failed. Raised on any thread.</summary>
    public event Action<string>? TurnedOff;

    public IReadOnlyList<string> Active
    {
        get
        {
            lock (gate)
            {
                return [.. modules.Keys.Order(StringComparer.Ordinal)];
            }
        }
    }

    /// <summary>The help of the active modules, by module and then in the order each gave it.</summary>
    public IReadOnlyList<(string ModuleId, HelpTopic Topic)> Help
    {
        get
        {
            lock (gate)
            {
                return [.. modules.Values.OrderBy(m => m.Id, StringComparer.Ordinal).SelectMany(m => m.Manifest.Help.Select(topic => (m.Id, topic)))];
            }
        }
    }

    public IReadOnlyList<Registered<CommandContribution>> Commands => Of<CommandContribution>();

    /// <summary>The contributions of one type from the active modules, by ID.</summary>
    public IReadOnlyList<Registered<T>> Of<T>()
        where T : Contribution
    {
        lock (gate)
        {
            return
            [
                .. modules.Values
                    .SelectMany(m => m.Added.OfType<T>().Select(c => new Registered<T>(
                        m.Id, m.Manifest.Contributes.Single(d => d.Kind == c.Kind && d.Id == c.Id), c)))
                    .OrderBy(r => r.Contribution.Id, StringComparer.Ordinal),
            ];
        }
    }

    /// <summary>False, with a recorded failure and nothing registered, when the module is not taken.</summary>
    public async Task<bool> ActivateAsync(string moduleId)
    {
        if (!bundled.TryGetValue(moduleId, out var plugin))
        {
            return Refuse(moduleId, "unknown", "There is no such bundled module.");
        }

        var manifest = plugin.Manifest;
        if (ManifestRules.Problem(manifest) is { } unfit)
        {
            return Refuse(moduleId, "descriptor", unfit);
        }

        if (PluginApi.Current < manifest.HostApi.Min || PluginApi.Current > manifest.HostApi.Max)
        {
            return Refuse(moduleId, "incompatible",
                $"It needs API {manifest.HostApi.Min} to {manifest.HostApi.Max}; this is {PluginApi.Current}.");
        }

        if (safeMode && manifest.Optional)
        {
            return Refuse(moduleId, "safe-mode", "Optional modules are off in safe mode.");
        }

        lock (gate)
        {
            var conflict = disposed ? "The application is closing."
                : modules.ContainsKey(moduleId) || starting.ContainsKey(moduleId) ? "A module with this ID is already active."
                : Collision(manifest);
            if (conflict is not null)
            {
                return Refuse(moduleId, "conflict", conflict);
            }

            if (Unmet(manifest) is { } unmet)
            {
                return Refuse(moduleId, "incompatible", unmet);
            }

            // Turned on again, it starts with a clean record.
            failures.RemoveAll(f => f.ModuleId == moduleId);
            starting.Add(moduleId, manifest);
        }

        var module = new Module(manifest);
        try
        {
            using var limit = new CancellationTokenSource(activationLimit, time);
            var token = limit.Token;
            await Task.Run(
                () =>
                {
                    module.Plugin = plugin.Create();
                    return module.Plugin.ActivateAsync(module, token).AsTask();
                },
                CancellationToken.None).WaitAsync(token).ConfigureAwait(false);

            var added = module.Seal();
            var problem = added.Select(ContributionRules.Problem).FirstOrDefault(p => p is not null)
                ?? Mismatch(manifest, added);
            lock (gate)
            {
                // What it needs may have been turned off while it started.
                problem ??= Unmet(manifest);
                if (problem is null && !disposed)
                {
                    modules.Add(moduleId, module);
                    return true;
                }
            }

            Refuse(moduleId, "contribution", problem ?? "The application is closing.");
        }
        catch (OperationCanceledException)
        {
            Refuse(moduleId, "activation", "It did not start in time.");
        }
        catch (Exception error)
        {
            Refuse(moduleId, "activation", error.GetType().Name);
        }
        finally
        {
            lock (gate)
            {
                starting.Remove(moduleId);
            }
        }

        await ReleaseAsync(module).ConfigureAwait(false);
        return false;
    }

    /// <summary>
    /// Runs one contribution of an active module on another thread. A failure is recorded and gives the
    /// fallback, and so does a module that is slow or was turned off meanwhile.
    /// </summary>
    public async Task<T> RunAsync<T>(Contribution contribution, Func<T> call, T fallback)
    {
        Module? owner;
        lock (gate)
        {
            owner = modules.Values.FirstOrDefault(m => m.Added.Any(own => ReferenceEquals(own, contribution)));
        }

        if (owner is null)
        {
            return fallback;
        }

        var running = Task.Run(call);
        try
        {
            var result = await running.WaitAsync(workLimit, time).ConfigureAwait(false);
            lock (gate)
            {
                owner.Failed.Remove(contribution);
            }

            return owner.Stopped ? fallback : result;
        }
        catch (TimeoutException) when (!running.IsCompleted)
        {
            // Its thread cannot be taken back, so it is not given another.
            Fail(owner, contribution, "time-limit", "It took too long.", off: true);
        }
        catch (Exception error)
        {
            Fail(owner, contribution, "contribution", error.GetType().Name);
        }

        return fallback;
    }

    /// <summary>Runs a command. Returns why not, or null when it ran.</summary>
    public async Task<string?> InvokeAsync(string commandId)
    {
        if (Commands.FirstOrDefault(c => c.Contribution.Id == commandId)?.Contribution is not { } command)
        {
            return "The command is not available. Its module may be turned off.";
        }

        return await RunAsync(
            command,
            () =>
            {
                if (command.Unavailable?.Invoke() is { } reason)
                {
                    return reason;
                }

                command.Execute();
                return null;
            },
            "The command failed.").ConfigureAwait(false);
    }

    /// <summary>
    /// Tells the listeners of an event and does not wait for them. Each listener is told in turn and
    /// apart from the others; one already waiting for an event is not told of it twice.
    /// </summary>
    /// <returns>Complete when those told now have run.</returns>
    public Task Raise(CourseEvent raised)
    {
        var told = new List<Task>();
        foreach (var listener in Of<ListenerContribution>().Where(l => l.Contribution.Event == raised.Kind))
        {
            var contribution = listener.Contribution;
            lock (gate)
            {
                if (!listening.TryGetValue(contribution, out var queue))
                {
                    listening.Add(contribution, queue = new());
                }

                if (queue.Waiting.Contains(raised))
                {
                    continue;
                }

                if (queue.Waiting.Count >= Queue)
                {
                    Record(listener.ModuleId, "queue", "An event was dropped, as too many were waiting.");
                    continue;
                }

                queue.Waiting.Add(raised);
                queue.Last = queue.Last.ContinueWith(
                    _ =>
                    {
                        lock (gate)
                        {
                            queue.Waiting.Remove(raised);
                        }

                        return RunAsync(
                            contribution,
                            () =>
                            {
                                contribution.Handle(raised);
                                return true;
                            },
                            false);
                    },
                    CancellationToken.None, TaskContinuationOptions.None, TaskScheduler.Default).Unwrap();
                told.Add(queue.Last);
            }
        }

        return Task.WhenAll(told);
    }

    /// <summary>Turns a module off, and before it every active module that needs it.</summary>
    public async Task DisableAsync(string moduleId)
    {
        var taken = new List<Module>();
        lock (gate)
        {
            Take(moduleId, taken);
        }

        await ReleaseInTurnAsync(taken).ConfigureAwait(false);
    }

    public async ValueTask DisposeAsync()
    {
        lock (gate)
        {
            disposed = true;
        }

        // Those that nothing needs go together, so that several slow ones take no longer than one.
        while (true)
        {
            string[] free;
            lock (gate)
            {
                free = [.. modules.Keys.Where(id => !modules.Values.Any(m => Needs(m.Manifest, id)))];
            }

            if (free.Length == 0)
            {
                return;
            }

            await Task.WhenAll(free.Select(DisableAsync)).ConfigureAwait(false);
        }
    }

    private static bool Needs(PluginManifest manifest, string id) => manifest.Dependencies.Any(d => d.Id == id);

    /// <summary>Removes a module and, ahead of it, those that need it. Called under the lock.</summary>
    private void Take(string id, List<Module> taken)
    {
        if (!modules.ContainsKey(id))
        {
            return;
        }

        foreach (var dependent in modules.Values.Where(m => Needs(m.Manifest, id)).Select(m => m.Id).ToArray())
        {
            Take(dependent, taken);
        }

        if (modules.Remove(id, out var module))
        {
            foreach (var contribution in module.Added)
            {
                listening.Remove(contribution);
            }

            taken.Add(module);
        }
    }

    private async Task ReleaseInTurnAsync(IReadOnlyList<Module> taken)
    {
        foreach (var module in taken)
        {
            await ReleaseAsync(module).ConfigureAwait(false);
        }
    }

    /// <summary>A module that it needs and that is not active, or one that excludes it. Called under the lock.</summary>
    private string? Unmet(PluginManifest candidate)
    {
        foreach (var needed in candidate.Dependencies)
        {
            if (!modules.TryGetValue(needed.Id, out var active) ||
                !ModuleVersions.Satisfies(active.Manifest.Version, needed.Version))
            {
                return $"It needs {needed.Id} {needed.Version}, which is not active.";
            }
        }

        var excluded = modules.Values.Select(m => m.Manifest).Concat(starting.Values)
            .FirstOrDefault(other => other.Id != candidate.Id &&
                (candidate.Conflicts.Contains(other.Id) || other.Conflicts.Contains(candidate.Id)));
        return excluded is null ? null : $"It and {excluded.Id} exclude each other.";
    }

    /// <summary>A name that an active or starting module has already, or null.</summary>
    private string? Collision(PluginManifest candidate)
    {
        foreach (var other in modules.Values.Select(m => m.Manifest).Concat(starting.Values))
        {
            foreach (var declared in candidate.Contributes)
            {
                if (other.Contributes.Any(c => c.Kind == declared.Kind && c.Id == declared.Id))
                {
                    return $"{declared.Id} belongs to {other.Id}.";
                }

                if (declared.Shortcut is { } shortcut &&
                    other.Contributes.Any(c => string.Equals(c.Shortcut, shortcut, StringComparison.OrdinalIgnoreCase)))
                {
                    return $"The shortcut {shortcut} belongs to {other.Id}.";
                }
            }
        }

        return null;
    }

    /// <summary>Why what was registered is not what was declared, or null.</summary>
    private static string? Mismatch(PluginManifest manifest, IReadOnlyList<Contribution> added)
    {
        var missing = manifest.Contributes.ToDictionary(d => (d.Kind, d.Id));
        foreach (var contribution in added)
        {
            if (!missing.Remove((contribution.Kind, contribution.Id), out var declared))
            {
                return "It registered a contribution twice or one that its manifest does not declare.";
            }

            if (contribution is ListenerContribution listener && listener.Event != declared.On)
            {
                return $"The event for {listener.Id} differs from its declaration.";
            }

            if (contribution is ActivityContribution activity && declared.Activity is { } contract &&
                (activity.SchemaVersion != contract.SchemaVersion ||
                 activity.MaxStateCharacters != contract.MaxStateCharacters ||
                 !contract.Triggers.ToHashSet(StringComparer.Ordinal).SetEquals(activity.Triggers)))
            {
                return $"The activity contract for {activity.Id} differs from its declaration.";
            }
        }

        return missing.Count > 0 ? "It did not register everything that its manifest declares." : null;
    }

    private void Fail(Module module, Contribution source, string category, string detail, bool off = false)
    {
        var taken = new List<Module>();
        lock (gate)
        {
            Record(module.Id, category, detail);
            var count = module.Failed[source] = module.Failed.GetValueOrDefault(source) + 1;
            if ((!off && count < Patience) || modules.GetValueOrDefault(module.Id) != module)
            {
                return;
            }

            Take(module.Id, taken);
        }

        _ = ReleaseInTurnAsync(taken);
        foreach (var stopped in taken)
        {
            TurnedOff?.Invoke(stopped.Id);
        }
    }

    private void Record(string id, string category, string detail)
    {
        lock (gate)
        {
            var at = failures.FindIndex(f => (f.ModuleId, f.Category, f.Detail) == (id, category, detail));
            if (at >= 0)
            {
                failures[at] = failures[at] with { Count = failures[at].Count + 1 };
            }
            else if (failures.Count < KeptFailures)
            {
                failures.Add(new(id, category, detail));
            }
        }
    }

    private bool Refuse(string id, string category, string detail)
    {
        Record(id, category, detail);
        return false;
    }

    private async Task ReleaseAsync(Module module)
    {
        module.Stop();
        try
        {
            // What it registered on its lifetime is its own code too, and may throw or wait.
            await Task.Run(async () =>
            {
                try
                {
                    module.Cancel();
                }
                finally
                {
                    if (module.Plugin is { } plugin)
                    {
                        await plugin.DeactivateAsync().ConfigureAwait(false);
                    }
                }
            }).WaitAsync(releaseLimit, time).ConfigureAwait(false);
        }
        catch (Exception error)
        {
            Record(module.Id, "deactivation", error.GetBaseException().GetType().Name);
        }
    }

    private static PluginManifest Copy(PluginManifest manifest) =>
        JsonSerializer.Deserialize(
            JsonSerializer.SerializeToUtf8Bytes(manifest, PluginJson.Default.PluginManifest),
            PluginJson.Default.PluginManifest)!;

    private sealed class Listening
    {
        public HashSet<CourseEvent> Waiting { get; } = [];

        public Task Last { get; set; } = Task.CompletedTask;
    }

    private sealed class Module(PluginManifest manifest) : IPluginContext
    {
        private readonly CancellationTokenSource lifetime = new();
        private readonly Lock adding = new();
        private readonly List<Contribution> added = [];
        private bool closed;
        private volatile bool stopped;

        public PluginManifest Manifest => manifest;

        public string Id => manifest.Id;

        public IEnlightPlugin? Plugin { get; set; }

        /// <summary>Complete once <see cref="Seal"/> has run, and read only then.</summary>
        public IReadOnlyList<Contribution> Added => added;

        public bool Stopped => stopped;

        /// <summary>How often in a row each contribution failed. Kept by the host.</summary>
        public Dictionary<Contribution, int> Failed { get; } = new(ReferenceEqualityComparer.Instance);

        public CancellationToken Lifetime => lifetime.Token;

        public void Add(Contribution contribution)
        {
            ArgumentNullException.ThrowIfNull(contribution);
            lock (adding)
            {
                if (closed)
                {
                    throw new InvalidOperationException("Registrations are made during activation.");
                }

                added.Add(contribution);
            }
        }

        public IReadOnlyList<Contribution> Seal()
        {
            lock (adding)
            {
                closed = true;
                return added;
            }
        }

        public void Stop()
        {
            stopped = true;
            Seal();
        }

        public void Cancel() => lifetime.Cancel();
    }
}
