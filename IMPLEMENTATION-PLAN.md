# Enlight implementation plan

**Status · F01–F06, C01–C05, H01–H03, L01–L03 and B01–B04 complete.** C06 awaits a disconnected two-machine handoff. Release is blocked until **R04** passes.

Read the [product requirements](docs/requirements.md), [architecture](docs/architecture.md) and [Larik reuse inventory](docs/larik-reuse.md). This plan follows [Larik's implementation plan](https://github.com/dodyg/larik/blob/3682178c654e6845ea37c9014ed1756a4a1102b4/IMPLEMENTATION-PLAN.md) with explicit dependencies, failing examples, independent checks and a handoff. Enlight requirements control scope. Task IDs here are distinct from requirement IDs.

## Delivery milestones

| Gate | Demonstration | What it establishes |
| --- | --- | --- |
| F06 | A native Windows x64 shell previews a local activity and survives an unavailable worker. | The selected stack can support the editor. |
| C06 | Edit a lesson, interrupt a save, recover and restore the archived course on another machine. | Work survives interruption and transfer. |
| U05 | Create Warehouse induction with all publishers disabled. | Authoring and learner behavior are independent of delivery. |
| B06 | Build both SCORM editions from one revision, then change only a target preset. | Each adapter produces its own reproducible result. |
| R04 | Verify the finished build against the full suite, including real LMS targets. | Release evidence is complete for the supported configuration. |

## Execution contract

- Work through each dependency chain in order. A task may start when every ID in parentheses has passed. Independent branches may proceed after their shared prerequisites. For failures, keep the box open, record the smallest reproducer and recheck the repaired behavior and directly affected consumers.
- During development, run the smallest check that exercises the changed behavior. Use an existing test, a focused synthetic example or a short manual check. Add a regression case for a bug or risky boundary. Defer exhaustive acceptance coverage to release qualification.
- Module names resolve under `src/Enlight.*`. Keep the browser project in `src/Enlight.Player`. Follow the [reuse rules](docs/larik-reuse.md#porting-rules) before copying code. Record any change to a port classification and its reason.
- During development, record the task ID, focused check, result and any deferred checks in the handoff. Save detailed evidence under `evidence/<ID>/result.md` for release qualification or a failure that needs reproduction. Include revision, environment, fixture, commands, expected and observed results, counts and remaining gaps. Keep private data and credentials out of Git.
- Check off each task when its deliverable and relevant checks pass. Update the [handoff](#handoff) at the end of the session. A task checkmark records development progress. Only R04 establishes full release coverage.

### Test scope by phase

| Phase | Run while developing |
| --- | --- |
| F · Feasibility | Probe the tool, native feature or worker boundary under investigation. Use tiny synthetic reports to test the runner. |
| C · Course data | Run affected schema, command, replay or persistence tests. Exercise the relevant recovery path on writer changes. |
| H · Plugins | Check the affected contribution, permissions, lifecycle or isolation boundary. |
| L · Player | Run the relevant browser fixture for the changed event, interaction or resume behavior. |
| U · Workspace | Smoke-test the edited workflow, including affected keyboard and focus behavior. |
| B · Publishing | Test the changed adapter and inspect its output. Use both editions for shared publishing changes and the B06 integration check. |
| R · Release | Once feature development is complete, run qualification by area in R01–R03 and the full suite on the finished candidate in R04. |

Apply the same scope locally and in CI. Build only affected projects and restore when dependencies change or are missing. Run native publish when the task depends on the packaged executable. For documentation edits, check the affected text and links. Keep the full release job off the ordinary edit and pull-request path.

## F · Feasibility and tooling

- [x] **F01** (start) Inventory the checkout and runner with `git status --short --branch`, `dotnet --info`, `dotnet --list-sdks` and `Get-Command cl.exe,link.exe` in a Windows native tools shell. Record OS, Windows SDK, compiler, x64 hardware, Goo, WebView2, JS build tools, browser and offline runtime availability. Verify Larik's pinned commit and package licenses. Identify staging LMS owners, supported editions, upload limits and signing authority. Record unknowns and their owning gates. Missing staging access blocks R02, not local development.
- [x] **F02** (F01) Create `Enlight.slnx`, central package pins, SDK config, Contracts, Core, Desktop and tests. Add scoped CI builds and a separate native publish job. Round-trip one source-generated command through C#, F# and a disposable in-memory state. Reject a stale revision. Launch the published shell on x64 and capture size and diagnostics.
- [x] **F03** (F02) Provide task selection and explicit full mode. Set up TUnit, FsCheck, DotNetProve, `tests/required-checks.json`, report scripts and a locked TypeScript build. Demonstrate a failing test, reproducible property seed and rejected false proof. Verify the gate rejects missing, renamed and skipped results. Restore passing fixtures. Record the actual runner commands below.
- [x] **F04** (F03) Port Reactive scheduling, timers and their interfaces. Prototype two Goo panes, keyboard selection and a local HTML activity hosted in WebView2. Test two DPI scales, focus return, screen reader navigation, queued cancellation, disposal and offline launch from the native build. If embedding fails, prototype the architecture's separate preview and document any remaining A02 gaps.
- [x] **F05** (F03) Adapt Scripting.Worker and AppContainer launch with Enlight-specific identity. Run one bounded Jint message exchange in the packaged worker. Force denial of file and network access, timeout, worker exit and failed containment. Confirm no unrestricted fallback and continued shell operation.
- [x] **F06** (F04, F05) Combine both probes in a clean per-user deployment. Record the chosen preview host, runtime distribution, worker protocol limits and approved dependency versions in the architecture. Verify keyboard editing, preview and recovery after a worker failure. Block dependent UI work if a required interaction lacks a viable implementation.

### Focused development and release commands

Run `./tools/Invoke-Checks.ps1 -Task F02` for the command probe or `./tools/Invoke-Checks.ps1 -Task F03` for the tooling fixture. Use `./tools/Test-ReportGate.ps1` after the F03 fixture. Select only the requested checks and their build dependencies. Report the selection and fail on an unknown task, empty selection or failed check. Do not require unrelated reports.

Reserve the following sequence for the finished release candidate. Run from the repository root in PowerShell and stop on a nonzero exit.

~~~powershell
dotnet tool restore
dotnet restore Enlight.slnx
dotnet build Enlight.slnx -c Release --no-restore
./tools/Invoke-Checks.ps1 -Full
./tools/Test-ReportGate.ps1 -Scope release
./tools/Publish-Native.ps1 -Rid win-x64
~~~

Full mode runs the complete registered .NET, proof and browser suites and validates their reports. Keep the worker separate from the native shell. Missing, skipped, timed-out or undecided required results block release.

## C · Durable offline course

- [x] **C01** (F03) Freeze the first schema and examples in `docs/project-format.md` and `docs/domain-invariants.md`. Define project and revision IDs, hierarchy, reading order, activity data, component versions, relative assets, extension namespaces, lockfile and separate presets. Round-trip unknown optional data byte-for-byte. Reject an incompatible required feature without writing.
- [x] **C02** (C01) Implement Contracts, Core and Application/ProjectSession. Decide, apply and replay create, edit, move, duplicate, delete and undo batches. Remap internal references, preserve external IDs and reject cycles, illegal parents and stale revisions. Use FsCheck for replay equivalence, no partial rejection and stable ordering. Prove one bounded revision invariant.
- [x] **C03** (C02) Implement Storage schema, manifest checks, single writer, append journal, current tables, checkpoint replay and save coordination. Advance committed state only after transaction success. Test competing writers, failed commit, disk full, timed 15-second recovery and preservation of the manual save. Provide Save As for a failed destination.
- [x] **C04** (C03) Implement Assets import, usage tracking, content-addressed originals, replacement and file intents. Add rebuildable LeanCorpus indexing. Kill the fault host before and after file promotion and database commit. Verify every referenced original, deduplication, safe removal and index rebuild without changing course content.
- [x] **C05** (C04) Add archive creation, migration on a backup, verified restore, Save As and lockfile reconciliation. Reject corrupt, oversized, escaping, duplicate and case-colliding entries. Restore into a fresh directory without local trust or credentials. Demonstrate cancellation and rollback after a failed migration.
- [ ] **C06** (C05, F06) Connect the shell to the session. Provide New, Recent, Open, Save, Save As and archive transfer. On two offline installations, edit a lesson and quiz fixture, interrupt saves, recover and compare canonical content and media digests. Exercise read-only recovery. Run the storage parts of T01, T02 and T18.

## H · Plugin host and extensibility

- [x] **H01** (C01, F06) Define Plugin.Abstractions, manifest schemas and a static bundled registry. Support commands, help, fields, validators, activities, themes, navigation and publishers. Check API ranges and namespace collisions before activation. A failed registration must leave no contributed command.
- [x] **H02** (H01, C05) Implement offline package discovery, signature and checksum verification, project lock resolution, device denial, safe mode and restricted opening. Reject cycles and conflicts with a dependency trace. Load two projects pinned to different versions. Inspect an untrusted archive with zero module executions.
- [x] **H03** (H02, F05) Connect worker proxies to the same contribution API. Broker scoped requests, grant changes and timeouts. Register lazy triggers and isolate listeners. Verify an unopened required validator still runs on publish using a fixture. Reject unapproved permissions, oversized messages and unsigned release code.
- [ ] **H04** (H03, C06) Build the module manager, SDK, sample activity, validator and local test host. Exercise install, disable cascade, re-enable, version upgrade, cancel, rollback and uninstall. Save around missing-plugin placeholders and restore exact payloads. Verify bundled and installed contributions behave alike. Check the affected plugin path now and reserve complete integrated scenarios for R04.

## L · Shared browser player

- [x] **L01** (C02, F04) Define `docs/player-contract.md` and shared JSON fixtures for immutable learner data, versioned events, session state, bookmarks and messages. Test schema compatibility from C# and TypeScript. Exclude source history, review threads, local paths, credentials and presets from the learner projection.
- [x] **L02** (L01, H01) Implement responsive navigation, theme, text, media, accordion and question renderers. Support required triggers, practice, exact-response grading, retry and resume. Check 3/5 then 4/5 at 80%, an early quiz pass with outstanding activities, an ungraded course, a fresh attempt and retries preserving the best score.
- [x] **L03** (L02, H03) Host the shared player in preview with isolated third-party frames and a validated message bridge. Reject unknown senders and stale revisions. Provide adjustable widths, reset and local suspend/resume. Verify editor-only messages are absent from a delivery bundle and browser components cannot obtain host handles or direct LMS access.

## U · Authoring workspace

- [ ] **U01** (C06, H01) Build outline, canvas, inspector, command palette and resizable panes. Add keyboard actions equivalent to drag-and-drop. Implement pending edits, typing undo and structural undo. Move and restore a selected block across pages without losing focus or references.
- [ ] **U02** (U01, L02, C04) Deliver blank and starter courses, searchable insert, formatted text, images, captions, transcripts, alt text and media library. Add independent block templates. Insert twice offline, remap internal links, cancel a missing dependency and verify original media remain available after deleting the source.
- [ ] **U03** (U02, L03) Add navigation rules, progress, branding, practice and graded question editors. Show threshold, attempt limits, required triggers and expected results. Block unreachable activities, circular prerequisites, invalid answer keys and empty quizzes. Verify theme changes preserve the current preview attempt.
- [ ] **U04** (U03, H04) Add reading-order and focus overlays, jump-to-source diagnostics and manual accessibility checks. Compare actual keyboard and screen reader behavior at 360, 768 and 1280 px. Correct an unlabeled plugin control and verify the finding disappears.
- [ ] **U05** (U04) Create Warehouse induction from scratch offline. Disable all publishers, reopen, edit, preview, suspend, resume and retry. Compare the resulting source and expected learner events with the shared fixture. Spot-check template insertion and focus in this workflow.

## B · Independent publishing plugins

- [x] **B01** (L01, H03, C05) Implement Publishing/Snapshot and Publisher SDK. Freeze one revision, include only reachable learner assets and run mandatory validators. Seed private notes and unused files with markers and prove they never reach the publisher. Compare source hashes before and after publishing.
- [x] **B02** (B01, L03) Build the deterministic ZIP writer, local schema validator, separate output staging, capability comparison and publish reports. Check fixed metadata, sorted entries, relative paths and retained previous outputs on cancellation. Test a batch in which one profile fails and another completes.
- [x] **B03** (B02) Implement Publishers.Scorm12 and its simulated API. Generate a root manifest and single SCO. Cover discovery, initialize, read, write, commit, finish, combined status, score, time, suspend and resume. Exercise the 4,096-character limit and one over. Detect rejected writes without showing a successful save.
- [x] **B04** (B02) Implement Publishers.Scorm2004Fourth and its simulator independently. Verify edition schemas, separate completion and success, scaled score, duration, suspend and termination. Exercise 64,000 characters and one over. Show that disabling 1.2 does not affect this build.
- [ ] **B05** (B03, B04, U03) Deliver the publish wizard, generic and native Moodle presets, upload checks, redacted simulator logs, deployment baseline selection and change reports. Simulate missing APIs, ambiguous reads, bad resume state, review mode and interrupted exit. Compare a text correction with removal of a bookmarked activity.
- [ ] **B06** (B05, U05) Smoke-test one saved induction course through both publishers and simulators. Compare source hashes, inspect both ZIPs and verify a representative graded outcome. Disable one adapter and confirm the other still builds. Leave the complete T01–T19 matrix for R04.

## R · Qualification and public release

- [ ] **R01** (B06) Run the Q01 browser and assistive technology matrix, keyboard-only authoring, 200% zoom, reduced motion and Q02 benchmark. Use 20 runs on the specified 100-page, 500-component, 500 MB corpus. Report raw samples and p95 against 5 s open, 200 ms edit and 3 s warm preview. Fix regressions and repeat.
- [ ] **R02** (B06) Exercise both editions in SCORM Cloud and a named supporting staging LMS per edition using synthetic learners and approved test environments. Repeat T05–T08 and T14. Record package hashes, LMS versions, launch traces, saved grades, resume and termination. Run applicable conformance utilities, document gaps and reconcile any player overrides. No simulator-only sign-off.
- [ ] **R03** (B06) Adapt installer, release manifest, update and uninstall scripts. Install per user on clean Windows 11 x64 offline, test worker and preview deployment, update, interrupt and roll back. Verify user projects and a separate Larik installation survive. Check licenses, release signing, native warning inventory and absence of test dependencies.
- [ ] **R04** (R01, R02, R03) Freeze the finished candidate. Run the full automated suite and verify every condition of T01–T19 against the shipping build. Include real LMS, accessibility, benchmark and installer results from R01–R03 where the tested artifacts match. Complete missing cases and repeat invalidated checks. Match package and installer hashes and record unresolved defects by edition. Release requires all first-release requirements and evidence to pass. Distribution is a separate action.

## Later releases

Each branch starts after R04. Use focused checks during development and run full regression when the next release candidate is complete. For every publisher rerun T15–T16 plus its [specific release test](docs/requirements.md#additional-publisher-release-tests).

- [ ] **X01** (R04) SCORM 2004 3rd Edition. Add independent schemas, settings and launch checks. Disable 4th Edition, reject a mismatched manifest and rerun T05–T08 on a compatible target.
- [ ] **X02** (R04) Standalone HTML5. Build a self-contained static site and verify local hosting, no tracking requests, media and results when storage is unavailable.
- [ ] **X03** (R04) xAPI. Pin the supported specification, host launch contract and LRS fixtures. Test temporary authorization, stable statement IDs and interrupted retries without duplicate records.
- [ ] **X04** (R04) cmi5. Implement course structure, AU launch, authorization, session sequencing and satisfaction in a compatible LMS. Share tested statement utilities where useful. Do not require the xAPI publisher to be enabled.
- [ ] **Y01** (R04) M01 module profiles. Import a profile with missing dependencies and verify no changed grants or project pins after cancellation.
- [ ] **Y02** (R04) M02 question banks. Validate topic supply, preserve draws through suspend and retries and recompute state budgets.
- [ ] **Y03** (R04) M03 question reporting. Verify opt-in interaction mapping, repeated submissions and fallback to aggregate results.
- [ ] **Y04** (R04) M04 offline review. Merge reviewer files twice and handle moved and deleted targets without leaks into delivery.
- [ ] **Y05** (R04) M05 branching practice. Validate paths, keyboard editing and independent completion via either ending after resume.
- [ ] **Y06** (R04) M06 translation. Round-trip XLIFF, stale segments and localized media. Verify per-locale identities and unchanged answer keys.

## Verification index

Each owner supplies fixtures or observations for its scenarios. These rows define release coverage. R04 verifies every row. Requirement IDs below link the implementation work to the full [requirements](docs/requirements.md), including checks that span several tasks.

| Scenario | Primary owner | Evidence to retain |
| --- | --- | --- |
| T01 | B06 | Offline source transfer, asset hashes and both packages |
| T02 | C06 | Recovery, disk failure and failed migration results |
| T03 | B06 | Module removal, exact restoration and independent target |
| T04 | B06 | Plugin fault cases and deterministic rebuild |
| T05 | R02 | Import and launch results for each edition and system |
| T06 | R02 | Every outcome, both submission grades and LMS records |
| T07 | R02 | Two-session trace, review and fresh attempt |
| T08 | R02 | Local boundary fixtures, fault logs and live persistence |
| T09 | R01 | Assistive technology observations and benchmark samples |
| T10 | U05 | Independent templates, links and canceled insertion |
| T11 | U05 | Overlay comparison and repaired control |
| T12 | H04 | Restricted session and activation trace |
| T13 | B05 | Unsupported edition and exact size threshold |
| T14 | R02 | Baseline comparison and update rehearsal |
| T15 | B06 | No-publisher workflow and recovered preset |
| T16 | B06 | Immutable source, equivalent outcomes and isolated failure |
| T17 | R03 | Installed shell focus, scale and preview equivalence |
| T18 | B06 | Transaction fault matrix and stale-result suppression |
| T19 | B06 | Worker containment, contribution parity and ZIP inspection |

| Requirements | Implementation tasks |
| --- | --- |
| A01–A05 | C06, U01–U03, L02 |
| A06–A10 | L02–L03, U03, B02–B06 |
| A11–A12 | U02, U04–U05 |
| D01–D04 | C01–C06, R03 |
| D05–D07 | C01–C02, L01–L03, B01, B06 |
| P01–P05 | H01–H04, U04, B06 |
| P06–P09 | F05, H02–H04, L03, B06 |
| P10–P11 | B01–B06 |
| S01–S06 | B02–B06, R02 |
| S07–S08 | B05, R02 |
| Q01–Q04 | F01–F06, R01–R04 |

## Handoff

- **U01 / H04 · In-app Help** · Added 19 [offline guides](docs/authoring.md#using-help), contextual F1, topic search and trusted package help from verified manifests. U01 passed 6/6 and H04 passed 9/9 with `./tools/Invoke-Checks.ps1 -Task <ID>`. The first native check stalled on Escape in the search field. After adapting Larik’s TextEntry handling, `./tools/Publish-Native.ps1 -Rid win-x64 -DeploymentOnly` passed both modes including F1, finding SCORM Moodle, Esc, outline focus and preview entry. Hands-on screen reader review and the two-machine C06 gate remain open.

- **Focused checks on 297ccb8 plus working changes** · Ran `./tools/Invoke-Checks.ps1 -Task <ID>` separately for C06 (6), H04 (9), U01 (4), U02 (5), U03 (8), U04 (3), U05 (1), B05 (8 cases across 6 registered tests) and B06 (1). All 45 cases passed. Manual checks, dependency gates and release qualification remain open. No full suite run.

- **C06 follow-up, open** · Initial native deployment and rerun stalled entering preview. The instrumented run showed F6 arrived and WebView2 rejected directional focus with 0x80070057. Added a programmatic fallback for this error. Two consecutive local deployment runs then passed both modes and transfer. The [new kit and evidence](evidence/C06/result.md) still need a disconnected sender and receiver.

- **B06 automated rehearsal, open** · B06 passed 1/1 in Edge. Both simulators resumed the same induction course and recorded 60 failed then 80 passed. Rebuilding 2004 alone preserved its ZIP digest. See [hashes and scope](evidence/B06/result.md). B05 and U05 are still open.

- **U05 automated rehearsal, open** · U05 passed 1/1. From blank with both publishers disabled, the [warehouse fixture](tests/fixtures/warehouse) authored media, a template and five questions, reopened and edited, restored answers and checked the failed 60% and passed 80% events. The fixture uses a synthetic crossing diagram and captioned clip. Hands-on focus and U04 remain open.

- **U04 in progress** · Added an editor-only reading and tab candidate overlay, manual review guidance and media checks with source links. U04 passed 3/3 including three widths, image repair and a sandboxed button with a missing then restored name. Actual screen-reader traversal and the U03/H04 prerequisites are outstanding.

- **H04 follow-up, open** · H04 passed 9/9. Installed commands now run on demand from the palette with a fresh lock and permission check, attributed result and elapsed time. An incompatible schema cannot replace a used activity on the strength of a migration declaration. The SDK checklist test verified the player file and one projected field, reported the expected duplicate item warning and ran the command. Browser interaction, native checks and C06 remain separate.

**Current state.** [F04](evidence/F04/result.md) passed on 2026-12-29. [F06](evidence/F06/result.md) passed on 2026-12-30. C06 remains open for the [offline handoff](evidence/C06/offline.md). Physical x64 qualification, LMS access and signing remain pending.

- **H04 rechecked, open** · Updated the SDK host and desktop to use the same resolved plan as worker proxies. The H02 recheck passed 6/6 and H04 passed 6/6, including bundled and packaged checklist parity. The local SDK checklist test exited 0 with the expected repeated-item warning and a successful count command. C06 still gates completion. Native deployment and integrated qualification were outside this focused run.

- **L01–L03 and B01–B04 complete** · Installed activities now reach learners: a module declares its learner fields and one player file, and a trusted, pinned package is previewed and published with both SCORM editions, with saved state in each suspend budget. Fixed two defects: C# accepted revisions and sequence numbers beyond 2^53 − 1, and the preview could carry one course's attempt into another after a failed preview. Checks passed: L01 4/4, L02 9/9, L03 8/8, B01 6/6, B02 5/5, B03 7/7, B04 5/5, H01 10/10, H02 6/6, H03 7/7, H04 6/6, B05 6/6, U01 4/4, U02 5/5, U03 8/8, C06 6/6, the sample on the module test host and the native win-x64 build in both deployment probe modes. [Evidence and limits](evidence/L03/result.md). Simulators only; nothing was operated by hand.

- **H03 complete** · The worker uses the resolved course identity and release mode. Rechecks now cover trust, device blocks, grants and publisher changes during a call as well as before use. H03 passed 7/7 with the shipped worker, including lazy validators, listener isolation and revocation before and during execution. Full integration remains in R04.

- **H02 complete** · Adapted Larik’s session safe mode control on Courses. Editor and Modules show when optional tools are paused. H02 passed 6/6 covering signature and lock checks, dependency traces, isolated versions, restricted archives and restoring built-ins with device denial intact. Integrated desktop scenarios remain in R04.

- **H01 complete** · Rechecked the static registry and shared host used by the five desktop modules. Listener events and declared activity schema, state limits and completion triggers must now match registration before any command becomes visible. H01 passed 10/10 including atomic rejection. Full integration remains in R04.

- **New course defaults · H04 / P03** · Added per-device preferences for all five built-ins in [Modules](docs/plugin-packages.md#new-course-defaults). Blank and starter creation record opt-outs before the project manifest is written. H04 passed 6/6 focused checks, covering restart, reset, device blocks, reopening and archive import. Both win-x64 Native AOT deployment checks passed on ARM64 under emulation. Named profiles remain separate under M01.

- **Built-in modules · H04, U02, U03 and B05** · Moved media library, block templates, appearance editing and the two SCORM publishers into the [desktop registry](docs/plugin-packages.md#built-in-desktop-modules). Tested independent course switches, save and reopen with all five off, device denial, ID reservation, trust isolation, stale reviews and publishing 2004 with 1.2 off. Focused H04 passed 5/5 and B05 passed 8/8 cases. Both win-x64 Native AOT deployment modes passed on the ARM64 host, including published packages for both editions and disabling and restoring the 1.2 publisher from the module manager. Device blocks and per-course settings are available. A hands-on UI pass and release qualification remain open.

- **F06 passed** · The win-x64 Native AOT deployment check passed both fresh per-user modes on ARM64 under emulation. Verified keyboard editing, preview focus, selection after worker failure, retained edits, move and undo, archive restore, media, templates and theme. Extended the cleanup retry window after a WebView2 lock outlasted the previous five-second limit. The final run exited successfully.

- **Desktop usability · U01–U03, H04 and L03** · Redesigned Courses, Modules, Library and Course settings with shared Larik icons, navigation and wrapping panels. The editor now has a toolbar, a clickable outline, a separate status bar and a resizable inspector that leaves additional width for the preview. Added colour swatches and an on-demand learner menu. Repeated single-article headings are omitted. Reviewed offscreen desktop captures and a headless Edge preview. Passed 9/9 L02 and 6/6 L03 checks, including wide preview menu access and Escape focus return. These changes leave the outstanding hands-on U01–U03 and H04 checks open.

- **Merged build** · At 1b49aad, `./tools/Publish-Native.ps1 -Rid win-x64 -DeploymentOnly` passed both modes under ARM64 emulation with only the three accepted ILC diagnostics. The desktop does not reference the plugin host yet, so this does not show that H01 works under Native AOT. Both modes passed again at 167d0cf, after H02 and L02 were merged. The desktop references neither the plugin host nor the player, so H02 and L02 are not exercised by it.

- **U01 built, box open** · 4/4 U01 and 5/5 C06 checks passed. The shell has the [authoring workspace](docs/authoring.md): a tree outline, the preview as canvas, an inspector, a command palette, two resizable panes, keyboard equivalents of drag-and-drop, pending field edits and undo and redo. The native x64 publish and both deployment probe modes passed once, including a new stage that moves a block to the next lesson and back by keyboard with focus kept. The command palette was fixed afterwards (its list was clipped), republished and checked by screenshot, without rerunning the probes. U01 stays unchecked because C06 and H01 are open. Not observed: pointer drag-and-drop, dragging the dividers, typing undo in a field and the screen reader. Not done: selecting a block by clicking it in the preview, and removing a graded question (needs U03's assessment editing).
- **L03 built, box open** · 5/5 L03 checks and 9/9 L02 checks passed in headless Edge. The desktop preview now shows the [shared player](docs/player-contract.md#editor-preview) with widths, suspend and resume, and reset, a checked message bridge and isolated [component frames](docs/player-contract.md#hosted-frames). The native x64 publish with these files passed both deployment probe modes on some runs, with only the accepted ILC diagnostics. The probes are flaky: the previous commit (0b0532c) failed the same focus and key stages in 4 of 25 runs, and the rate for this change is not measured. The probe now waits for each key to take effect and presses Tab until focus leaves the preview. No Larik code was ported. L03 stays unchecked because L02 and H03 are open. Not done: installed packages cannot declare player code or a learner projection, and screen reader observation of the preview.
- **B05 built, box open** · 5 B05 checks, all B01–B04 and U01 checks and the native publish in both probe modes passed; the probe publishes both editions from the compiled application. Added [publishing from the application](docs/publishing.md#publishing-from-the-application): target presets, release record, deployed baseline, change report, staging checklist and simulator failure controls. B05 stays unchecked: B03, B04 and U03 are open. The publish page was opened and checked by script; no one has used it by hand, including the folder chooser. **Check the course** runs the checks of enabled modules in the shipped worker, confirmed in the native build with a probe module, also with the worker missing. A course holding a packaged module's own activity still cannot be published: the player has no way to show it.
- **B04 built, box open** · 4/4 B04 (in headless Edge), 5/5 B03, 5/5 B02 and 4/4 B01 checks passed and the solution built without errors. Added the [SCORM 2004 publisher, adapter and simulator](docs/publishing.md#scorm-2004-4th-edition), and moved what both editions need into shared delivery code and the publisher SDK. Manifests are validated against the [4th Edition schemas](src/Enlight.Publishers.Scorm2004/Schemas/README.md) from ADL's test suite, which travel with each package; their source states no licence. B04 stays unchecked because B02 is open. No real LMS was tried.
- **B03 built, box open** · 5/5 B03 (in headless Edge), 5/5 B02, 4/4 B01, 9/9 L02 and 6/6 L03 checks passed. Added the [SCORM 1.2 publisher, delivery adapter and simulator](docs/publishing.md#scorm-12). The snapshot now includes the adapter page. The four SCORM 1.2 schemas from ADL's GitHub travel with each package and three validate the manifest (.NET rejects the unused metadata schema as ambiguous, and one declaration is removed from its copy of `ims_xml.xsd`). Added with a [note on their source and missing licence](src/Enlight.Publishers.Scorm12/Schemas/README.md). B03 stays unchecked because B02 is open. Not tried in a real LMS or by hand, and module-drawn activities cannot be packaged.
- **B02 built, box open** · 5/5 B02, 4/4 B01 and 9/9 H01 checks passed and the solution built without errors. Added the [package checks, deterministic ZIP, capability comparison and reports](docs/publishing.md#packages). Publishers now return their files and the host writes the ZIP, which replaced B01's artifact check with path checks. B02 stays unchecked because B01 and L03 are open. No publisher, edition schema, build history or publish screen exists, and repeat builds were compared on one machine only. No native publish run: the application does not reference publishing.
- **B01 built, box open** · 5/5 B01, 9/9 H01, 5/5 H02, 5/5 H03, 3/3 H04, 6/6 L03 and 8/8 U03 checks passed and the solution built without errors. Added [publishing](docs/publishing.md): a frozen, checked, learner-only snapshot and the Publisher SDK. The module publish check now leaves the player's own activities to the course rules; it refused them before. B01 stays unchecked because L01 and H03 are open. No package, publisher or publish screen exists (B02–B05), and activities of installed modules cannot be published. No native publish run: the application does not reference publishing.
- **Easier editing, boxes open** · 8/8 U03, 5/5 U02, 4/4 U01, 3/3 L01, 9/9 L02, 6/6 L03 and 5/5 C06 checks passed. Questions now have [one field per choice](docs/authoring.md#questions) with a correct tick, and clicking a part in the preview [selects it](docs/authoring.md#selecting-from-the-preview). One native x64 publish passed both probe modes, including a new stage that clicks the lesson heading in the player and sees it selected. The question editor was checked by screenshot; adding, removing and reordering choices were not operated in the app, and no click was made by hand.
- **Authoring gaps closed, boxes open** · 6/6 U03, 5/5 U02, 4/4 U01, 3/3 L01, 9/9 L02, 6/6 L03, 2/2 C01, 3/3 C02, 2/2 C03, 4/4 C04, 3/3 C05 and 5/5 C06 checks passed. The window now creates [lesson groups, accordions, links and two-column blocks](docs/authoring.md#lesson-groups-accordions-columns-and-links), takes authored question feedback and can hide progress. `paired` and the feedback fields are new optional course data. One native x64 publish passed both probe modes. The published app was checked by screenshot for inserting an accordion and for the progress setting; the column, feedback, link and group controls were not operated there. Not done: a choice of progress styles.
- **U03 built, box open** · 4/4 U03, 4/4 U01, 5/5 U02, 3/3 L01, 9/9 L02, 5/5 L03, 2/2 C01, 3/3 C02, 2/2 C03, 4/4 C04, 3/3 C05 and 5/5 C06 checks passed. Added required, trigger, graded and multiple-answer controls, pass mark and submissions with [expected results](docs/authoring.md#completion-scoring-and-locks), prerequisite locks, a problem list, and a [theme](docs/authoring.md#theme) that restyles the preview without reloading it. One U01 assertion changed: a graded question can now be deleted. Native x64 publish with the three accepted ILC diagnostics. The first probe run failed at "navigation after worker failure"; after a fix to the preview's theme call, a second publish passed the first mode, with a new rules and theme step, and the second mode stopped at "open article". Neither was rerun further. The Course page was opened once in the published app; its controls, the inspector's new controls, a logo and the themed native preview are unobserved. Not done: progress display options and a window control for links. U03 stays unchecked behind U02 and L03.
- **U02 built, box open** · 5/5 U02, 4/4 U01, 5/5 C06, 9/9 L02 and 5/5 L03 checks passed. Added formatted text in the player, image, audio and video components with alternative text, captions and transcripts, a [media library](docs/authoring.md#media-library) with usage counts, replacement and unlinking, and device-local [block templates](docs/authoring.md#block-templates). One native x64 publish with the three accepted ILC diagnostics; the first deployment probe mode passed, including a new image and template step. The second mode stopped at "tab to outline", a stage known to fail intermittently before this task, and was not rerun. The library page was opened once in the published app, empty; file choosers, inserting through the window and the inspector's media fields are unobserved. The SkiaSharp licence copy added to the publish script afterwards has not been run by a publish. U02 stays unchecked behind U01, L02 and the F04 gate.
- **H04 built, box open** · 3/3 H04 checks passed, H01 (9/9), H02 (5/5), H03 (5/5) and C06 (5/5) rechecked, and the solution built without warnings. Added the [module manager](docs/plugin-packages.md#module-manager) in the shell, the [SDK](docs/module-sdk.md) with a sample activity, validator and command, and a local test host. The native x64 publish and both deployment probes passed with the three accepted ILC diagnostics. The manager page was opened once in the published app, without an installed package, so installing and running a package under Native AOT is unobserved. H04 stays unchecked because H03 is open. Not done: player code of a module (L03), offering a replacement when turning a module off, running data migrations, a publish check button, and T03 and T04 as whole scenarios (R04).

- **H03 initial build (historical)** · 5/5 H03 checks passed, H01 (9/9) and H02 (5/5) rechecked, and the solution built without warnings. [Package code](docs/plugin-packages.md#running-package-code) now runs in the sandboxed worker over protocol version 1: commands, validators, activities and listeners, with one brokered permission, and a publish check that runs unopened validators. H03 stays unchecked because H02 is open. Fields, themes, navigation and publishers from packages are refused (H04, B01). Nothing in the shell calls the host or the publish check yet, and approvals have no screen (H04). The native x64 publish and both deployment probes passed. The first probe run of this build exited 1 before its first step, with no diagnostic kept; six later runs passed and the cause is unknown.

- **H02 initial build (historical)** · 5/5 H02 checks passed, H01 (9/9) and C05 (3/3) rechecked. Added signed [module packages](docs/plugin-packages.md), discovery, lock resolution with dependency traces, device denial, safe mode and restricted opening. The host now starts dependencies first and stops dependents first, and pins accept semantic prerelease versions. H02 stays unchecked because H01 is still open. Deferred: running package code (H03), proposing pin changes and cascade prompts (H04), offering safe mode after a failed startup and any shell screens. No release signing authority exists and no key ships. The shell is not connected to the host. No native publish run.

- **L02 built, box open** · 9/9 L02 checks in headless Edge and 3/3 L01 checks passed. The [player](src/Enlight.Player/src/player.ts) renders navigation, themes, text, image, audio, video, accordion and single and multiple response questions, with [triggers, grading, retry and resume](docs/player-contract.md#player-rules). Each question type has its own module ID and the contract stays at schema 1. Checked by eye at 360 and 1280 px and by keyboard. L01 has not passed, so L02 stays unchecked. Not done: screen reader observation, paired columns and authored question feedback (neither is in the course format), a theme or logo stored in the course (U03), and the preview host and bridge (L03).

- **H01 initial build (historical)** · 9/9 H01 checks passed. Added Plugin.Abstractions, the [manifest schema](src/Enlight.Plugin.Abstractions/plugin-manifest.schema.json) and a host over a static bundled registry, which ships no module yet. Manifest, help, API range and names are checked before module code runs, and a failed registration contributes nothing. F06 has since passed. Revisit H01 against the current module host before marking it complete. Modules with dependencies or conflicts are refused until H02. An activity uses its module ID. The shell is not connected to the host. No native publish run.

- **L01 built, open** · 3/3 L01 tests, the TypeScript build and 18 valid and 30 invalid [shared fixtures](tests/fixtures/player) passed. The [player contract](docs/player-contract.md) and learner projection are defined. L01 was started ahead of its F04 dependency, so its box stays unchecked until F04 passes. Deferred: cross-revision resume (L02, B05), sender and revision checks on the bridge (L03), projections for other modules (H01, B01).

- **C06 built, open** · Focused C06 6/6, C04 4/4 and C05 3/3 passed. Added draft guards on close and transfer, a fresh warning when typing after a failed close, and recovery after process termination at autosave commit. The native probes edited lesson and quiz fields, saved with Ctrl+S and transferred an archive between separate app copies. The receiver matched content, module pins, theme and media bytes in writable and read-only modes. [Evidence](evidence/C06/result.md) records the one-host limit. The final build stalled once at “open lesson” and passed both deployment modes on rerun. The intermittent keyboard issue, two-machine offline run and native picker checks remain open.

- **F04 passed** · Five scheduling tests passed. The hidden win-x64 probe verified offline browser navigation, accessible names and headings, Enter on disclosures, outline selection and preview bounds at two UI scales. A hands-on round on 2026-12-29 passed keyboard selection, focus return, two monitor scales and launch with Wi-Fi off, on the ARM64 host under emulation. A second round with NVDA 2026.3 passed lesson selection, headings, the expandable control and focus return. Physical x64 hardware has not been used; that stays with the pending x64 qualification. See [F04 evidence](evidence/F04/result.md). C06 joins the storage and desktop work.

Append a short entry per session with the task, checks run, outstanding risks and next task. Link detailed evidence when available. Keep past failures and supersede them with linked rerun evidence.

- **Headless workspace tests, U01 box open** · Upgraded Goo and Goo.Accessibility to 0.34.3 and added [8 workspace tests](tests/Enlight.Tests/U01/WorkspaceTests.cs) on `HeadlessWindowHost`, with the preview behind `IPreview`. No native publish or probe was run, so the accepted ILC warnings still name Goo 0.34.2 and the screens have not been looked at on 0.34.3, which changes default fonts on Windows. Next: publish, run both probe modes and check the warnings.

- **Workspace layout, U01 box open** · Built steps 1–3 of the [workspace design](LAYOUT.md): editor in the center, preview on the right, four modes, drafts without Apply, outline menu and Add content, selection outline and a detached preview. Both native x64 deployment probe modes passed, as did H03, H04 and B05; other .NET checks passed in one full run. The probe no longer clicks in the preview to select a part: that stage timed out, cause unknown. [Remaining gaps](LAYOUT.md#delivery-and-acceptance) are unverified. Next: find why the click does not select.

- **C05** 3/3 transfer tests passed. Verified archive round trip with media and undo, fresh-identity Save As, pin reconciliation, cancellation, failed migration recovery and invalid ZIP refusal. Rechecked C03 and C04 after transfer changes.

- **C04** 4/4 asset tests and 2/2 affected storage tests passed. Real process kills before and after promotion and commit exposed transient WAL truncation and lock errors. Reused Larik’s bounded retries. Verified deduplication, shared use, replacement, undo, digest checks, raster validation and LeanCorpus rebuild.

- **C03** SQLite session checks passed 2/2. Verified writer exclusion, 15-second draft deadline, preserved manual checkpoint, replay and rollback at SQLITE_FULL, then course-only Save As. C05 subsequently added media transfer.

- **C02** 3/3 session cases passed with 50 generated edit sequences and both revision proof controls. Verified atomic rejection, stable ordering, commit failure, undo, copy mapping and replay gaps.

- **C01** The [project format](docs/project-format.md) and [domain rules](docs/domain-invariants.md) are defined. Focused checks passed 2/2 for byte-preserving unknown data, feature refusal and identity mismatch. Storage enforcement follows in C03.

- **F05** Native win-x64 shell and isolated Jint worker passed bounded evaluation, file and loopback denial, forced timeout, early exit, missing executable, injected job setup failure before resume and fresh worker recovery. The loopback probe was bounded after a timeout. F04 scheduling passed 5/5. Interactive UI checks pending.

- **F03** Targeted F03 passed with seed 20261229/1000001 after restoring the deliberate failure. Verified proof and overflow counterexample, six negative report fixtures, unknown task refusal and locked TypeScript 6.0.3 build. No full suite run.

- **F02** Release build passed with zero warnings and errors. F02 rename and stale revision test passed 1/1. Native win-x64 probe ran under emulation, 2,431,488 bytes, no publish diagnostics. CI workflow added, remote execution pending.

- **F01** Verified the [development inventory](evidence/F01/result.md) and Larik revision. Use the ARM64 host with x64 target tools.
