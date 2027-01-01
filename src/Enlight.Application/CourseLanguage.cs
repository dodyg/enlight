using System.Text.RegularExpressions;

namespace Enlight.Application;

/// <summary>The language of a course: what its pages are marked with, and what its player speaks.</summary>
public static partial class CourseLanguage
{
    /// <summary>The languages the player has words for. The same ones stand in words.ts. It speaks English in any other.</summary>
    public static IReadOnlyList<(string Code, string Name)> Spoken { get; } =
    [
        ("en", "English"), ("fr", "Français"), ("es", "Español"), ("de", "Deutsch"), ("pt", "Português"),
        ("id", "Bahasa Indonesia"), ("ar", "العربية"),
    ];

    public static bool IsCode(string language) => Code().IsMatch(language);

    /// <summary>A dialect counts as its language: fr-CA is spoken as fr.</summary>
    public static bool IsSpoken(string language) => Spoken.Any(s => s.Code == Primary(language));

    public static bool RightToLeft(string language) =>
        Primary(language) is "ar" or "ckb" or "dv" or "fa" or "he" or "ps" or "sd" or "ug" or "ur" or "yi";

    public static string Primary(string language) => language.Split('-')[0].ToLowerInvariant();

    // The shape of a BCP 47 tag. Whether the language exists is not looked up.
    [GeneratedRegex(@"\A[A-Za-z]{2,3}(-[A-Za-z0-9]{2,8})*\z")]
    private static partial Regex Code();
}
