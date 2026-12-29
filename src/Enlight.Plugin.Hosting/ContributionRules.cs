using Enlight.Plugin.Abstractions;

namespace Enlight.Plugin.Hosting;

/// <summary>What a registered contribution can be.</summary>
internal static class ContributionRules
{
    /// <summary>Why it makes no sense, or null.</summary>
    public static string? Problem(Contribution contribution) => contribution switch
    {
        CommandContribution { Execute: null } => "A command has nothing to run.",
        FieldContribution f when !Enum.IsDefined(f.Type) || f.Hint is null => "A field has no type or hint.",
        FieldContribution { Type: FieldKind.Choice } f when f.Options is not { Count: > 0 } ||
            !f.Options.All(ManifestRules.IsLine) || f.Options.Distinct(StringComparer.Ordinal).Count() < f.Options.Count
            => "A choice needs different options.",
        FieldContribution { Type: not FieldKind.Choice, Options: not null } => "Only a choice has options.",
        ValidatorContribution { Validate: null } => "A validator has nothing to run.",
        ActivityContribution a when a.SchemaVersion < 1 || a.MaxStateCharacters < 0 || a.Validate is null ||
            a.Triggers is not { Count: > 0 } || !a.Triggers.All(ManifestRules.IsLine)
            => "An activity needs a schema version, a state size, completion triggers and a validator.",
        ThemeContribution t when string.IsNullOrWhiteSpace(t.Stylesheet) => "A theme has no style.",
        NavigationContribution n when n.PlayerEntry is null || !ManifestRules.IsRelativePath(n.PlayerEntry)
            => "A menu needs player code within its module.",
        PublisherContribution p when !ManifestRules.IsLine(p.TargetSpecification) || p.PresetSchemaVersion < 1 ||
            p.Capabilities is null || p.Limits is null || p.Validate is null || p.Build is null
            => "A publisher needs a target, a preset schema version, its capabilities and a build.",
        ListenerContribution { Handle: null } => "A listener has nothing to run.",
        _ => null,
    };
}
