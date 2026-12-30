# Enlight desktop architecture

**Design baseline for the [product requirements](requirements.md).** Follow [Larik at 3682178](https://github.com/dodyg/larik/tree/3682178c654e6845ea37c9014ed1756a4a1102b4) for the Windows application, project lifecycle and development workflow. Use a separate browser player for course delivery. The names below describe planned Enlight modules. No Larik binaries or packages have been added to this repository.

## 1. Stack and reuse decisions

Start from Larik's [solution](https://github.com/dodyg/larik/blob/3682178c654e6845ea37c9014ed1756a4a1102b4/Larik.slnx), [SDK](https://github.com/dodyg/larik/blob/3682178c654e6845ea37c9014ed1756a4a1102b4/global.json), [build properties](https://github.com/dodyg/larik/blob/3682178c654e6845ea37c9014ed1756a4a1102b4/Directory.Build.props) and [package versions](https://github.com/dodyg/larik/blob/3682178c654e6845ea37c9014ed1756a4a1102b4/Directory.Packages.props). Keep a local version inventory in Enlight. Recheck the pins against a clean build before adopting them. Do not depend on a sibling checkout or a moving branch.

| Area | Enlight decision | Larik starting point |
| --- | --- | --- |
| Desktop | C# on .NET 11, SDK 11.0.101 with latest patch roll-forward, Windows 11 x64 Native AOT. Keep ARM64 publish configuration available for later qualification. | [Desktop project](https://github.com/dodyg/larik/blob/3682178c654e6845ea37c9014ed1756a4a1102b4/src/Larik.Desktop/Larik.Desktop.csproj) |
| Workspace | Goo 0.34.2 and Goo.Widgets 0.25.0 for shell, commands, tree, editor and dialogs. SkiaSharp 4.151.1 for native drawing and image previews. | [Desktop workspace](https://github.com/dodyg/larik/blob/3682178c654e6845ea37c9014ed1756a4a1102b4/src/Larik.Desktop/Workspace.cs) and [editor](https://github.com/dodyg/larik/tree/3682178c654e6845ea37c9014ed1756a4a1102b4/src/Larik.Editor) |
| Domain | F# for pure decisions, validation and replay. C# records for commands, events and snapshots. Source-generated System.Text.Json serialization. | [Engine](https://github.com/dodyg/larik/blob/3682178c654e6845ea37c9014ed1756a4a1102b4/src/Larik.Core/Engine.fs) and [contracts](https://github.com/dodyg/larik/blob/3682178c654e6845ea37c9014ed1756a4a1102b4/src/Larik.Contracts/LarikJson.cs) |
| Application | C# session per project, serialized writes and R3 1.3.1 for cancellable background work. | [ProjectSession](https://github.com/dodyg/larik/blob/3682178c654e6845ea37c9014ed1756a4a1102b4/src/Larik.Application/ProjectSession.cs) and [LatestWork](https://github.com/dodyg/larik/blob/3682178c654e6845ea37c9014ed1756a4a1102b4/src/Larik.Reactive/LatestWork.cs) |
| Local data | Microsoft.Data.Sqlite 11.0.1, immutable original assets, verified archives and rebuildable LeanCorpus 4.2.2 search index. | [Storage](https://github.com/dodyg/larik/tree/3682178c654e6845ea37c9014ed1756a4a1102b4/src/Larik.Storage), [assets](https://github.com/dodyg/larik/tree/3682178c654e6845ea37c9014ed1756a4a1102b4/src/Larik.Assets) and [search](https://github.com/dodyg/larik/tree/3682178c654e6845ea37c9014ed1756a4a1102b4/src/Larik.Search) |
| Text | Adapt editor buffers, selection and undo. Use Markdig 1.8.0 for Markdown-enabled text fields with an explicit supported subset. Disable raw HTML and automatic external fetches. | [Buffers](https://github.com/dodyg/larik/blob/3682178c654e6845ea37c9014ed1756a4a1102b4/src/Larik.Editor/Buffers.cs) and [Markdown](https://github.com/dodyg/larik/tree/3682178c654e6845ea37c9014ed1756a4a1102b4/src/Larik.Markdown) |
| Extensions | Static registration for bundled modules. Separate Jint 4.18.2 worker for installable JavaScript authoring code. | [Plugin host](https://github.com/dodyg/larik/blob/3682178c654e6845ea37c9014ed1756a4a1102b4/src/Larik.Plugin.Hosting/PluginHost.cs), [sandbox](https://github.com/dodyg/larik/blob/3682178c654e6845ea37c9014ed1756a4a1102b4/src/Larik.Scripting.Hosting/Sandbox.cs) and [worker](https://github.com/dodyg/larik/blob/3682178c654e6845ea37c9014ed1756a4a1102b4/src/Larik.Scripting.Worker/Larik.Scripting.Worker.csproj) |
| Verification and distribution | TUnit, FsCheck, DotNetProve for selected invariants, PowerShell native publish checks and per-user install, update and rollback. | [Tools](https://github.com/dodyg/larik/tree/3682178c654e6845ea37c9014ed1756a4a1102b4/tools), [CI](https://github.com/dodyg/larik/blob/3682178c654e6845ea37c9014ed1756a4a1102b4/.github/workflows/ci.yml) and [installer](https://github.com/dodyg/larik/tree/3682178c654e6845ea37c9014ed1756a4a1102b4/installer) |

### Reuse policy

Port small, independently tested units first. Start with background cancellation, timing, worker containment and build checks. Adapt host registration, application sessions, storage, archive validation, asset handling, editor commands and publishing preflight to Enlight contracts. Record upstream path, commit, local changes and regression tests for each port. Preserve the [MIT notice](https://github.com/dodyg/larik/blob/3682178c654e6845ea37c9014ed1756a4a1102b4/LICENSE) for copied code and check licenses separately for packages, fonts and artwork.

Implement the course schema, player, LMS simulator and publisher adapters in Enlight. Larik's manuscript schema, citation handling, DOCX output, AI connectors, servers and synchronization are outside the first release. An Enlight project has its own format identity and migration history.

## 2. Module boundaries and edit flow

Use an `Enlight.slnx` solution with `src`, `tests`, `tools` and `installer` directories. The following names omit the `Enlight.` prefix.

| Owner | Responsibility and dependency rule |
| --- | --- |
| Contracts | Versioned data shapes and stable IDs. No UI, storage, plugin implementation or publishing references. |
| Core (F#) | Accept or reject commands and apply event batches deterministically. Depends only on Contracts and language libraries. No clock, I/O or plugin execution. |
| Application | Own ProjectSession, undo, recovery boundaries, snapshots and interfaces for persistence. Calls Core. |
| Storage, Assets, Search | Implement application interfaces. Only Storage writes project tables. Search and thumbnails derive from committed revisions. |
| Desktop, Editor, Reactive | Compose services, own view state and temporary buffers, dispatch commands and discard stale results. Keep course rules out of widgets. |
| Plugin.Abstractions, Plugin.Hosting, Scripting.Worker | Define contributions, resolve dependencies, enforce permissions and translate worker messages into host requests. |
| Publishing, Publishers.* | Prepare one learner-visible snapshot. Each publisher maps that snapshot to a target through P10–P11. |
| Player, Preview | Share browser assets and event contracts. Preview supplies simulated services and a narrowly scoped editor bridge. Delivery packages exclude both. |

**Example edit.** An author moves a required quiz. The outline, palette and keyboard shortcut dispatch the same command with the expected revision. Core validates the hierarchy and prerequisites and returns a batch or a rejection. Application commits the batch and current-state tables in one transaction before advancing the session. A failed write leaves the prior revision visible as committed and keeps the edit recoverable. Undo submits a compensating change. R3 cancels outdated validation and preview work. Results tagged with an older revision cannot replace current findings.

The native workspace keeps Larik's keyboard-driven navigation, split panes, command availability messages, searchable help and save indicators. Map its document tree to the course outline. Provide an insert palette at the selected block, a contextual editor in the center and the learner preview beside it, as the [workspace design](../LAYOUT.md) describes. Route typing undo to the active buffer and structural undo to the session. Flush or explicitly resolve pending edits before previewing a release or publishing.

## 3. Project storage and recovery

Adapt [Larik's project format](https://github.com/dodyg/larik/blob/3682178c654e6845ea37c9014ed1756a4a1102b4/larik-project-format.md) and [writer](https://github.com/dodyg/larik/blob/3682178c654e6845ea37c9014ed1756a4a1102b4/src/Larik.Storage/Writer.cs). Keep the logical D05 schema independent of this physical representation.

| Location | Contents |
| --- | --- |
| `Course.enlight/manifest.json` | UTF-8 format ID, format version, minimum reader, project UUID and required features. Cross-check against the database before writing. |
| `Course.enlight/project.sqlite` | Ordered course nodes, versioned UTF-8 component payloads, settings, separate preset and extension tables, exact module resolutions, event journal and checkpoints. Generate the portable module lockfile from these resolutions. |
| `Course.enlight/assets/originals/` | Immutable originals addressed by SHA-256 digest with validated extensions. References use asset IDs. |
| Device-local application data | Indexes, thumbnails, permissions, preview attempts and recovery drafts. Store credentials separately in the OS credential store. |
| `Course.enlight.zip` | Closed source archive with manifest, consistent database backup, lockfile, retained originals and checksum inventory. Keep learner delivery ZIPs separate. |

Acquire a single-writer lock. Stage new assets and record file operations so recovery can finish or discard interrupted work. Retain originals referenced by recoverable history. Distinguish durable autosave from the last explicit Save checkpoint. Restore a verified archive into a fresh directory. Validate paths, expansion limits, inventory, database integrity, module pins and project identity before opening. Unknown required features prevent writes. Preserve opaque optional data. Rebuild indexes after restore.

## 4. Plugin execution and publishing

Larik separates [bundled module contributions](https://github.com/dodyg/larik/blob/3682178c654e6845ea37c9014ed1756a4a1102b4/src/Larik.Plugin.Abstractions/Modules.cs) from [interpreted scripts](https://github.com/dodyg/larik/blob/3682178c654e6845ea37c9014ed1756a4a1102b4/src/Larik.Scripting.Jint/Interpreter.cs). Extend that split to fulfill P01–P11.

- **Bundled modules.** [DesktopModules](../src/Enlight.Desktop/DesktopModules.cs) composes a static registry of [desktop tools](plugin-packages.md#built-in-desktop-modules) with the shared manifest, resolver and plugin host. It activates only enabled, allowed tools on course open and rebuilds that host on changes. The desktop consumes registered commands on the UI thread and passes active publisher contributions to the release coordinator. Course package checks use a separate host and trust decision. Desktop tool pins stay out of learner tracking comparisons. Update executable code through a verified application release. Disabling a bundled module removes its contributions immediately or after a disclosed restart. Do not dynamically load arbitrary managed assemblies into the Native AOT shell.
- **Installed modules.** Discover signed manifests without execution. Support declarative fields, assets and JavaScript hooks through a versioned message protocol. Run hooks in a separate self-contained, non-AOT worker with a Windows AppContainer, job limits, timeouts and no direct project, network or .NET interop access. Broker allowed operations in the host. If containment fails, leave the module inactive.
- **Shared API.** Map both implementations to the same logical SDK. Register contributions atomically, bound queues, isolate failures and disable repeat offenders with a visible reason. Keep project grants separate from device defaults. Never give an exporter raw project access. Provide only learner-visible data and the selected preset. The host validates output paths, sizes and package contents before writing.
- **Learner components.** Use the browser runtime for learner interactions. Third-party components run in isolated sandboxed frames with validated messages, separate from the authoring worker. Only the selected adapter receives LMS or LRS access. Do not ship Jint, editor plugins or .NET with a learner package.

Follow [Larik's publishing plan](https://github.com/dodyg/larik/blob/3682178c654e6845ea37c9014ed1756a4a1102b4/src/Larik.Publishing/Publisher.cs) for preflight and filtering. Construct a deterministic, versioned snapshot once per source revision. Keep review notes, deleted content, history and machine settings out of it. Global content errors block the batch. Target-specific limits block only that output. Package each of the [six publishers](requirements.md#publisher-roadmap) independently.

## 5. Browser player and feasibility checks

Use TypeScript compiled to local JavaScript, HTML and CSS for the shared player. This is an Enlight-specific addition. The editor owns the content model. The player owns learner-session behavior under D07. Generate or validate browser message types against versioned contracts and run shared grading fixtures against preview and delivery.

### F04 and F06 desktop decisions

Use the embedded WebView2 surface inside Goo. The native shell owns the outline and title field. A small C++ bridge attaches the WebView2 controller to the Goo window, escapes edited titles before adding them to the HTML, blocks HTTP and HTTPS activity requests and restores focus on Tab or F6. The preview shows the [shared player](player-contract.md#editor-preview), served from local files. Never expose a general desktop command bridge to learner content.

| Dependency | Development pin and distribution |
| --- | --- |
| Desktop | .NET SDK 11.0.101, win-x64 Native AOT, Goo 0.34.2, Goo.Widgets 0.25.0, R3 1.3.1. Ship SDL3 3.4.22 and the Goo rendering libraries with the executable. The test keyboard adapter targets that SDL event layout. |
| Accessibility | Goo.Accessibility 0.34.2 provides AccessKit C 0.23.0. Include the native DLL and MIT notice. Require the UI Automation probe to see controls in both panes. |
| WebView2 | Microsoft.Web.WebView2 SDK 1.0.4402.50. Link the loader statically into Enlight.Preview.dll and include the SDK notice. Use the installed Evergreen runtime, tested with 159.0.4402.78. For disconnected workstations, provision the runtime from an offline installer before launch. No runtime download from the editor. Validate clean machine provisioning at R03. |
| Worker | Self-contained single-file .NET process with Jint 4.18.2. Keep the executable under scripts, outside the AOT image. Each invocation uses a fresh AppContainer-confined process with a 256 MiB job limit and no child processes. |

The feasibility protocol sends one UTF-8 script over standard input and closes the pipe. Input and string output are each limited to 4,096 UTF-16 code units. Jint allows 10,000 statements, recursion depth 32, a 4,000,000-byte interpreter memory budget and a one-second execution timeout. The host bounds the exchange to ten seconds and kills the job on timeout. The deliberate hang fixture uses 500 ms. The shell stays available if the worker cannot launch. Installed modules use the separate, versioned [broker protocol](plugin-packages.md#worker-protocol-version-1) added by H03; the probe mode stays for the deployment checks.

See [preview observations](../evidence/F04/result.md) and [deployment evidence](../evidence/F06/result.md) for verification scope. These are prototype pins. Shipping qualification remains open.

## 6. Implementation order and evidence

1. **Native shell.** Reproduce the pinned build on Windows x64. Prove Goo input, an accessible inspector, preview and a contained worker in a published build. Record unexpected trim or AOT warnings individually. Do not inherit Larik's warning exceptions without reproducing them.
2. **Durable course.** Implement create, edit, undo, recovery, archive and restore for one page, text, image and quiz. Use FsCheck for replay equivalence and stable IDs. Kill a fault-test process at write boundaries and compare recovered state with the last durable revision.
3. **Extension boundary.** Exercise the same contribution through a built-in and a signed installed plugin. Test restricted opening, denial, rollback, worker timeout, disabled modules and opaque payload preservation.
4. **Delivery.** Publish the induction fixture to both initial SCORM targets. Compare learner behavior and source hashes. Verify offline installation and rollback on a clean machine. Retain redacted results for T01–T19 and the LMS evidence required by Q03.

Use synthetic fixtures. Keep formatting, deterministic builds, nullable checks, warnings as errors and central package management enabled. Separate proof results from runtime and accessibility evidence. A successful build alone cannot establish SCORM conformance.
