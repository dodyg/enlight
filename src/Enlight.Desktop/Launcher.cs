// Adapted from Larik's Launcher.cs (MIT, see third-party/Larik/LICENSE). The view is in Workspace.cs.
using System.Text.Json;
using Enlight.Application;
using Enlight.Contracts;
using Enlight.Publishing;
using Enlight.Storage;
using Microsoft.Data.Sqlite;

/// <summary>Creates, opens, imports and closes courses, so that no command line is needed.</summary>
internal sealed class Launcher(string preferences, IPicker picker, ITimers timers, TimeProvider time) : IDisposable
{
    private const string Extension = ".enlight";
    private const string Archive = ".enlight.zip";
    private long? discardOfferedFor;

    public string Name { get; set; } = "Untitled";
    public string Message { get; private set; } = "";
    public Recents Recent { get; } = new(preferences, time);
    public Desk? Desk { get; private set; }
    public CourseCatalog Catalog { get; } = new(preferences, time);

    public LibraryShelf Sources { get; } = new(Path.Combine(preferences, "sources"));
    public LibraryShelf Pins { get; } = new(Path.Combine(preferences, "shared-pins"));
    public TemplateStore Templates { get; } = new(Path.Combine(preferences, "templates"));
    // What was last copied between courses (AUTH05).
    public TemplateStore Clipboard { get; } = new(Path.Combine(preferences, "clipboard"));
    public ProfileStore Profiles { get; } = new(Path.Combine(preferences, "module-profiles"));
    public BrandKitStore Brands { get; } = new(Path.Combine(preferences, "brand-kits"));
    public CourseTemplateStore CourseTemplates { get; } = new(Path.Combine(preferences, "course-templates"));

    public ReleaseDesk Publishing => new(Path.Combine(preferences, "publishing"), time, Modules.Tools.Editions);

    public Task<string?> ChooseFolderAsync(string title) => picker.FolderAsync(title);

    public Task<string?> ChooseSaveAsync(string title, string name) => picker.SaveFileAsync(title, name);

    public Task<string?> ChooseFileAsync(string title, string label, string extensions) =>
        picker.OpenFileAsync(title, label, extensions);

    /// <summary>A release build takes signed packages only.</summary>
    public ModuleDesk Modules { get; } = new(preferences,
#if DEBUG
        releaseBuild: false);
#else
        releaseBuild: true);
#endif
    public event Action? Changed;

    private static bool Usable(string name) =>
        name.Length is > 0 and <= 100 && name.IndexOfAny(Path.GetInvalidFileNameChars()) < 0 && !name.EndsWith('.');

    public Task CreateAsync(Func<string, CourseContent> template) => CreateAsync((folder, name) =>
        Project.Create(folder, template(name), Modules.NewCoursePins()).Dispose());

    public Task CreateAsync(CourseTemplate template) => CreateAsync((folder, name) =>
        CourseTemplates.Create(template, folder, name));

    private async Task CreateAsync(Action<string, string> create)
    {
        var name = Name.Trim();
        if (!Usable(name))
        {
            Say("A course name has to be usable as a folder name.");
            return;
        }

        if (await picker.FolderAsync("Where to keep the course") is not { } parent) return;
        var folder = Path.Combine(parent, name + Extension);
        if (Directory.Exists(folder) || File.Exists(folder))
        {
            Say($"{folder} exists already. Choose another name or open it.");
            return;
        }

        Try("The course could not be created", () =>
        {
            create(folder, name);
            Open(folder);
        });
    }

    public async Task OpenAsync()
    {
        if (await picker.FolderAsync("Choose an .enlight course folder") is { } folder) Open(folder);
    }

    public void Open(string folder)
    {
        // Opening never turns some other folder into a course.
        if (!File.Exists(Path.Combine(folder, "project.sqlite")) || !File.Exists(Path.Combine(folder, "manifest.json")))
        {
            Say("That folder is not an Enlight course.");
            return;
        }

        Desk next;
        try
        {
            next = Desk.Open(folder, timers);
        }
        catch (Exception error) when (Expected(error))
        {
            // A second writer and a course that cannot be replayed or written are still worth reading.
            var reason = error is IOException && (error.HResult & 0xffff) == 32
                ? "Another window has this course open." : error.Message;
            try
            {
                next = Desk.OpenReadOnly(folder, reason);
            }
            catch (Exception second) when (Expected(second))
            {
                Say($"The course could not be opened: {reason} Nothing in it was changed. Import an archive to make a new copy.");
                return;
            }
        }

        Show(next);
    }

    public void OpenRecent(RecentProject project)
    {
        // Looked at only now: a drive that is off can take long to answer.
        if (!Directory.Exists(project.Folder))
            Say($"{project.Name} is not there any more. It may have been moved, or its drive is not connected.");
        else Open(project.Folder);
    }

    /// <summary>Takes a course off the list. The course itself is not touched.</summary>
    public void Forget(RecentProject project)
    {
        Recent.Remove(project.Folder);
        Say("");
    }

    /// <summary>Restores an archive into a new folder. Nothing that exists is written over.</summary>
    public async Task ImportAsync()
    {
        if (await picker.OpenFileAsync("Choose a course archive", "Enlight archive", "zip") is not { } archive
            || await picker.FolderAsync("Where to restore it") is not { } parent) return;
        var name = Path.GetFileName(archive);
        name = name.EndsWith(Archive, StringComparison.OrdinalIgnoreCase)
            ? name[..^Archive.Length] : Path.GetFileNameWithoutExtension(name);
        var folder = Path.Combine(parent, name + Extension);
        Try("Not imported", () =>
        {
            Project.Restore(archive, folder);
            Open(folder);
        });
    }

    public async Task SaveAsAsync()
    {
        if (Desk is not { } desk) return;
        if (await picker.SaveFileAsync("Save the course as", desk.Name + " copy" + Extension) is not { } chosen) return;
        var folder = chosen.EndsWith(Extension, StringComparison.OrdinalIgnoreCase) ? chosen : chosen + Extension;
        Try("Not copied", () =>
        {
            desk.SaveAs(folder);
            Open(folder);
        });
    }

    public async Task ExportAsync()
    {
        if (Desk is not { } desk) return;
        if (await picker.SaveFileAsync("Export a course archive", desk.Name + Archive) is not { } chosen) return;
        var file = chosen.EndsWith(".zip", StringComparison.OrdinalIgnoreCase) ? chosen : chosen + Archive;
        Try("Not exported", () =>
        {
            desk.Export(file);
            Say($"Exported to {file}");
        });
    }

    public async Task ImportProfileAsync()
    {
        if (await picker.OpenFileAsync("Choose a module profile", "Module profile", "json") is not { } file) return;
        Try("Not imported", () =>
        {
            var profile = ProfileStore.Read(file);
            Profiles.Save(profile);
            Say($"Imported {profile.Name}. Nothing changes until you apply it.");
        });
    }

    public async Task ExportProfileAsync(ModuleProfile profile)
    {
        if (await picker.SaveFileAsync("Export the module profile", "module-profile.json") is not { } file) return;
        Try("Not exported", () =>
        {
            ProfileStore.Write(profile, file);
            Say($"Exported to {file}");
        });
    }

    public async Task InstallModuleAsync()
    {
        if (await picker.OpenFileAsync("Choose a module package", "Enlight module", "enlplugin") is not { } file) return;
        Try("Not installed", () =>
        {
            var package = Modules.Store.Install(file, Modules.Policy, Modules.BuiltIn);
            Say($"Installed {package.Manifest.Name} {package.Manifest.Version}. No course uses it until you choose it there.");
        });
    }

    /// <summary>Accepts the packages of one publisher that are signed with the chosen key.</summary>
    public async Task AddPublisherAsync(string publisher)
    {
        publisher = publisher.Trim();
        if (publisher.Length == 0)
        {
            Say("Enter the publisher name as its packages state it.");
            return;
        }

        if (await picker.OpenFileAsync("Choose the publisher's public key", "PEM public key", "pem") is not { } file) return;
        Try("Key not added", () =>
        {
            var pem = File.ReadAllText(file);
            using (var key = System.Security.Cryptography.ECDsa.Create())
                key.ImportFromPem(pem);
            // A private key has no business on an author's device.
            if (pem.Contains("PRIVATE KEY", StringComparison.Ordinal))
                throw new InvalidDataException("That file holds a private key. Ask the publisher for the public one.");
            Modules.Device.TrustPublisher(new(publisher, pem));
            Say($"Packages of {publisher} signed with this key can now be installed.");
        });
    }

    /// <summary>
    /// True when the course may be left. An edit that cannot be written keeps it open once; asking again
    /// discards that edit. Everything written before stays.
    /// </summary>
    public bool MayLeave()
    {
        if (Desk is not { } desk || desk.Flush() || discardOfferedFor == desk.DraftVersion) return true;
        discardOfferedFor = desk.DraftVersion;
        Say("The last edit is not saved. Use Save As to keep it, or close again to discard it.");
        return false;
    }

    public void Close()
    {
        if (!MayLeave()) return;
        Desk?.Dispose();
        Modules.Tools.Dispose();
        Desk = null;
        discardOfferedFor = null;
        Say("");
    }

    private void Show(Desk next)
    {
        // The new course is already open, so a failure to open it never closes the current one.
        Desk?.Dispose();
        Desk = next;
        discardOfferedFor = null;
        Recent.Add(next.Folder);
        Catalog.Remember(next.Folder, next.Course);
        try { Modules.Refresh(next); }
        catch (Exception error) when (Expected(error))
        {
            Modules.Tools.Dispose();
            Say($"Optional tools unavailable: {error.Message}");
            return;
        }
        Say(next.ReadOnly ? $"Opened read-only: {next.Reason}" : "");
    }

    /// <summary>A failed action says so; it never ends the window.</summary>
    private void Try(string failed, Action action)
    {
        try { action(); }
        catch (Exception error) when (Expected(error)) { Say($"{failed}: {error.Message}"); }
    }

    private static bool Expected(Exception error) => error is IOException or UnauthorizedAccessException
        or InvalidDataException or SqliteException or JsonException or FormatException or InvalidOperationException
        or ArgumentException or System.Security.Cryptography.CryptographicException;

    public void Say(string message)
    {
        Message = message;
        Changed?.Invoke();
    }

    public void Dispose()
    {
        Modules.Tools.Dispose();
        Desk?.Dispose();
    }
}
