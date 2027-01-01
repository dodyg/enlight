using System.Runtime.InteropServices;
using System.Runtime.InteropServices.Marshalling;
using Enlight.Application;

// The spelling checker Windows carries, so that nothing has to be bundled or sent anywhere. Only the methods
// used are named; the ones before them keep their places.
[GeneratedComInterface, Guid("8E018A9D-2415-4677-BF08-794EA61F94BB")]
internal partial interface ISpellCheckerFactory
{
    nint SupportedLanguages();
    [return: MarshalAs(UnmanagedType.Bool)] bool IsSupported([MarshalAs(UnmanagedType.LPWStr)] string tag);
    ISpellChecker CreateSpellChecker([MarshalAs(UnmanagedType.LPWStr)] string tag);
}

[GeneratedComInterface, Guid("B6FD0B71-E2BC-4653-8D05-F197E412770B")]
internal partial interface ISpellChecker
{
    nint LanguageTag();
    IEnumSpellingError Check([MarshalAs(UnmanagedType.LPWStr)] string text);
    IEnumString Suggest([MarshalAs(UnmanagedType.LPWStr)] string word);
}

[GeneratedComInterface, Guid("803E3BD4-2828-4410-8290-418D1D73C762")]
internal partial interface IEnumSpellingError
{
    [PreserveSig] int Next(out ISpellingError? error);
}

[GeneratedComInterface, Guid("B7C82D61-FBE8-4B47-9B27-6C0D2E0DE0A3")]
internal partial interface ISpellingError
{
    uint StartIndex();
    uint ErrorLength();
}

[GeneratedComInterface, Guid("00000101-0000-0000-C000-000000000046")]
internal partial interface IEnumString
{
    [PreserveSig] int Next(uint count, out nint text, out uint fetched);
}

internal sealed partial class WindowsSpeller : ISpeller
{
    private readonly ISpellChecker checker;

    private WindowsSpeller(ISpellChecker checker) => this.checker = checker;

    [LibraryImport("ole32.dll")]
    private static partial int CoCreateInstance(in Guid type, nint outer, uint context, in Guid id, out nint made);

    /// <summary>Null when Windows has no dictionary for the language.</summary>
    public static WindowsSpeller? For(string language)
    {
        if (!OperatingSystem.IsWindows()) return null;
        try
        {
            if (CoCreateInstance(new("7AB36653-1796-484B-BDFA-E74F1DB7C1DC"), 0, 1,
                new("8E018A9D-2415-4677-BF08-794EA61F94BB"), out var pointer) < 0) return null;
            var factory = (ISpellCheckerFactory)new StrategyBasedComWrappers()
                .GetOrCreateObjectForComInstance(pointer, CreateObjectFlags.None);
            Marshal.Release(pointer);
            return factory.IsSupported(language) ? new(factory.CreateSpellChecker(language)) : null;
        }
        catch (COMException) { return null; }
    }

    public IEnumerable<(int Start, int Length, string[] Suggestions)> Check(string text)
    {
        var errors = checker.Check(text);
        var found = new List<(int, int, string[])>();
        while (errors.Next(out var error) == 0 && error is not null)
        {
            var (start, length) = ((int)error.StartIndex(), (int)error.ErrorLength());
            found.Add((start, length, Suggest(text.Substring(start, length))));
        }
        return found;
    }

    private string[] Suggest(string word)
    {
        var list = checker.Suggest(word);
        var found = new List<string>();
        while (found.Count < 3 && list.Next(1, out var text, out var fetched) == 0 && fetched == 1)
        {
            found.Add(Marshal.PtrToStringUni(text)!);
            Marshal.FreeCoTaskMem(text);
        }
        return [.. found];
    }
}
