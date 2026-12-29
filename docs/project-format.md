# Enlight project format v1

C01 defines the logical records in [Project.cs](../src/Enlight.Contracts/Project.cs). SQLite persistence and archive verification are C03–C05. Keep a working directory named `<name>.enlight` with a UTF-8 `manifest.json`, `project.sqlite` and `assets/originals/`. Read the manifest before opening for writes. Cross-check the database identity and format. No extra required features are supported in v1.

```json
{
  "format": "enlight",
  "formatVersion": 1,
  "minimumReaderVersion": 1,
  "projectId": "624fd93c-a5d5-4ccb-9058-831b14cce3df",
  "requiredFeatures": []
}
```

The course header shares the project UUID. Its signed 64-bit revision starts at zero. Nodes use UUIDs and explicit parent IDs. The header acts as the root. Sibling position in the node list gives visual order. Reading order is a zero-based permutation within each block. Prerequisites, internal links, assessment questions and asset references use IDs, never list offsets.

An example activity inside a component uses base64 for its original UTF-8 JSON payload. The example decodes to an empty object.

```json
{"moduleId":"org.example.acknowledge","schemaVersion":1,"required":true,"trigger":"acknowledge","payload":"e30="}
```

Only the owning module may interpret or migrate the payload. Preserve unknown optional data in these byte fields and in extension values keyed by module, owner and key. Do not add optional data as unrecognized top-level properties. Store original bytes directly in SQLite. ProjectJson uses base64 at JSON boundaries to preserve bytes including whitespace.

The asset catalog records media type, lowercase SHA-256 and a normalized project-relative path such as `assets/originals/<digest>.png`. Reject absolute paths, traversal and links before access. A closed archive contains a consistent database backup, retained originals, manifest, inventory and `modules.lock.json` generated from module pins. Each pin has a module ID, exact version, SHA-256 and enabled flag.

Publisher options occupy a separate collection keyed by publisher ID and preset UUID. Never attach them to course nodes. Keep the lockfile, extension data, upload history, user grants, credentials and learner attempts out of learner-visible data. Missing optional modules remain inert and editable elsewhere. See [domain invariants](domain-invariants.md).

The assessment changes only through the `assessment` edit, which refuses an empty question list, a repeated or non-question ID, a pass mark outside 0–100 and submissions outside 1–5. Undo, redo and return to the last save carry it.

A block may carry `paired`, and a question payload `feedbackCorrect` and `feedbackIncorrect`. Each is written only when used, so a course without them is unchanged. A player from before these fields refuses a document with a `paired` block. An earlier shell opens such a project, ignores the fields and drops them if it rewrites that block or question. No build has been released.

Project settings that are not course content are in the `setting` table, one row per name. `theme` holds the player theme as JSON. They are copied by Save As and travel in archives. A project without the table has the default.
