# Course domain invariants v1

The [project format](project-format.md) defines serialization. These rules guide C02 command handling and C03 storage. A valid draft may still have publication findings.

1. One root course owns groups and pages. Groups own groups or pages. Pages own articles, articles own blocks and blocks own components. Each component has exactly one activity record. Other nodes have none. All IDs are nonempty and unique. Every parent chain reaches the root.
2. In each block, reading order starts at zero and has no gaps or duplicates. Parent changes preserve IDs. Duplicate a subtree with fresh node IDs, remapping references inside the copied subtree and retaining external references. Shared assets retain their IDs.
3. Reject missing parents, dangling references and prerequisite cycles. Deletion cannot drop references from surviving nodes without explicit repair. Preserve missing module payloads and prevent publishing a referenced but unavailable activity.
4. Every edit names the expected revision. Reject stale or overflowing revisions without side effects. Apply a batch atomically and advance one revision after durable success. Replay uses recorded IDs and ordering. Undo is a compensating batch with a new revision. Returning to the last Save after recovery records the saved nodes and assets as a `revert` operation, which replays and can be undone.
5. Keep completion, grade and success distinct. A graded course has a required assessment with unique question IDs, an inclusive 0–100 threshold and one to five submissions. Practice does not affect the score. Empty drafts can be saved. Publication requires a required activity, a valid question set if graded and reachable prerequisites.
6. Keep publisher options and runtime attempt state separate. Building a course and changing publisher profiles leave course content and revision unchanged. A local trust decision is never portable.
