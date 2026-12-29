using System.Text.Json.Serialization;

namespace Enlight.Contracts;

// Duplicate IDs are allocated by the caller and recorded, so replay never needs randomness.
[JsonPolymorphic(TypeDiscriminatorPropertyName = "op")]
[JsonDerivedType(typeof(InsertNode), "insert")]
[JsonDerivedType(typeof(EditNode), "edit")]
[JsonDerivedType(typeof(MoveNode), "move")]
[JsonDerivedType(typeof(DuplicateNode), "duplicate")]
[JsonDerivedType(typeof(DeleteNode), "delete")]
[JsonDerivedType(typeof(PutAsset), "asset-put")]
[JsonDerivedType(typeof(RemoveAsset), "asset-remove")]
[JsonDerivedType(typeof(RevertContent), "revert")]
[JsonDerivedType(typeof(SetAssessment), "assessment")]
public abstract record NodeEdit;
public sealed record PutAsset(Asset Asset) : NodeEdit;
// Null makes the course ungraded.
public sealed record SetAssessment(Assessment? Assessment) : NodeEdit;
public sealed record RemoveAsset(Guid Id) : NodeEdit;
public sealed record InsertNode(CourseNode Node, int Position) : NodeEdit;
public sealed record EditNode(CourseNode Node) : NodeEdit;
public sealed record MoveNode(Guid Id, Guid ParentId, int Position) : NodeEdit;
public sealed record DuplicateNode(Guid Id, Dictionary<Guid, Guid> Ids) : NodeEdit;
public sealed record DeleteNode(Guid Id) : NodeEdit;
// Recovery returns to a saved checkpoint as an ordinary, undoable revision. The content is recorded
// so that replay never depends on a checkpoint that a later Save overwrites.
public sealed record RevertContent(CourseNode[] Nodes, Asset[] Assets) : NodeEdit;

public sealed record EditBatch(Guid ProjectId, long ExpectedRevision, NodeEdit[] Changes);
public enum Rejection { None, WrongProject, StaleRevision, InvalidEdit, InvalidTree, EmptyHistory }
public sealed record Decision(CourseContent State, Rejection Rejection);

[JsonSerializable(typeof(EditBatch))]
public partial class EditJson : JsonSerializerContext;
