using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Enlight.Contracts;

namespace Enlight.Plugin.Hosting;

/// <summary>What the author of this device decided about modules. It is never part of a project.</summary>
/// <param name="Trusted">One hash for each course that may run its modules, see <see cref="DeviceModules"/>.</param>
public sealed record DeviceRules(
    string[] Denied, TrustedPublisher[] Publishers, bool DeveloperMode, string[] Trusted)
{
    public static DeviceRules None { get; } = new([], [], false, []);

    /// <summary>Creation preferences only. Unlike device denials these never override a course.</summary>
    public string[] OffForNewCourses { get; init => field = value ?? []; } = [];

    /// <summary>What modules may ask the host for. Each belongs to one project and one package content.</summary>
    public PermissionGrant[] Grants { get; init => field = value ?? []; } = [];
}

/// <param name="Digest">Of the package, so that changed code has to be approved again.</param>
public sealed record PermissionGrant(Guid ProjectId, string Digest, string Permission);

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase, WriteIndented = true,
    UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow, AllowDuplicateProperties = false,
    RespectNullableAnnotations = true, RespectRequiredConstructorParameters = true)]
[JsonSerializable(typeof(DeviceRules))]
internal sealed partial class DeviceJson : JsonSerializerContext;

/// <summary>
/// The rules of this device in one file. A course is trusted for its folder, its identity and what it
/// locks, so that an archive, a copy or a changed lock has to be trusted again. A damaged file is an
/// error, never an empty rule set, which would forget what is denied.
/// </summary>
public sealed class DeviceModules(string file)
{
    private readonly Lock gate = new();

    /// <exception cref="InvalidDataException">The file is there and cannot be understood.</exception>
    public DeviceRules Rules
    {
        get
        {
            try
            {
                return !File.Exists(file) ? DeviceRules.None
                    : JsonSerializer.Deserialize(File.ReadAllBytes(file), DeviceJson.Default.DeviceRules)
                        ?? throw new InvalidDataException("The module settings of this device are empty.");
            }
            catch (JsonException error)
            {
                throw new InvalidDataException("The module settings of this device are damaged.", error);
            }
        }
    }

    public void Deny(string moduleId) => Change(r => r with { Denied = [.. r.Denied.Append(moduleId).Distinct()] });

    public void Allow(string moduleId) => Change(r => r with { Denied = [.. r.Denied.Where(id => id != moduleId)] });

    public void SetNewCourseDefault(string moduleId, bool enabled) => Change(r => r with
    {
        OffForNewCourses = enabled ? [.. r.OffForNewCourses.Where(id => id != moduleId)]
            : [.. r.OffForNewCourses.Append(moduleId).Distinct()]
    });

    /// <summary>Sets several defaults at once. Modules not named keep theirs.</summary>
    public void SetNewCourseDefaults(IReadOnlyCollection<string> on, IReadOnlyCollection<string> off) => Change(r => r with
    {
        OffForNewCourses = [.. r.OffForNewCourses.Where(id => !on.Contains(id) && !off.Contains(id)), .. off]
    });

    public void ResetNewCourseDefaults() => Change(r => r with { OffForNewCourses = [] });

    public void TrustPublisher(TrustedPublisher key) =>
        Change(r => r with { Publishers = [.. r.Publishers.Append(key).Distinct()] });

    public void RemovePublisher(TrustedPublisher key) =>
        Change(r => r with { Publishers = [.. r.Publishers.Where(k => k != key)] });

    public void SetDeveloperMode(bool on) => Change(r => r with { DeveloperMode = on });

    public void Trust(string folder, Guid projectId, IEnumerable<ModulePin> pins)
    {
        var course = Course(folder, projectId, pins);
        Change(r => r with { Trusted = [.. r.Trusted.Append(course).Distinct()] });
    }

    public void Distrust(string folder, Guid projectId, IEnumerable<ModulePin> pins)
    {
        var course = Course(folder, projectId, pins);
        Change(r => r with { Trusted = [.. r.Trusted.Where(t => t != course)] });
    }

    public bool IsTrusted(string folder, Guid projectId, IEnumerable<ModulePin> pins) =>
        Rules.Trusted.Contains(Course(folder, projectId, pins));

    public void Approve(Guid projectId, string digest, string permission) =>
        Change(r => r with { Grants = [.. r.Grants.Append(new(projectId, digest, permission)).Distinct()] });

    public void Revoke(Guid projectId, string digest, string permission) =>
        Change(r => r with { Grants = [.. r.Grants.Where(g => g != new PermissionGrant(projectId, digest, permission))] });

    public bool Approved(Guid projectId, string digest, string permission) =>
        Rules.Grants.Contains(new(projectId, digest, permission));

    internal static string Course(string folder, Guid projectId, IEnumerable<ModulePin> pins)
    {
        // Windows paths do not differ by case.
        var text = new StringBuilder()
            .AppendLine(Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder)).ToUpperInvariant())
            .AppendLine(projectId.ToString("D"));
        foreach (var pin in pins.Where(p => p.Enabled).OrderBy(p => p.ModuleId, StringComparer.Ordinal))
        {
            text.AppendLine($"{pin.ModuleId} {pin.Version} {pin.Sha256}");
        }

        return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text.ToString())));
    }

    // Read again before each change, as another window may have written since.
    private void Change(Func<DeviceRules, DeviceRules> change)
    {
        lock (gate)
        {
            var next = change(Rules);
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(file))!);
            var temporary = $"{file}.{Guid.NewGuid():N}.tmp";
            File.WriteAllBytes(temporary, JsonSerializer.SerializeToUtf8Bytes(next, DeviceJson.Default.DeviceRules));
            File.Move(temporary, file, overwrite: true);
        }
    }
}
