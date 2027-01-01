using System.Text.RegularExpressions;

namespace Enlight.Plugin.Hosting;

/// <summary>
/// What a dependency can ask for: one exact version, or <c>^x.y.z</c> for that release and the later ones
/// that keep its first non-zero number. A prerelease is only met by asking for it exactly.
/// </summary>
public static partial class ModuleVersions
{
    /// <summary>Releases by their numbers, each after its prereleases.</summary>
    public static readonly IComparer<string> Order = Comparer<string>.Create((left, right) =>
    {
        static (System.Version Core, bool Release, string Text) Parts(string version)
        {
            var text = version.Split('+')[0];
            var core = text.Split('-')[0];
            return (System.Version.TryParse(core, out var parsed) ? parsed : new(), core == text, text);
        }

        var (a, b) = (Parts(left), Parts(right));
        var order = a.Core.CompareTo(b.Core);
        order = order != 0 ? order : a.Release.CompareTo(b.Release);
        return order != 0 ? order : string.CompareOrdinal(a.Text, b.Text);
    });

    public static bool IsVersion(string? text) => text is not null && Semantic().IsMatch(text);

    public static bool IsRequirement(string? text) =>
        text is not null && (text.StartsWith('^') ? Release().IsMatch(text.AsSpan(1)) : IsVersion(text));

    public static bool Satisfies(string version, string required)
    {
        if (!required.StartsWith('^'))
        {
            return version == required;
        }

        var core = version.Split('+')[0];
        if (core.Contains('-'))
        {
            return false;
        }

        var have = core.Split('.');
        var least = required[1..].Split('.');
        // Up to and with the first non-zero number nothing may change.
        var kept = least[0] != "0" ? 1 : least[1] != "0" ? 2 : 3;
        for (var at = 0; at < 3; at++)
        {
            var order = have[at].Length != least[at].Length
                ? have[at].Length.CompareTo(least[at].Length)
                : string.CompareOrdinal(have[at], least[at]);
            if (order != 0)
            {
                return at >= kept && order > 0;
            }
        }

        return true;
    }

    [GeneratedRegex(@"\A(0|[1-9][0-9]*)\.(0|[1-9][0-9]*)\.(0|[1-9][0-9]*)(-[0-9A-Za-z-]+(\.[0-9A-Za-z-]+)*)?(\+[0-9A-Za-z-]+(\.[0-9A-Za-z-]+)*)?\z")]
    private static partial Regex Semantic();

    [GeneratedRegex(@"\A(0|[1-9][0-9]*)\.(0|[1-9][0-9]*)\.(0|[1-9][0-9]*)\z")]
    private static partial Regex Release();
}
