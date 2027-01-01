using System.Text.Json.Serialization;
using Enlight.Contracts;
using Enlight.Plugin.Abstractions;

namespace Enlight.Publishing;

/// <param name="Name">The ZIP beside the report.</param>
public sealed record PackageFile(string Name, long Size, string Sha256);

/// <summary>
/// The record of one build (A08). It stands beside the package and is never in it. It names the preset and
/// does not repeat its options.
/// </summary>
/// <param name="Package">Null when nothing was built.</param>
public sealed record PublishReport(
    Guid CourseId, long Revision, string SourceSha256, string PublisherId, string PublisherVersion,
    string TargetSpecification, Guid PresetId, int PresetSchemaVersion, ModulePin[] Modules,
    Comparison Comparison, Finding[] Findings, PackageFile? Package, DateTimeOffset BuiltUtc)
{
    public long? SizeLimitBytes { get; init; }
    public Change[] Changes { get; init; } = [];
    public string[] StagingChecklist { get; init; } = [];
}

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    UseStringEnumConverter = true, WriteIndented = true)]
[JsonSerializable(typeof(PublishReport))]
public partial class ReportJson : JsonSerializerContext;
