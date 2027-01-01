# Enlight remaining work

Working handoff based on `297ccb8`. **13 first-release tasks** and **10 later tasks** are unchecked. F01–F06, C01–C05, H01–H03, L01–L03 and B01–B04 are complete. The [implementation plan](IMPLEMENTATION-PLAN.md) owns dependencies and completion status. [Requirements](docs/requirements.md) define acceptance. This file explains where to resume. Older handoff entries describe earlier builds and can be stale.

## Start here

The latest local pass covered 45 cases across C06, H04, U01–U05 and B05–B06. See the [handoff](IMPLEMENTATION-PLAN.md#handoff), [native results](evidence/C06/result.md) and [two-edition rehearsal](evidence/B06/result.md). Prioritize the physical transfer and manual checks below. The new automation is available for targeted reruns.

1. Check `git status -sb` and recent commits. Reconcile these notes with the plan and current tests before editing. Preserve unrelated work.
2. **Nothing else can be closed on one machine in dependency order.** C06 needs two offline machines and unlocks H04 and U01, and through them U02–U05, B05 and B06.
3. **Run C06 when two offline machines are available.** U02 also needs L02, which is done. After U03, B05 can proceed. U04 also needs H04. U05 and B05 converge at B06. R01–R03 then feed R04. On one machine, work ahead on the open H04 and U items below without checking their boxes.
4. At each passing task, check its box in the plan, update the status line and handoff with the command, result and deferred checks, and sync this list. Keep a box open if a prerequisite or acceptance item remains. Record reproducible failures and qualification evidence in `evidence/<ID>/result.md` with revision, environment, fixture, expected and observed outcomes, counts and remaining gaps. Exclude personal data, keys and learner records.

### Development loop

Use PowerShell 7 on Windows with the SDK from [global.json](global.json), Node/npm, Edge and WebView2. See [build instructions](README.md). Run from the repository root.

```powershell
./tools/Invoke-Checks.ps1 -Task H04
```

Substitute **one** relevant ID. [Invoke-Checks](tools/Invoke-Checks.ps1) selects tests from [the register](tests/required-checks.json), builds the player or worker for configured tasks and runs the shared Node contract fixtures for L01. Read `artifacts/reports/<ID>/latest.txt` after a pass. Run serially because builds share output directories. Only rerun affected consumers. Reserve `-Full` for R04.

At this revision C06, H01–H04, L01–L03, U01–U05 and B01–B06 have registered checks. R01–R04 have none. For new automation add `tests/Enlight.Tests/<ID>/` cases under `Enlight.Tests.<ID>`, register fully qualified names and extend the runner's player/worker setup when needed. Record hands-on checks separately. An empty filter fails.

### Architecture to preserve

- Read [architecture](docs/architecture.md), [domain invariants](docs/domain-invariants.md) and [project format](docs/project-format.md). Authoring data must remain independent of any publisher. Project → allowlisted learner projection → immutable snapshot → selected adapter → host-validated package. Keep LMS fields, presets and release history outside editable content. Preview and delivery share player behavior.
- Use the [Larik inventory](docs/larik-reuse.md) at `3682178c654e6845ea37c9014ed1756a4a1102b4` and check [existing ports](docs/ports.md) first. Reuse the smallest matching implementation and tests, preserve notices and record source blob, classification and changes. Keep the build independent of a sibling Larik checkout.
- Preserve device-local trust, exact package locks, restricted imports, worker isolation and atomic registration. [Module rules](docs/plugin-packages.md) separate device denial, new-course defaults, per-course choices and session safe mode. Turning every publisher off must leave editing, preview and transfer usable.

## Player and installed activities

L01–L03 are complete. [Evidence](evidence/L03/result.md) records what passed and what did not get checked. Installed activities are delivered as the [module SDK](docs/module-sdk.md#learner-side) describes: [PlayerModules](src/Enlight.Plugin.Hosting/PlayerModules.cs) reads verified code, [LearnerProjection](src/Enlight.Application/LearnerProjection.cs) writes only declared fields, and the preview and both adapters carry the files.

Left for the tasks named:

- **H04.** The palette inserts installed activities and the inspector edits their declared fields ([module SDK](docs/module-sdk.md#in-the-editor)). Both were driven through UI Automation, not by hand. Fields are labelled with the property names, because a manifest gives no other label.
- **H04.** The SDK host now checks player file integrity and learner projection. Browser execution remains separate. A module has one player file with no separate learner assets.
- **H04.** The compiled preview has shown the sample activity ([evidence](evidence/L03/result.md)). Ticking a box there has not been tried. Undo, Redo, Open commands and the palette rows offered UI Automation no Invoke pattern; check them with a screen reader in U04.
- **R02.** Load a package with a module activity on a real LMS first: its frame has no origin, so cookie-protected package files may be refused.

## Offline handoff and module manager

### C06 · Durable desktop transfer — C05, F06

**Waiting for a second disconnected installation.** The working build generated `artifacts/Enlight-warehouse-win-x64.zip` locally. The updated native bridge passed two one-host deployments after a focus fix. Check its digest in [C06 results](evidence/C06/result.md) before using it. Read [existing evidence](evidence/C06/result.md) and execute the [sender, receiver and window steps](evidence/C06/offline.md). Two app copies under emulation on one ARM64 host passed previously. Physical transfer and native pickers remain unverified. The updated probe logs the last editor key, focus state and WebView2 HRESULT. The keyboard probe has intermittently stalled at lesson/article opening or focus changes. Record the first failing stage and rerun outcome. Inspect [CombinedProbe](src/Enlight.Desktop/CombinedProbe.cs) and actual focus before changing timing.

Run C06 for storage or session changes. In a Visual Studio C++ shell targeting x64, prepare a fresh kit before disconnecting. Use a unique output path.

```powershell
./tools/Publish-Native.ps1 -Rid win-x64 -DeploymentOnly -OfflineKit artifacts/Enlight-C06-win-x64.zip
```

Use the same kit on both machines. Record OS, CPU, WebView2, kit hash, command results and receiver digest. Compare content, pins, theme and media in writable and read-only opens. Exercise interrupted saves, recovery, Recent, Save As, Export and Import with real dialogs. Cover storage portions of T01, T02 and T18. Keep failures visible in evidence.

### H04 · Module lifecycle and SDK — H03, C06

**Manager and SDK built.** H04 passed 9/9 including rejection of a schema change with only a migration declaration. Review [ModuleDesk](src/Enlight.Desktop/ModuleDesk.cs), [Modules view](src/Enlight.Desktop/ModulesView.cs), [change planning](src/Enlight.Plugin.Hosting/ModuleChanges.cs), [desktop registry](src/Enlight.Desktop/DesktopModules.cs) and [worker proxies](src/Enlight.Plugin.Hosting/PackagedModules.cs).

- Exercise offline install, permissions, dependencies, affected nodes and lost targets, cancellation, cascading disable, re-enable, upgrade, rollback and shared-version uninstall. Verify replacement choices and migration handling. Reject unsafe or unsupported upgrades while retaining the previous lock and data.
- Save unrelated edits with a missing activity, reopen, restore the exact version and compare payload bytes and links. Confirm restricted imports run zero code. Check desktop access to installed commands, activation reason, duration and failures alongside bundled tools. The SDK and desktop command path passed automated tests. Check palette selection by hand. Confirm revocation during execution and safe mode preserve device and course decisions.
- Run H04, then the following sample with its freshly published worker. Expect the repeated-item warning, a successful count command and exit 0. Reserve complete T03, T04, T12 and T19 for R04.

```powershell
dotnet run --project tools/Enlight.ModuleHost -c Release -- test sdk/checklist --worker artifacts/worker/Enlight.Scripting.Worker.exe
```

## Authoring workspace

See [authoring behavior](docs/authoring.md). All desktop file names below are relative to [Enlight.Desktop](src/Enlight.Desktop).

### U01 · Editor workflow — C06, H01

**Built.** Review `Authoring.cs`, `Workspace.cs` and `DeskEditing.cs`. Run U01. Move a selected block across lessons and undo/redo it. Compare stable IDs, references, selection and focus. Exercise pointer drag, keyboard equivalents, pane resizing, preview selection, command palette clipping, pending field validation and typing undo separately from structural undo. Check focus returns after leaving preview. Log intermittent keyboard failures with exact steps.

### U02 · Media, templates and insertion — U01, L02, C04

**Built.** Start in `Templates.cs`, `LibraryView.cs`, `DeskMedia.cs` and `TemplateStore.cs`. Test blank and starter creation, search and formatted text. Import actual files offline using the native picker. Inspect alt text, captions, transcripts, usage counts and replacement. Insert the same template twice, verify independent IDs and internal links, cancel missing-dependency resolution without partial edits, then delete the source and verify both copies retain their assets. Reopen after module switches. Run U02.

### U03 · Navigation, quiz and appearance — U02, L03

**Built.** Check `CourseView.cs`, `DeskRules.cs`, [course validation](src/Enlight.Application/CourseRules.cs) and U03 rules/content tests. Verify prerequisites, progress visibility, groups, links, required triggers, practice versus graded questions, per-choice keys, threshold, attempts and expected result text. Reject cycles, unreachable required work, bad keys and empty assessments with actionable diagnostics. Change branding, logo and colors mid-attempt and verify answers and location survive. Run U03 and spot-check actual inspector controls.

### U04 · Accessibility review — U03, H04

**Partial.** The outline toggle injects reading and tab candidate badges through the native preview only. Course checks link media findings to the source node. Verify with real input and screen readers at 360, 768 and 1280 px. Verify that Review in editor selects the correct node, focuses the matching field and preserves pending edits. Include alternatives, captions, headings, contrast, meaningful text and keyboard interaction. The automated fixture detected an unnamed plugin button and verified the accessible name repair. Repeat with a screen reader. Compare overlays with actual keyboard and screen-reader traversal. Check delivery contains no overlay or review data. Record manual focus and source navigation observations.

### U05 · Warehouse induction rehearsal — U04

**Automated rehearsal passed 1/1.** See [generator](tests/fixtures/warehouse/Warehouse.cs) and [U05](tests/Enlight.Tests/U05). The diagram stands in for a photo. Repeat by hand to verify focus and actual media playback. Build it from blank offline with all publishers disabled. Use a safety photo, captioned demonstration, required lesson and assessment, five questions, two submissions and an 80% threshold. Save, reopen and edit. Insert a template and check focus. Suspend midway through the quiz, resume, submit three correct answers then retry with four. Expect 60% failed then 80% passed and completion only when required work is done.

Store a reproducible fixture or generator plus expected learner events and canonical content under `tests/fixtures/`. Use synthetic media with redistribution rights. Compare authored output and events, document any normalized volatile fields and preserve the same course identity for B06. Verify no publisher dependency entered the source.

## Publishing

Start with [publishing design](docs/publishing.md), [publishing code](src/Enlight.Publishing) and the S01–S08 requirements. The first release targets **SCORM 1.2 and SCORM 2004 4th Edition**, each independently switchable.

B01–B04 are complete against local simulators. Real LMS results belong to R02, metadata schema limits to R02 and schema redistribution to R03.

### B05 · Publish wizard and release history — B03, B04, U03

**Built, box open until U03.** Inspect `PublishView.cs`, `Targets.cs`, `Tracking.cs` and `ReleaseDesk.cs`. Run B05 and exercise output selection in the window. Verify generic and native Moodle presets (Moodle native allows 1.2 only), upload size, worker validation, disabled targets and invalidation of stale reviews. Simulate missing API, ambiguous reads, corrupt resume, review, interrupted exit and commit failure. Inspect redacted logs. Compare a typo and a deleted bookmarked page against the explicitly deployed baseline. A later draft must leave that baseline unchanged.

### B06 · Both editions from one source — B05, U05

**Local rehearsal passed 1/1.** See [results and hashes](evidence/B06/result.md). Repeat after B05 and U05 close. Use the saved U05 fixture. Enable both publishers, produce and inspect both ZIPs, compare source hashes and replay the same graded attempt in both simulators. Check 60 then 80, scaled 0.6 then 0.8 in 2004, expected status and resume. Disable one adapter, rebuild the other and confirm no fallback or source conversion. Compare hashes around each build separately from intentional pin changes. Save a short report with inputs, output hashes and observed outcomes. Defer the full matrix.

## Qualification and release

### R01 · Accessibility and performance — B06

Exercise current stable Edge and Chrome on Windows, Safari on iOS and Chrome on Android. Include NVDA on Windows, VoiceOver on iOS, keyboard-only authoring, focus, reading order, captions, contrast, 200% zoom and reduced motion against Q01. Record versions and failures. Benchmark the Q02 corpus on a four-core Windows 11 laptop with 16 GB RAM and SSD. Use 100 pages, 500 components and 500 MB of local assets. Keep 20 raw runs and p95 for indexed open ≤5 s, visible edit ≤200 ms and warm preview ≤3 s. Verify build cancellation and progress. Fix and repeat affected measurements.

### R02 · Real LMS qualification — B06

Use approved test environments and synthetic learners. For each edition import the exact hashed ZIP into SCORM Cloud and a named staging LMS supporting that edition. Repeat T05–T08 and T14 including every S03 outcome, limits, review, exit, relaunch and release changes. Capture LMS versions, launch and termination traces, stored grades, resume state, overrides and applicable conformance utility results. Redact credentials and personal data. Leave open if access or comparable evidence is missing. Simulator results alone cannot qualify an edition.

### R03 · Windows distribution — B06

Adapt Larik installer, release manifest, updater and uninstall patterns with distinct Enlight identity and paths. On clean offline Windows 11 x64 test per-user setup, WebView2 and worker availability, update interruption, rollback and removal. Preserve courses and a separate Larik installation. Audit licenses including ADL schemas and native dependencies, signing, [accepted ILC warnings](tools/accepted-ilc-warnings.json) and absence of test dependencies. Record hashes and clean-machine results. A native deployment probe alone does not qualify an installer.

### R04 · Final acceptance — R01, R02, R03

Freeze the candidate and record source, installer and package hashes. Run `./tools/Invoke-Checks.ps1 -Full` and every T01–T19 condition in [requirements](docs/requirements.md), using the [verification index](IMPLEMENTATION-PLAN.md#verification-index). Map each condition to evidence by build and edition. Reuse only matching qualification artifacts, rerun invalidated checks and list unresolved defects. Keep release blocked until all first-release requirements and evidence pass. Distribution is a separate decision.

## Later releases

All ten tasks depend on R04. For each new publisher run T15–T16 and [its release scenario](docs/requirements.md#additional-publisher-release-tests). Preserve independent enablement, offline authoring and the shared source model.

| Task | Implementation and acceptance |
| --- | --- |
| X01 | Add SCORM 2004 3rd Edition schemas, runtime settings and launch checks. Disable 4th Edition, reject an edition mismatch and exercise T05–T08 on a compatible LMS. |
| X02 | Package a standalone HTML5 site with local assets and no tracking calls. Test local hosting, media and results with browser storage unavailable. |
| X03 | Pin the xAPI specification and host launch contract. Use LRS fixtures, short-lived authorization and stable statement IDs. Interrupt delivery and verify retries produce no duplicate records. |
| X04 | Implement cmi5 course structure, AU launch, authorization, session sequence and satisfaction. Exercise a compatible LMS with the xAPI publisher disabled. Share statement utilities where appropriate. |
| Y01 | M01 named module profiles extend existing defaults. Exchange IDs, versions and safe settings only. Preview missing dependencies offline and cancel without changing grants or course locks. |
| Y02 | M02 draw questions by topic without replacement plus fixed items. Reject insufficient supply, preserve selected IDs and option order across resume and retry, and recalculate suspend budgets. |
| Y03 | M03 opt-in question reporting. Preview edition-specific interaction fields, distinguish submissions, avoid duplicate writes on resume and fall back to aggregate scores when unsupported. Verify zero interaction writes by default. |
| Y04 | M04 exchange read-only review snapshots and comments keyed by release and node. Merge twice, preserve moved threads, flag deleted targets and exclude all review data from delivery. |
| Y05 | M05 ungraded branching practice with a keyboard list and map. Detect broken choices, unreachable nodes and missing endings. Resume after a choice and complete independently through either ending. |
| Y06 | M06 stable XLIFF segments and localized media. Move a block, edit one string and round-trip offline. Flag stale text and broken placeholders, preserve answer keys and publish distinct locale identities. |
