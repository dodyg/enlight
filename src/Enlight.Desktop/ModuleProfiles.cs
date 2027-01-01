using System.Text.Json;
using System.Text.Json.Serialization;

/// <summary>One module a profile speaks of. The version only tells whether this device has it.</summary>
/// <param name="On">Whether new courses start with it.</param>
internal sealed record ProfileModule(string Id, string Name, string Version, bool On);

/// <summary>
/// A named set of new-course defaults that can be kept and passed on. It holds no permission, trust, block, key or
/// course lock, so that taking someone's profile never lets anything run.
/// </summary>
internal sealed record ModuleProfile(int SchemaVersion, string Name, ProfileModule[] Modules);

/// <summary>What applying a profile here would do, worked out before anything changes.</summary>
internal sealed record ProfileChange(ProfileModule[] On, ProfileModule[] Off, ProfileModule[] Missing)
{
    public string Describe()
    {
        static string Names(ProfileModule[] list) => string.Join(", ", list.Select(m => m.Name));
        var said = new List<string>();
        if (On.Length > 0) said.Add($"New courses start with: {Names(On)}.");
        if (Off.Length > 0) said.Add($"New courses start without: {Names(Off)}.");
        if (On.Length + Off.Length == 0) said.Add("The new course defaults stay as they are.");
        if (Missing.Length > 0)
            said.Add($"Not on this device: {string.Join(", ", Missing.Select(m => $"{m.Name} {m.Version}"))}. These are skipped.");
        return string.Join(" ", said);
    }
}

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase, WriteIndented = true,
    UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow, AllowDuplicateProperties = false,
    RespectNullableAnnotations = true, RespectRequiredConstructorParameters = true)]
[JsonSerializable(typeof(ModuleProfile))]
internal sealed partial class ProfileJson : JsonSerializerContext;

/// <summary>The profiles kept on this device, one file each.</summary>
internal sealed class ProfileStore(string folder)
{
    private const int MostBytes = 128 * 1024;

    public (string File, ModuleProfile Profile)[] List()
    {
        if (!Directory.Exists(folder)) return [];
        var found = new List<(string, ModuleProfile)>();
        foreach (var file in Directory.EnumerateFiles(folder, "*.json"))
        {
            // A damaged one is left where it is and not offered.
            try { found.Add((file, Read(file))); }
            catch (Exception error) when (error is IOException or InvalidDataException or UnauthorizedAccessException) { }
        }
        return [.. found.OrderBy(p => p.Item2.Name, StringComparer.CurrentCultureIgnoreCase)];
    }

    /// <summary>Keeps a profile, in place of one of the same name.</summary>
    public void Save(ModuleProfile profile)
    {
        Check(profile);
        Directory.CreateDirectory(folder);
        var same = List().FirstOrDefault(p => string.Equals(p.Profile.Name, profile.Name, StringComparison.CurrentCultureIgnoreCase));
        Write(profile, same.File ?? Path.Combine(folder, $"{Guid.NewGuid():N}.json"));
    }

    public void Delete(string file) => File.Delete(file);

    public static void Write(ModuleProfile profile, string file)
    {
        var staged = file + ".tmp";
        File.WriteAllBytes(staged, JsonSerializer.SerializeToUtf8Bytes(profile, ProfileJson.Default.ModuleProfile));
        File.Move(staged, file, overwrite: true);
    }

    /// <summary>A profile from a file someone passed on.</summary>
    public static ModuleProfile Read(string file)
    {
        using var stream = File.OpenRead(file);
        if (stream.Length > MostBytes) throw new InvalidDataException("That file is too large to be a module profile.");
        try
        {
            var profile = JsonSerializer.Deserialize(stream, ProfileJson.Default.ModuleProfile)
                ?? throw new InvalidDataException("That file is empty.");
            Check(profile);
            return profile;
        }
        catch (JsonException error) { throw new InvalidDataException("That file is not a module profile.", error); }
    }

    private static void Check(ModuleProfile profile)
    {
        static bool Plain(string text, int most) => !string.IsNullOrWhiteSpace(text) && text.Length <= most && !text.Any(char.IsControl);
        if (profile.SchemaVersion != 1) throw new InvalidDataException("That profile needs a newer Enlight.");
        if (!Plain(profile.Name, 80)) throw new InvalidDataException("A profile needs a name of up to 80 characters.");
        if (profile.Modules.Length > 500 || profile.Modules.Any(m => m is null || !Plain(m.Id, 200) || !Plain(m.Name, 100) || !Plain(m.Version, 40))
            || profile.Modules.DistinctBy(m => m.Id).Count() != profile.Modules.Length)
            throw new InvalidDataException("That profile lists its modules wrongly.");
    }
}
