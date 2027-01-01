using Enlight.Plugin.Abstractions;

namespace Enlight.Publishing;

/// <summary>One LMS an author publishes for, as known on this device (S07).</summary>
/// <param name="Editions">The publisher IDs the LMS takes.</param>
/// <param name="MaxBytes">The largest ZIP it takes. Null is unknown, which is not checked.</param>
/// <param name="LastVerified">When a package was last tested there. Null is never.</param>
public sealed record TargetPreset(
    Guid Id, string Name, string LmsVersion, string[] Editions, long? MaxBytes = null, DateOnly? LastVerified = null);

/// <summary>One publisher the application offers.</summary>
/// <param name="Label">What the author calls it.</param>
/// <param name="Suffix">What its file names end with, such as <c>scorm12</c>.</param>
public sealed record Edition(PublisherContribution Publisher, string Version, string Label, string Suffix);

public static class Targets
{
    public const string Scorm12 = "org.enlight.publisher.scorm12", Scorm2004 = "org.enlight.publisher.scorm2004",
        Html5 = "org.enlight.publisher.html5", Scorm2004Third = "org.enlight.publisher.scorm2004-3",
        Xapi = "org.enlight.publisher.xapi", Cmi5 = "org.enlight.publisher.cmi5";

    /// <summary>The presets every installation has. They cannot be changed or removed.</summary>
    public static readonly TargetPreset[] Builtin =
    [
        new(new("6f0c5a52-3c7d-4a39-9d0a-0b8f2f5c1a01"), "Generic SCORM LMS", "any", [Scorm12, Scorm2004]),
        // Moodle documents no native SCORM 2004 support: https://docs.moodle.org/502/en/SCORM_FAQ
        new(new("6f0c5a52-3c7d-4a39-9d0a-0b8f2f5c1a02"), "Moodle (built-in SCORM activity)", "5.x", [Scorm12]),
        new(new("6f0c5a52-3c7d-4a39-9d0a-0b8f2f5c1a03"), "Web server, no LMS", "any", [Html5]),
        new(new("6f0c5a52-3c7d-4a39-9d0a-0b8f2f5c1a04"), "Learning system with xAPI or cmi5", "any", [Xapi, Cmi5]),
        // Kept apart: its 4,000 characters of saved progress hold much less than the other editions.
        new(new("6f0c5a52-3c7d-4a39-9d0a-0b8f2f5c1a05"), "SCORM 2004 3rd Edition LMS", "any", [Scorm2004Third]),
    ];

    /// <summary>What to try in a staging course after uploading (S08).</summary>
    public static string[] Checklist(TargetPreset target, bool graded, bool atRisk)
    {
        if (target.Editions is [Html5])
            return
            [
                "Unpack the ZIP on a test web server and open index.html from it, not from the folder.",
                "Check that pages, media and questions work, and that nothing is requested from elsewhere.",
                "Leave half way, open it again in the same browser and check that it resumes.",
                "Open it with storage blocked and check that the course still works.",
                "No LMS records completion or scores for this edition.",
            ];
        var list = new List<string>
        {
            $"Upload the ZIP to a staging course in {target.Name}, not to the live one.",
            "Start it as a test learner and check that it opens with the course title.",
            "Leave half way with Save and exit, start it again and check that it resumes where you left.",
            "Finish it and check the completion status in the LMS report.",
        };
        if (graded) list.Add("Fail the assessment once, then pass it, and check the status and score each time.");
        if (atRisk) list.Add("Replace a copy of the deployed package while a test learner is part way, "
            + "and check that attempt.");
        list.Add("Replacing a ZIP does not promise that the LMS keeps existing registrations.");
        list.Add("When it has passed, record the date on the target preset.");
        return [.. list];
    }
}
