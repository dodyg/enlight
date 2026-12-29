using System.Text.RegularExpressions;

namespace Enlight.Publishing;

/// <summary>The files a page or script of the player loads, by relative path.</summary>
internal static partial class Links
{
    public static IEnumerable<string> Of(string text) => References().Matches(text)
        .Select(match => match.Groups[1].Value)
        .Where(target => !target.StartsWith('#') && !target.Contains(':'));

    [GeneratedRegex("""(?:from\s+|import\s+|src=|href=)["']([^"']+)["']""")]
    private static partial Regex References();
}
