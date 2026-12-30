using System.Text.Json;
using System.Text.Json.Serialization;
using Enlight.Application;
using Enlight.Contracts;
using Goo;
using Goo.Widgets;

/// <summary>A look to reuse across courses (DESIGN01). The logo travels with it as a file of its own.</summary>
internal sealed record BrandKit(string Name, CourseTheme Theme, string? LogoFile);

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase, WriteIndented = true)]
[JsonSerializable(typeof(BrandKit))]
internal partial class BrandJson : JsonSerializerContext;

internal sealed class BrandKitStore(string folder)
{
    public static readonly BrandKit[] Gallery =
    [
        new("Ocean", new("light", "#0b5f8a", "#f7fbfd", "#10232e"), null),
        new("Forest", new("light", "#2f6b3a", "#fafcf8", "#1b2a1d"), null),
        new("Plum", new("dark", "#e0a8f0", "#1d1522", "#f5eef8"), null),
        new("High contrast", new("light", "#0000cc", "#ffffff", "#000000"), null),
    ];

    public BrandKit[] All() => !Directory.Exists(folder) ? []
        : [.. Directory.GetFiles(folder, "*.kit.json").Order(StringComparer.OrdinalIgnoreCase).Select(Read).OfType<BrandKit>()];

    private static BrandKit? Read(string path)
    {
        try { return JsonSerializer.Deserialize(File.ReadAllBytes(path), BrandJson.Default.BrandKit); }
        catch (Exception error) when (error is IOException or JsonException or UnauthorizedAccessException) { return null; }
    }

    private static string Safe(string name) =>
        string.Concat(name.Select(c => Path.GetInvalidFileNameChars().Contains(c) ? '-' : c));

    /// <summary>Keeps the look under the name, replacing a kit of that name. Null, or why not.</summary>
    public string? Save(string name, CourseTheme theme, string? logo)
    {
        name = name.Trim();
        if (name.Length is 0 or > 60) return "Name the brand kit, in up to 60 characters.";
        try
        {
            Directory.CreateDirectory(folder);
            string? kept = null;
            if (logo is not null)
            {
                kept = Safe(name) + Path.GetExtension(logo);
                File.Copy(logo, Path.Combine(folder, kept), overwrite: true);
            }
            var kit = new BrandKit(name, theme with { Logo = null, Cover = null, CoverAlt = "" }, kept);
            File.WriteAllBytes(Path.Combine(folder, Safe(name) + ".kit.json"),
                JsonSerializer.SerializeToUtf8Bytes(kit, BrandJson.Default.BrandKit));
            return null;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { return $"Not saved: {error.Message}"; }
    }

    public void Remove(string name)
    {
        var path = Path.Combine(folder, Safe(name) + ".kit.json");
        if (File.Exists(path)) File.Delete(path);
    }

    public string? LogoPath(BrandKit kit) => kit.LogoFile is { } file && Path.Combine(folder, Path.GetFileName(file)) is var path
        && File.Exists(path) ? path : null;
}

internal sealed partial class Desk
{
    /// <summary>Gives the course the kit's look. The cover and certificate stay the course's own.</summary>
    public Edited ApplyBrand(BrandKit kit, string? logoPath)
    {
        var next = kit.Theme with
        {
            Cover = Theme.Cover, CoverAlt = Theme.CoverAlt,
            Certificate = Theme.Certificate, CertificateNote = Theme.CertificateNote, LearnerTools = Theme.LearnerTools,
            ReportQuestions = Theme.ReportQuestions,
            Logo = Theme.Logo, LogoAlt = Theme.LogoAlt,
        };
        if (logoPath is not null)
        {
            var stored = Import(logoPath);
            if (stored.Node is not { } asset) return stored;
            next = next with { Logo = asset, LogoAlt = kit.Theme.LogoAlt };
        }
        return SetTheme(next);
    }
}

internal sealed partial class Workspace
{
    private string kitName = "";

    private void BrandRows(List<Blob> column, Desk desk)
    {
        if (!Tools.Active(DesktopModules.Brands)) return;
        column.Add(Heading("Brand kits", 14));
        column.Add(Hint("A kit keeps colours, typeface, spacing and logo, to use on other courses on this device."));
        void Apply(BrandKit kit, string? logo) => Do(() =>
        {
            if (desk.ApplyBrand(kit, logo).Problem is { } problem) launcher.Say(problem);
            else
            {
                look = desk.Theme;
                launcher.Say($"“{kit.Name}” applied.");
            }
        });
        column.Add(Buttons("gallery", [.. BrandKitStore.Gallery.Select(kit => (Blob)new ActionButton(kit.Name,
            () => Apply(kit, null), ButtonVariant.Outline) { AccessibilityName = $"Use the {kit.Name} look", Key = kit.Name })]));
        foreach (var kit in launcher.Brands.All())
            column.Add(Buttons($"kit-{kit.Name}",
                new ActionButton(kit.Name, () => Apply(kit, launcher.Brands.LogoPath(kit)), ButtonVariant.Outline)
                    { AccessibilityName = $"Use the {kit.Name} brand kit" },
                new ActionButton("Remove", () => { launcher.Brands.Remove(kit.Name); Rebuild(); }, ButtonVariant.Ghost)
                    { AccessibilityName = $"Remove the {kit.Name} brand kit" }));
        column.Add(new TextField(kitName, text => kitName = text, "Name of a new kit")
            { Label = "Brand kit name", AccessibilityName = "Brand kit name", MaxLength = 60 });
        column.Add(Buttons("save-kit", new ActionButton("Save this look", () =>
        {
            var logo = desk.Theme.Logo is { } id && desk.FindAsset(id) is { } held
                ? Path.Combine(desk.Folder, held.RelativePath) : null;
            launcher.Say(launcher.Brands.Save(kitName, desk.Theme, logo) ?? "Brand kit saved.");
            kitName = "";
            Rebuild();
        }, ButtonVariant.Outline)));
    }

    private void CoverRows(List<Blob> column, Desk desk)
    {
        if (Tools.Active(DesktopModules.LearnerTools))
            column.Add(new Checkbox(look.LearnerTools, value => SetLook(look with { LearnerTools = value }),
                "Offer search, bookmarks and notes"));
        if (Tools.Active(DesktopModules.Reports))
        {
            column.Add(new Checkbox(look.ReportQuestions, value => SetLook(look with { ReportQuestions = value }),
                "Report each graded answer to the learning system"));
            if (look.ReportQuestions)
                column.Add(Hint("SCORM 1.2 and 2004 receive the question's ID, type, response and result. Not sent: wording, time taken and points. HTML5 sends nothing."));
        }
        column.Add(Heading("Cover", 14));
        column.Add(Hint(look.Cover is null ? "No cover picture." : "A cover is shown above the first lesson."));
        var actions = new List<Blob>
        {
            new ActionButton("Choose a cover", () => Choose("Choose a cover", "png;jpg;jpeg;webp", path => Do(() =>
            {
                var stored = desk.Import(path);
                if (stored.Node is { } asset) SetLook(look with { Cover = asset, CoverAlt = "" });
                else launcher.Say(stored.Problem ?? "");
            })), ButtonVariant.Outline),
        };
        if (look.Cover is not null)
        {
            column.Add(new TextField(look.CoverAlt, text => look = look with { CoverAlt = text }, "What the cover shows")
                { Label = "Cover description", AccessibilityName = "Cover description", MaxLength = 120, OnSubmit = _ => SetLook(look) });
            actions.Add(new ActionButton("Save the cover description", () => SetLook(look), ButtonVariant.Outline));
            actions.Add(new ActionButton("Remove the cover", () => SetLook(look with { Cover = null, CoverAlt = "" }), ButtonVariant.Ghost));
        }
        column.Add(Buttons("cover", [.. actions]));

        if (!Tools.Active(DesktopModules.Certificates)) return;
        column.Add(Heading("Certificate", 14));
        column.Add(new Checkbox(look.Certificate, value => SetLook(look with { Certificate = value }),
            "Offer a printable certificate on completion"));
        if (!look.Certificate) return;
        column.Add(Hint("The learner types their name and prints it. It is not a verified record."));
        column.Add(new TextField(look.CertificateNote, text => look = look with { CertificateNote = text }, "Such as who issues it")
            { Label = "Certificate note", AccessibilityName = "Certificate note", MaxLength = 300, OnSubmit = _ => SetLook(look) });
        column.Add(Buttons("certificate-note", new ActionButton("Save the note", () => SetLook(look), ButtonVariant.Outline)));
    }
}
