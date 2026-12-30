# Enlight remaining work

Handoff based on commit `6403749` on `desktop-accessibility-deployment-probes`. At that revision **20 first-release tasks** and **10 later tasks** are unchecked. F01–F06, C01–C05 and H01–H03 are complete. The [implementation plan](IMPLEMENTATION-PLAN.md) owns dependencies and completion status. [Requirements](docs/requirements.md) define acceptance. This file explains where to resume. Older handoff entries describe earlier builds and can be stale.

## Start here

1. Check `git status -sb` and recent commits. Reconcile these notes with the plan and current tests before editing. Preserve unrelated work.
2. **Start with L01** on a single development machine. Both prerequisites passed. Run the focused command below, inspect the privacy boundary, fix any gaps and record the result. Continue with L02 → L03. B01 can start after L01, then B02 needs both B01 and L03. B03 and B04 can proceed independently after B02.
3. **Run C06 when two offline machines are available.** This unlocks H04 and U01. U02 also needs L02. After U03, B05 can proceed once both publishers pass. U04 also needs H04. U05 and B05 converge at B06. R01–R03 then feed R04.
4. At each passing task, check its box in the plan, update the status line and handoff with the command, result and deferred checks, and sync this list. Keep a box open if a prerequisite or acceptance item remains. Record reproducible failures and qualification evidence in `evidence/<ID>/result.md` with revision, environment, fixture, expected and observed outcomes, counts and remaining gaps. Exclude personal data, keys and learner records.

### Development loop

Use PowerShell 7 on Windows with the SDK from [global.json](global.json), Node/npm, Edge and WebView2. See [build instructions](README.md). Run from the repository root.

```powershell
./tools/Invoke-Checks.ps1 -Task L01
```

Substitute **one** relevant ID. [Invoke-Checks](tools/Invoke-Checks.ps1) selects tests from [the register](tests/required-checks.json), builds the player or worker for configured tasks and runs the shared Node contract fixtures for L01. Read `artifacts/reports/<ID>/latest.txt` after a pass. Run serially because builds share output directories. Only rerun affected consumers. Reserve `-Full` for R04.

At this revision C06, H04, L01–L03, U01–U03 and B01–B05 have registered checks. U04, U05, B06 and R01–R04 have none. For new automation add `tests/Enlight.Tests/<ID>/` cases under `Enlight.Tests.<ID>`, register fully qualified names and extend the runner's player/worker setup when needed. Record hands-on checks separately. An empty filter fails.

### Architecture to preserve

- Read [architecture](docs/architecture.md), [domain invariants](docs/domain-invariants.md) and [project format](docs/project-format.md). Authoring data must remain independent of any publisher. Project → allowlisted learner projection → immutable snapshot → selected adapter → host-validated package. Keep LMS fields, presets and release history outside editable content. Preview and delivery share player behavior.
- Use the [Larik inventory](docs/larik-reuse.md) at `3682178c654e6845ea37c9014ed1756a4a1102b4` and check [existing ports](docs/ports.md) first. Reuse the smallest matching implementation and tests, preserve notices and record source blob, classification and changes. Keep the build independent of a sibling Larik checkout.
- Preserve device-local trust, exact package locks, restricted imports, worker isolation and atomic registration. [Module rules](docs/plugin-packages.md) separate device denial, new-course defaults, per-course choices and session safe mode. Turning every publisher off must leave editing, preview and transfer usable.

## Player and installed activities

### L01 · Learner contract and projection — C02, F04

**Built, ready to recheck.** Compare [contract](docs/player-contract.md), [C# types](src/Enlight.Contracts/Learner.cs), [projection](src/Enlight.Application/LearnerProjection.cs), [TypeScript reader](src/Enlight.Player/src/contract.ts) and [fixtures](tests/fixtures/player). Verify both readers agree on valid and invalid versions, events, messages, session state and bookmarks. Check unknown/private fields and unreachable assets are excluded. Seed identifiable history, review, path, credential and preset markers and inspect serialized output. For contract changes update both readers and matching positive and negative fixtures together. Run L01.

### L02 · Shared learner behavior — L01, H01

**Built.** Inspect [player sources](src/Enlight.Player/src) and L02 browser fixtures. Exercise navigation locks, responsive menu, theme, text, images, captions, audio/video, accordions, practice, single and multiple responses. Verify exact-match grading, two submissions at 80%, 3/5 then 4/5, a worse retry preserving the best score, early pass with required work outstanding, ungraded completion, suspend/resume and a clean attempt. Cross-check columns, feedback and progress against U03 content tests before adding UI already present. Run L02 and only affected U03 cases.

### L03 · Preview isolation and packaged activities — L02, H03

**Bridge built, installed activity delivery incomplete.** Follow [preview script](src/Enlight.Desktop/PreviewScript.cs), [WebView host](src/Enlight.Desktop/Preview.cpp), [component](src/Enlight.Player/src/component.ts) and [frame](src/Enlight.Player/src/frame.ts). Run L03 for width, reset, suspend, sender/revision rejection, sandbox isolation and exclusion of editor messages from delivery. Confirm a stale preview cannot overwrite a newer revision.

**Specific gap spanning H04, L03 and B01–B04.** The SDK checklist has editor code. The existing isolated frame fixture alone does not establish end-to-end support. [LearnerProjection.Data](src/Enlight.Application/LearnerProjection.cs) handles known types and [Delivery](src/Enlight.Plugin.Abstractions/Delivery.cs) rejects non-built-ins with `no-component`. Suggested implementation sequence within the relevant tasks:

1. Define a versioned learner projection for a signed sample, with allowed data, required player files, triggers and a bounded saved state. Extend the [SDK sample](sdk/checklist) and [SDK guide](docs/module-sdk.md). Keep opaque author payloads intact on disk. Never forward arbitrary payloads or editor JavaScript into the learner package.
2. Resolve only trusted, enabled, pinned packages. Validate the projected schema and file digests, isolate player code in the existing sandbox and validate sender, revision, activity ID, event, trigger and state length. Keep direct LMS and desktop access unavailable. Show placeholders for missing or denied modules and block affected publication with a node-specific repair.
3. Carry validated files and notices through the frozen snapshot and both output adapters. Account for state in both suspend budgets. Replace the blanket refusal only for supported components. Verify completion, suspend, reopen, resume and exact payload restoration after disabling and re-enabling. Inspect output for editor code and private markers. Keep unsupported versions blocked.

## Offline handoff and module manager

### C06 · Durable desktop transfer — C05, F06

**Waiting for a second disconnected installation.** Read [existing evidence](evidence/C06/result.md) and execute the [sender, receiver and window steps](evidence/C06/offline.md). Two app copies under emulation on one ARM64 host passed previously. Physical transfer and native pickers remain unverified. The keyboard probe has intermittently stalled at lesson/article opening or focus changes. Record the first failing stage and rerun outcome. Inspect [CombinedProbe](src/Enlight.Desktop/CombinedProbe.cs) and actual focus before changing timing.

Run C06 for storage or session changes. In a Visual Studio C++ shell targeting x64, prepare a fresh kit before disconnecting. Use a unique output path.

```powershell
./tools/Publish-Native.ps1 -Rid win-x64 -DeploymentOnly -OfflineKit artifacts/Enlight-C06-win-x64.zip
```

Use the same kit on both machines. Record OS, CPU, WebView2, kit hash, command results and receiver digest. Compare content, pins, theme and media in writable and read-only opens. Exercise interrupted saves, recovery, Recent, Save As, Export and Import with real dialogs. Cover storage portions of T01, T02 and T18. Keep failures visible in evidence.

### H04 · Module lifecycle and SDK — H03, C06

**Manager and SDK built.** H04 passed 6/6 at the baseline. Review [ModuleDesk](src/Enlight.Desktop/ModuleDesk.cs), [Modules view](src/Enlight.Desktop/ModulesView.cs), [change planning](src/Enlight.Plugin.Hosting/ModuleChanges.cs), [desktop registry](src/Enlight.Desktop/DesktopModules.cs) and [worker proxies](src/Enlight.Plugin.Hosting/PackagedModules.cs).

- Exercise offline install, permissions, dependencies, affected nodes and lost targets, cancellation, cascading disable, re-enable, upgrade, rollback and shared-version uninstall. Verify replacement choices and migration handling. Reject unsafe or unsupported upgrades while retaining the previous lock and data.
- Save unrelated edits with a missing activity, reopen, restore the exact version and compare payload bytes and links. Confirm restricted imports run zero code. Check desktop access to installed commands, activation reason, duration and failures alongside bundled tools. The SDK command path and desktop palette need separate verification. Confirm revocation during execution and safe mode preserve device and course decisions.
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

**New workflow.** Reuse existing issue lists, node selection and focus handling. Add author-only reading-order and focus overlays at 360, 768 and 1280 px. Link diagnostics to the offending node and field, preserve pending edits and return focus predictably. Include alternatives, captions, headings, contrast, meaningful text and keyboard interaction. Create an unlabeled sample plugin control, reproduce the issue, repair and verify it clears. Compare overlays with actual keyboard and screen-reader traversal. Check delivery contains no overlay or review data. Add focused checks for source navigation and record manual observations.

### U05 · Warehouse induction rehearsal — U04

**Create the shared reference course.** Build it from blank offline with all publishers disabled. Use a safety photo, captioned demonstration, required lesson and assessment, five questions, two submissions and an 80% threshold. Save, reopen and edit. Insert a template and check focus. Suspend midway through the quiz, resume, submit three correct answers then retry with four. Expect 60% failed then 80% passed and completion only when required work is done.

Store a reproducible fixture or generator plus expected learner events and canonical content under `tests/fixtures/`. Use synthetic media with redistribution rights. Compare authored output and events, document any normalized volatile fields and preserve the same course identity for B06. Verify no publisher dependency entered the source.

## Publishing

Start with [publishing design](docs/publishing.md), [publishing code](src/Enlight.Publishing) and the S01–S08 requirements. The first release targets **SCORM 1.2 and SCORM 2004 4th Edition**, each independently switchable.

### B01 · Frozen publisher input — L01, H03, C05

**Built for built-ins.** Trace `DeskPublishing.cs` → `Snapshot.cs` → publisher SDK and [PublishCheck](src/Enlight.Plugin.Hosting/PublishCheck.cs). Freeze a single committed revision, run required validators even if unopened and include only reachable learner files. Use a spy publisher to detect private markers, unused assets and editor code. Compare source hashes before and after. Ensure unavailable required activities block the build. Integrate the installed activity path above. Run B01.

### B02 · Deterministic packages — B01, L03

**Built.** Review `PackageRules.cs`, `PackageZip.cs`, `Capabilities.cs`, `PublishReport.cs` and `ReleaseDesk.cs`. Run B02. Compare repeated ZIP hashes with fixed inputs, sorted relative paths and stable metadata. Check schema validation, invalid paths, missing references, capability mismatches, cancellation preserving old outputs and a mixed batch where a failed target leaves the successful one intact. Keep staging separate from the project.

### B03 · SCORM 1.2 — B02

**Adapter and simulator built.** Inspect [publisher](src/Enlight.Publishers.Scorm12), [schema caveats](src/Enlight.Publishers.Scorm12/Schemas/README.md) and [simulator](src/Enlight.Player/simulator). Run B03. Validate a root `imsmanifest.xml` and single SCO. Check API discovery, initialization, reads, combined lesson status, score, session time, suspend/resume, commit and exactly one finish. Test encoded lengths 4,096 and 4,097, rejected writes and truthful save status. Track metadata schema limitations for R02 and licensing for R03.

### B04 · SCORM 2004 4th Edition — B02

**Adapter and simulator built.** Inspect [publisher](src/Enlight.Publishers.Scorm2004) and [schemas](src/Enlight.Publishers.Scorm2004/Schemas/README.md). Run B04 with 1.2 disabled. Validate the edition and SCO, separate completion and success, scaled score, duration, suspend, commit, resume and exactly one termination. Test encoded lengths 64,000 and 64,001. Confirm no dependence on the 1.2 runtime. Record schema redistribution questions for R03.

### B05 · Publish wizard and release history — B03, B04, U03

**Built.** Inspect `PublishView.cs`, `Targets.cs`, `Tracking.cs` and `ReleaseDesk.cs`. Run B05 and exercise output selection in the window. Verify generic and native Moodle presets (Moodle native allows 1.2 only), upload size, worker validation, disabled targets and invalidation of stale reviews. Simulate missing API, ambiguous reads, corrupt resume, review, interrupted exit and commit failure. Inspect redacted logs. Compare a typo and a deleted bookmarked page against the explicitly deployed baseline. A later draft must leave that baseline unchanged.

### B06 · Both editions from one source — B05, U05

**Add a focused integration scenario.** Use the saved U05 fixture. Enable both publishers, produce and inspect both ZIPs, compare source hashes and replay the same graded attempt in both simulators. Check 60 then 80, scaled 0.6 then 0.8 in 2004, expected status and resume. Disable one adapter, rebuild the other and confirm no fallback or source conversion. Compare hashes around each build separately from intentional pin changes. Save a short report with inputs, output hashes and observed outcomes. Defer the full matrix.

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
