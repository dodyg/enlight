using Enlight.Contracts;

namespace Enlight.Plugin.Abstractions;

/// <summary>The extension API of this build. A module states the range it was made for.</summary>
public static class PluginApi
{
    public const int Current = 1;
}

/// <summary>
/// A page of help. The host lists it, searches it and draws it. HTML stays text, nothing is fetched and
/// links are not followed.
/// </summary>
/// <param name="Title">One short line, different from the module's other titles.</param>
/// <param name="Markdown">At most <see cref="MostText"/> characters. The title is not repeated in it.</param>
public sealed record HelpTopic(string Title, string Markdown)
{
    public const int MostTitle = 80;
    public const int MostText = 50_000;
    public const int MostTopics = 20;
}

public enum ContributionKind { Command, Field, Validator, Activity, Theme, Navigation, Publisher, Listener }

/// <summary>
/// What a module registers while it is activated. Its manifest has already declared the ID, with the
/// title and any shortcut, so the host can show it and check it without running the module.
/// </summary>
public abstract record Contribution(string Id)
{
    public abstract ContributionKind Kind { get; }
}

/// <summary>One action, the same from the palette, a menu or a shortcut.</summary>
/// <param name="Unavailable">Why the command cannot run now, or null when it can.</param>
public sealed record CommandContribution(string Id, Action Execute, Func<string?>? Unavailable = null)
    : Contribution(Id)
{
    public override ContributionKind Kind => ContributionKind.Command;
}

public enum FieldKind { Text, Number, Switch, Choice }

/// <summary>
/// An author field in the inspector. Its value is kept as extension data of the owning module under
/// the field's ID.
/// </summary>
/// <param name="Options">What can be chosen, for <see cref="FieldKind.Choice"/> only.</param>
/// <param name="Hint">An example of what can be typed.</param>
public sealed record FieldContribution(
    string Id, FieldKind Type = FieldKind.Text, IReadOnlyList<string>? Options = null, string Hint = "")
    : Contribution(Id)
{
    public override ContributionKind Kind => ContributionKind.Field;
}

public enum FindingSeverity { Information, Warning, Error }

/// <param name="Code">A stable diagnostic code, such as <c>missing-alt-text</c>.</param>
/// <param name="Repair">What the author can do about it.</param>
public sealed record Finding(FindingSeverity Severity, string Code, Guid? NodeId, string Message, string Repair);

/// <summary>Adds findings about a course. It cannot suppress those of the host.</summary>
public sealed record ValidatorContribution(string Id, Func<CourseContent, IReadOnlyList<Finding>> Validate)
    : Contribution(Id)
{
    public override ContributionKind Kind => ContributionKind.Validator;
}

/// <summary>
/// An activity type. A course stores its ID in <see cref="Activity.ModuleId"/>, so it is the ID of the
/// module and a module has at most one.
/// </summary>
/// <param name="Triggers">The completion events it can report.</param>
/// <param name="MaxStateCharacters">The most it saves for a learner, for the publish size budget.</param>
public sealed record ActivityContribution(
    string Id, int SchemaVersion, IReadOnlyList<string> Triggers, int MaxStateCharacters,
    Func<Activity, IReadOnlyList<Finding>> Validate) : Contribution(Id)
{
    public override ContributionKind Kind => ContributionKind.Activity;
}

/// <summary>Styling of the player only.</summary>
public sealed record ThemeContribution(string Id, string Stylesheet) : Contribution(Id)
{
    public override ContributionKind Kind => ContributionKind.Theme;
}

/// <summary>A menu of the player.</summary>
/// <param name="PlayerEntry">The player code that draws it, as a relative path within the module.</param>
public sealed record NavigationContribution(string Id, string PlayerEntry) : Contribution(Id)
{
    public override ContributionKind Kind => ContributionKind.Navigation;
}

/// <summary>A publishing target.</summary>
/// <param name="Validate">What in the snapshot or the preset the target cannot take. Errors stop its build.</param>
/// <param name="Build">Makes the files of the package. The host checks them and writes the ZIP.</param>
public sealed record PublisherContribution(
    string Id, string TargetSpecification, int PresetSchemaVersion,
    PublisherCapabilities Capabilities, PublisherLimits Limits,
    Func<PublicationSnapshot, byte[], IReadOnlyList<Finding>> Validate,
    Func<PublishJob, CancellationToken, Task<Package>> Build) : Contribution(Id)
{
    public override ContributionKind Kind => ContributionKind.Publisher;
}

/// <summary>Something that happened to a course. Listeners observe it and cannot veto it.</summary>
public sealed record CourseEvent(string Kind, Guid? NodeId = null);

/// <summary>What <see cref="CourseEvent.Kind"/> can be.</summary>
public static class CourseEvents
{
    public const string CourseOpened = "courseOpened";
    public const string CourseSaved = "courseSaved";
    public const string ActivitySelected = "activitySelected";
}

/// <summary>Is told of one kind of event, apart from whatever raised it.</summary>
public sealed record ListenerContribution(string Id, string Event, Action<CourseEvent> Handle) : Contribution(Id)
{
    public override ContributionKind Kind => ContributionKind.Listener;
}

/// <summary>What a module works with.</summary>
public interface IPluginContext
{
    /// <summary>Cancelled when the module is disabled.</summary>
    CancellationToken Lifetime { get; }

    /// <summary>Only during activation, and only for a contribution that the manifest declares.</summary>
    void Add(Contribution contribution);
}

public interface IEnlightPlugin
{
    ValueTask ActivateAsync(IPluginContext context, CancellationToken cancellation);

    ValueTask DeactivateAsync();
}
