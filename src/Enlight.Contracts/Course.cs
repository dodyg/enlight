using System.Text.Json.Serialization;

namespace Enlight.Contracts;

public sealed record RenameCourse(long ExpectedRevision, string Title);
public sealed record Course(Guid Id, long Revision, string Title);

[JsonSerializable(typeof(RenameCourse))]
[JsonSerializable(typeof(Course))]
public partial class CourseJson : JsonSerializerContext;
