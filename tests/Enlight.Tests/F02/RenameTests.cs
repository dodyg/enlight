using Enlight.Contracts;
using Enlight.Core;
using System.Text.Json;

namespace Enlight.Tests.F02;

public class RenameTests
{
    [Test]
    public async Task Stale_command_preserves_course()
    {
        var before = new Course(Guid.NewGuid(), 5, "Lesson");
        var type = CourseJson.Default.RenameCourse;
        var command = new RenameCourse(5, "Éclairage");
        var copy = JsonSerializer.Deserialize(JsonSerializer.Serialize(command, type), type)!;
        var after = Engine.Rename(before, copy);
        await Assert.That(after).IsEqualTo(new Course(before.Id, 6, command.Title));
        await Assert.That(Engine.Rename(after, copy)).IsEqualTo(after);
    }
}
