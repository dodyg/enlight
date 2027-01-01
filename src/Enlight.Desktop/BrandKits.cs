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
        new("Lagoon", new("light", "#0b6e69", "#f3fbfa", "#0f2a29", Spacing: "roomy"), null),
        new("Sunrise", new("light", "#b5431a", "#fff8f1", "#33200f"), null),
        new("Rose", new("light", "#b0305c", "#fff7f9", "#2e1620"), null),
        new("Lavender", new("light", "#6240b5", "#faf8ff", "#231c38", Spacing: "roomy"), null),
        new("Sandstone", new("light", "#855216", "#faf4ea", "#33291c", "serif", "roomy"), null),
        new("Newsprint", new("light", "#8a1c1c", "#fbf9f4", "#1c1a17", "serif", "compact"), null),
        new("Blueprint", new("light", "#1d4ed8", "#eef4ff", "#0f1f3d", "mono"), null),
        new("High contrast", new("light", "#0000cc", "#ffffff", "#000000"), null),
        new("Plum", new("dark", "#e0a8f0", "#1d1522", "#f5eef8"), null),
        new("Midnight", new("dark", "#8ab4ff", "#0f1729", "#e8eefb"), null),
        new("Ember", new("dark", "#ffab70", "#1f1512", "#f9ece4"), null),
        new("Library", new("dark", "#e3c178", "#16211c", "#f1eee2", "serif", "roomy"), null),
        new("Terminal", new("dark", "#5fe08a", "#0d1410", "#d9f2e0", "mono", "compact"), null),
        new("High contrast dark", new("dark", "#ffe600", "#000000", "#ffffff"), null),
    ];

    public BrandKit[] All() => !Directory.Exists(folder) ? []
        : [.. Directory.GetFiles(folder, "*.kit.json").Order(StringComparer.OrdinalIgnoreCase).Select(Read).OfType<BrandKit>()];

    private static BrandKit? Read(string path)
    {
        try
        {
            return JsonSerializer.Deserialize(File.ReadAllBytes(path), BrandJson.Default.BrandKit)
                is { Name: not null, Theme: not null } kit ? kit : null;
        }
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
    /// <summary>Gives the course the kit's look. Its cover, certificate and learner options stay its own.</summary>
    public Edited ApplyBrand(BrandKit kit, string? logoPath)
    {
        var next = kit.Theme with
        {
            Cover = Theme.Cover, CoverAlt = Theme.CoverAlt,
            Certificate = Theme.Certificate, CertificateNote = Theme.CertificateNote, LearnerTools = Theme.LearnerTools,
            Language = Theme.Language, ReportQuestions = Theme.ReportQuestions, HideProgress = Theme.HideProgress,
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

    // The kits on view: light, dark or saved. Null follows the look in use.
    private string? shelf;

    private static bool SameLook(CourseTheme one, CourseTheme other) => one.Preset == other.Preset && one.Font == other.Font
        && one.Spacing == other.Spacing && CourseRules.Colours(one) == CourseRules.Colours(other);

    private void KitRows(List<Blob> column, Desk desk)
    {
        void Apply(BrandKit kit, string? logo) => Do(() =>
        {
            if (desk.ApplyBrand(kit, logo).Problem is { } problem) launcher.Say(problem);
            else
            {
                look = desk.Theme;
                launcher.Say($"“{kit.Name}” applied.");
            }
        });
        var saved = launcher.Brands.All();
        var used = BrandKitStore.Gallery.Concat(saved).FirstOrDefault(kit => SameLook(kit.Theme, desk.Theme));
        column.Add(Heading("Brand kit"));
        column.Add(Hint("A kit fills in the theme, typeface, spacing and colours below in one step. A saved kit brings its logo too."));
        column.Add(new Text(used is null ? "In use: your own look, which matches no kit." : $"In use: {used.Name}.") { FontSize = 13 });
        var open = shelf ?? (used is not null && saved.Contains(used) ? "saved" : desk.Theme.Preset);
        column.Add(Choice("brand kits", open, value => { shelf = value; Rebuild(); },
            ("light", "Light kits"), ("dark", "Dark kits"), ("saved", "Saved kits")));
        if (open != "saved")
            column.Add(Buttons($"gallery-{open}", [.. BrandKitStore.Gallery.Where(kit => kit.Theme.Preset == open)
                .Select(kit => KitCard(kit, $"Use the {kit.Name} look", desk.Theme, () => Apply(kit, null)))]));
        else if (saved.Length == 0)
            column.Add(Hint("No saved kits yet. Adjust the look, then save it as a brand kit at the end of this panel."));
        else
            column.Add(Buttons("saved-kits", [.. saved.Select(kit => (Blob)new Column(
                KitCard(kit, $"Use the {kit.Name} brand kit", desk.Theme, () => Apply(kit, launcher.Brands.LogoPath(kit))),
                new ActionButton("Remove", () => { launcher.Brands.Remove(kit.Name); Rebuild(); }, ButtonVariant.Ghost)
                    { AccessibilityName = $"Remove the {kit.Name} brand kit" }) { Key = kit.Name, Gap = 4 })]));
    }

    private void SaveKitRows(List<Blob> column, Desk desk)
    {
        column.Add(Heading("Save as a brand kit"));
        column.Add(Hint("Keeps this look and logo on this device for other courses. Saving under the name of a saved kit replaces it. Courses already using it stay as they are."));
        column.Add(new TextField(kitName, text => kitName = text, "Name of a new kit")
            { Label = "Brand kit name", AccessibilityName = "Brand kit name", MaxLength = 60 });
        column.Add(Buttons("save-kit", new ActionButton("Save this look", () =>
        {
            var logo = desk.Theme.Logo is { } id && desk.FindAsset(id) is { } held
                ? Path.Combine(desk.Folder, held.RelativePath) : null;
            var problem = launcher.Brands.Save(kitName, desk.Theme, logo);
            launcher.Say(problem ?? "Brand kit saved.");
            if (problem is null) (kitName, shelf) = ("", "saved");
            Rebuild();
        }, ButtonVariant.Outline)));
    }

    /// <summary>A kit drawn as a small lesson in its own colours, typeface and spacing. Pressing it applies the kit.</summary>
    private static Blob KitCard(BrandKit kit, string action, CourseTheme current, Action apply)
    {
        // A saved kit is a file anyone can edit, so a colour that is none falls back to the preset's.
        static string? Valid(string? colour) => colour is not null && CourseRules.IsColour(colour) ? colour : null;
        static Color Paint(string colour)
        {
            var hex = Convert.ToInt32(colour[1..], 16);
            return Color.Rgb((byte)(hex >> 16), (byte)(hex >> 8), (byte)hex);
        }
        var theme = kit.Theme;
        var (background, text, accent) = CourseRules.Colours(theme with
            { Background = Valid(theme.Background), Text = Valid(theme.Text), Accent = Valid(theme.Accent) });
        var used = SameLook(theme, current);
        var font = theme.Font switch { "serif" => "Georgia", "mono" => "Consolas", _ => "Segoe UI" };
        var sample = new Column(
            new Text("Lesson title") { FontFamily = font, FontSize = 15, FontWeight = 700, Color = Paint(text) },
            new Text("Text to read") { FontFamily = font, FontSize = 12, Color = Paint(text) },
            new Column(new Text("Continue")
                { FontFamily = font, FontSize = 11, FontWeight = 600, Color = Paint(CourseRules.OnAccent(accent)) })
                { BackgroundColor = Paint(accent), BorderRadius = 5, Padding = new Edges(4, 9), AlignSelf = AlignSelf.Start })
        {
            Height = 100, Padding = 12, JustifyContent = JustifyContent.Center, BackgroundColor = Paint(background),
            BorderRadius = 7, BorderWidth = 1, BorderColor = LineColor,
            Gap = theme.Spacing switch { "compact" => 3, "roomy" => 11, _ => 7 },
        };
        return new Button(apply, new Column(sample,
            new Text(used ? $"✓ {kit.Name}" : kit.Name) { FontSize = 13, FontWeight = used ? 600 : 400, Color = used ? Blue : Ink })
            { Gap = 6 })
        {
            Key = kit.Name, AccessibilityName = used ? $"{action}, in use" : action, Width = 164, Padding = 6,
            AlignItems = AlignItems.Stretch, BorderRadius = 10, BorderWidth = 2, BorderColor = used ? Blue : LineColor,
            BackgroundColor = White, HoverStyle = new Style { BackgroundColor = Mist },
        };
    }

    private void LearnerRows(List<Blob> column, Desk desk)
    {
        var appearance = Tools.Active(DesktopModules.Appearance);
        if (appearance)
            column.Add(new Checkbox(!look.HideProgress, value => SetLook(look with { HideProgress = !value }),
                "Show the learner's progress"));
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
        LanguageRows(column);
        if (appearance) CoverRows(column, desk);
        if (Tools.Active(DesktopModules.Certificates)) CertificateRows(column);
    }

    private void LanguageRows(List<Blob> column)
    {
        var saved = shown!.Theme.Language;
        column.Add(Heading("Course language", 14));
        column.Add(Hint("The language this course is written in. The player's buttons and messages use it, and published pages are marked with it for screen readers and browsers. Your own text is not translated."));
        column.Add(Choice("course language", CourseLanguage.Primary(saved), v => SetLook(look with { Language = v }),
            [.. CourseLanguage.Spoken.Select(l => (l.Code, l.Name))]));
        column.Add(new TextField(look.Language, text => look = look with { Language = text.Trim() }, "Such as pt-BR or ja")
            { Label = "Language code", AccessibilityName = "Language code", MaxLength = 20, OnSubmit = _ => SetLook(look) });
        column.Add(Buttons("language-code", new ActionButton("Save the language code", () => SetLook(look), ButtonVariant.Outline)));
        if (saved.Length == 0) column.Add(Hint("Not chosen yet. The player uses English."));
        else if (!CourseLanguage.IsSpoken(saved))
            column.Add(new Banner($"The player has no words in “{saved}”, so its buttons stay English. Pages are still marked “{saved}”.", Tone.Info));
    }

    private void CoverRows(List<Blob> column, Desk desk)
    {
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
    }

    private void CertificateRows(List<Blob> column)
    {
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
