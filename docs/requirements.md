# Enlight product requirements

**Draft for review · First desktop release**

The [desktop architecture](architecture.md) defines the Larik-based implementation baseline. Follow its native shell, application session, project storage, plugin isolation and test strategy. Preserve the format-independent model in D05–D07 across all publishers.

An instructional designer should be able to start with a folder of teaching materials, build a lesson and a scored exercise, test what the learner will see, and hand an LMS administrator a working ZIP. The author can do all of this on a disconnected laptop without a developer, an account or a local server to manage.

## 1. Release decisions

These are proposed defaults. Sections 2–6 define first-release gates except for publishers explicitly scheduled for later releases. Section 7 lists optional modules for later releases with their own acceptance tests. The source links distinguish existing product patterns from proposed Enlight behavior.

| Decision | First release | Reason |
| --- | --- | --- |
| Author workstation | Windows 11 x64 installer, standard-user operation after installation | Establish one support and test environment. Keep project paths portable for future macOS and Linux clients. |
| Learner device | Responsive HTML5 in current stable Edge and Chrome on Windows, Safari on iOS and Chrome on Android | Desktop-first describes the editing experience. Learners may use phones. |
| Delivery | SCORM 1.2 (default) and SCORM 2004 4th Edition as independent plugins | The administrator selects the profile supported by the target learning management system (LMS). |
| SCORM course boundary | One shareable content object (SCO) per course, with navigation inside the player | Keep the entire lesson and its assessment in one tracking session. The LMS receives a course result. |
| Ownership | Local editable project folder and separate publication ZIP | Authors can back up and transfer work without a service. The ZIP is a delivery artifact. |
| Modules | Bundled plugins enabled by default, third-party plugins installed locally | A clean installation can publish a course. Teams can remove features they do not use. |

Defer real-time collaboration, hosted accounts, a public plugin store, multi-SCO sequencing, SCORM ZIP editing, and native Adapt project import. The publishing roadmap below schedules four additional plugins. Offline authoring includes preview and package generation. Live reporting requires the configured LMS or learning record store (LRS). Standalone delivery needs neither.

## 2. Author journey

A trainer creates **Warehouse induction**, adds a safety photo and captioned demonstration, then adds a five-question assessment. The trainer marks the lesson and assessment as required, allows two submissions and sets the passing score to 80%. In preview, the trainer suspends midway through the quiz, resumes and submits three correct answers, then retries and passes with four. Before publishing, the trainer checks the recorded status in the simulated LMS. The administrator imports the resulting ZIP into a staging LMS and repeats the test.

| ID | Requirement | Observable outcome |
| --- | --- | --- |
| A01 | Provide New, Open, Recent, Save, Save As and portable project archive export/import. Include a blank project and a starter lesson. | Moving the archive to a second offline installation with matching modules preserves all media, settings and content. Report missing plugins on open. |
| A02 | Provide a resizable outline on the left, the contextual editor in the center and the live learner preview on the right. Include searchable insert, keyboard commands, undo/redo and drag-and-drop with keyboard equivalents. | An author can insert, move, duplicate and delete a block using only the keyboard. Undo restores references and selection. |
| A03 | Support course → optional nested menu groups → pages → articles → blocks → components. Create the first article and block automatically. Offer single and paired columns with explicit reading order. | Moving a page preserves its bookmark ID. Duplicating a subtree creates new IDs and remaps internal links. Paired content stacks in reading order at 360 px. |
| A04 | Bundle formatted text, image, audio, video, accordion, single-choice and multiple-response components. Provide a reusable asset library with usage counts, replacement, captions, transcripts, alt text and decorative image settings. | Replacing a shared asset updates every use. Removal identifies affected pages and requires replacement or explicit unlinking. |
| A05 | Offer a menu, next/back navigation, optional prerequisites, progress display and a theme editor for typography, colors, spacing and logo. | Switching themes preserves answers in the preview session and leaves source content unchanged. Detect unreachable required pages and circular prerequisites before export. |
| A06 | Let authors designate required activities, set their completion triggers, configure feedback, pass threshold and retry limit, and distinguish practice from graded questions. | The editor displays the exact completion rule, score calculation and expected learner outcomes and selected target reporting. Practice never changes the grade. |
| A07 | Preview with the published player at adjustable widths, including 360, 768 and 1280 px. Provide a local simulated LMS for each SCORM profile with reset, suspend, relaunch, failure simulation and a readable call log. | Authors can verify bookmark, score and status across launches without contacting a production LMS. Preview state stays separate from the project. |
| A08 | Publish through profile selection, validation, review and save. Link findings to the affected component or setting and suggest a repair. | Errors block output. Warnings require acknowledgement. A failed build preserves the previous ZIP. A separate report records the profile, module versions, findings and package checksum. |

### Assessment policy

**A09.** Every course must have at least one required activity. A content activity completes on its declared trigger, such as explicit learner acknowledgement. A graded course has one required assessment. Submission requires answers to every graded question. Award one point per fully correct answer, with exact selection for multiple response. Compare the unrounded percentage to the inclusive threshold, default 80%. Display the rounded percentage and the threshold. Reject empty assessments and invalid answer keys.

**A10.** Completion requires all mandatory activities, including a submitted graded assessment where present. Success depends on the best submitted score. Default to one submission with an author-configurable maximum of five per course attempt. Retrying preserves the best result and completed activities. Restore the remaining submissions and unfinished answers on resume. A new course attempt starts fresh. Publishers translate these results under section 5. The learner must be able to retry within the player before ending the session.

### Reuse and accessibility

**A11. Local block templates.** Save one or more blocks to a searchable library with a preview, asset copies, reading order, text alternatives and required module versions. Insert an independent copy with fresh node IDs and remapped internal links. Flag references outside the selection for repair. Show missing dependencies before insertion and allow cancellation without partial edits. Editing the original, template or copy must leave the others unchanged. This adapts [Rise block templates](https://www.articulatesupport.com/article/Rise-Creating-Sharing-and-Reusing-Block-Templates) for offline use.

**A12. Accessibility inspection.** Give authors two overlays in preview, one for the reading sequence of meaningful content and one for keyboard focus stops. Include plugin controls. Let authors jump to the source, correct the structure and replay the activity by keyboard at each preview width. Flag missing accessible names and distinguish automated findings from manual checks such as whether feedback makes sense when heard. Require plugin authors to supply an accessible example and a keyboard test. This applies [W3C guidance for authoring tools](https://www.w3.org/WAI/standards-guidelines/atag/) and [Captivate's reading and tab order tools](https://helpx.adobe.com/captivate/help/make-a-widget-accessible.html).

## 3. Local data and recovery

- **D01.** Store versioned, UTF-8 structured data, stable node IDs, relative asset references, a module lockfile and publish settings in the project. Separate recoverable work, caches, logs and preview attempts from distributable source. Exclude machine paths, credentials and installed executables from archives.
- **D02.** Save atomically. Checkpoint dirty work at least every 15 seconds under normal conditions. Show save failures persistently, retain unsaved edits and offer Save As. On restart, offer recovery with timestamp and preserve the last manual save. A second writer opens read-only or as a copy.
- **D03.** Back up before project or module data migration. Show the affected modules and allow cancellation. Validate the migrated copy before switching. On failure, reopen the original with its prior versions or in recovery mode. Never silently downgrade unknown data.
- **D04.** Keep authoring local by default. Do not require network activation, remote fonts, CDNs or telemetry. An offline build must contain all required learner assets. Explicit external reference links may open online and must be flagged in validation.

### Format-independent authoring model

**D05. One course source.** Define a versioned course schema containing stable IDs, hierarchy, content, assets, accessibility metadata, navigation, learning rules, assessment policy and namespaced component data. Components describe learner behavior through the host API. They must never depend on a publisher or store SCORM fields, xAPI verbs, cmi5 launch parameters or generated manifests in course content. The editor must support create, edit, save, reopen and local preview with every publisher disabled.

**D06. Separate settings and state.** Keep publisher presets in a separate project collection keyed by plugin ID, preset ID and schema version. Store target identifiers, mapping overrides and delivery options there. Preserve unknown presets when their plugin is missing. Keep learner identity, answers from real attempts, credentials and runtime tokens out of both course source and presets. Updating a preset must never migrate the course schema.

**D07. Shared learner behavior.** The player owns navigation, assessment and progress rules. Expose versioned events for activity completion, answer submission, score, success, suspend, resume and exit. Represent completion and success independently, with an optional score and stable activity IDs. Provide a portable state snapshot for bookmarks, responses and retries. Each adapter translates these events and encodes state for its target. For example, a completed quiz scoring 60% against an 80% threshold stays complete and unsuccessful internally even when SCORM 1.2 reports only `failed`. Cross-platform transfer of live learner attempts is outside scope.

## 4. Plugin system

**P01. Host boundary.** Keep project I/O, transactions, undo, recovery, permission enforcement, plugin resolution, diagnostics, baseline validation and the build coordinator in the trusted desktop host. Expose features through versioned extension points. Bundled and external plugins use the same public contracts. A user can disable every optional module and still open a project, inspect dependencies and restore modules.

| Extension point | Examples | Contract |
| --- | --- | --- |
| Component | Video, accordion, question | Declare author fields, validation, accessible rendering, state format, completion events and maximum saved state. |
| Assessment | Grading and retry policy | Consume responses and emit normalized score, submission and success events. Select one grading policy per assessment. |
| Theme and menu | Brand theme, tile menu | Select one theme and one navigation provider for publication. Restrict styling to the player. |
| Course extension | Glossary, progress, resources | Subscribe to scoped lifecycle events and contribute declared player regions. |
| Editor | Inspector, command, asset importer | Read a scoped snapshot and propose validated, undoable edits. Editor code stays out of learner packages. |
| Validator | Accessibility or organization rules | Return severity, stable diagnostic code, node ID and repair guidance. Cannot suppress core errors. |
| Publisher and tracking | Three SCORM editions, xAPI, cmi5, standalone HTML5 | Select one publisher per output. Only its runtime adapter can communicate with an LMS or LRS. Standalone has no external tracking. |

**P02. Manifest and SDK.** Each installable archive declares a unique namespaced ID, display name, publisher, license, semantic version, host API range, extension points, editor and/or player entry points, dependencies and conflicts, permissions, supported targets, data schema version and migrations. Validate manifests and file integrity before running code. Provide a documented SDK, schemas, example component and validator, local test host and automated contract tests. A developer must be able to add a new activity with saved state and completion reporting without modifying the core.

**P03. Scope and lifecycle.** For installed plugins, the module manager supports offline install, search, enable, disable, update, rollback and uninstall. Show installed and active versions, source, permissions, dependents and project usage. Bundled modules support individual enable and disable. Their binaries update and roll back with the application. Application settings control availability and defaults for new projects. Existing projects select a subset of available modules and pin exact versions and checksums. Local denial overrides a project request. Opening a project cannot install or authorize code automatically.

**P04. Resolution.** Resolve dependencies before activation, show the proposed changes and reject cycles, conflicts and incompatible host versions with the dependency chain. Allow separate projects to pin different versions. Activate dependencies first and deactivate dependents first. Dispose of commands, listeners and running tasks on deactivation. If a restart is needed, clearly indicate pending changes. Apply updates transactionally with D03 recovery.

**P05. Disable behavior.** Before disabling a module, list dependent modules, affected nodes and lost publish targets. Offer cancellation, replacement or explicit cascading disable. Uninstalling a shared version must warn about known affected projects. Preserve inactive configuration and opaque content through saves. Never silently omit a required activity.

| Situation | Authoring and preview | Publishing |
| --- | --- | --- |
| Unused feature disabled | Remove commands and palette items | Exclude its code and assets. |
| Referenced component unavailable | Show labeled placeholders with restore or replace actions. Allow edits elsewhere. | Block with affected node links until resolved. |
| Active theme or menu disabled | Offer an explicit replacement and preview it. | Require valid selections. |
| One publisher disabled | Hide its target from new selections. Mark saved presets unavailable. | Other valid targets remain usable. Never substitute another profile automatically. |
| Optional editor helper fails | Isolate the failure and offer restart or disable. | Allow export if no build dependency failed. |

**P06. Isolation.** Run untrusted code in restricted contexts. Broker file, network and process access with default denial. Show requested capabilities before installation and re-prompt for expanded permissions. Verify publisher signatures against trusted keys for release installs. Limit unsigned development plugins to explicit developer mode and block their use in release builds. Reject archive path escapes. Treat imported projects as data. Isolate learner components from the LMS window and mediate player events through validated messages.

**P07. Reliability.** Apply execution timeouts, attribute errors to the module and offer safe mode after a failed startup. Safe mode loads the core with optional plugins inactive. Build from a frozen project snapshot and its resolved dependencies. Include only required player code, styles, assets and notices. Identical inputs and build versions must produce the same ZIP checksum.
**P08. Restricted opening.** Open imported projects and unfamiliar project folders in restricted mode. Permit inspection of the outline, source text, dependency list and permission requests without running project-selected plugins, scripts or remote resources. Allow safe extraction of data and a return to restricted mode. Require explicit local trust before executing project-selected code. Trust cannot travel in an archive, grant plugin permissions or override P06. Explain each unavailable action. See [VS Code's extension trust model](https://code.visualstudio.com/api/extension-guides/workspace-trust).

**P09. Load modules on demand.** Discover commands and contributions from manifests without executing plugin code. Declare activation triggers for opening a supported component, invoking a command, validating or building a target. Activate only enabled modules and their necessary dependencies. Show activation reason, duration and failure in diagnostics. Always run required validators before publication, even when their panels were never opened. See [VS Code activation events](https://code.visualstudio.com/api/references/activation-events).

## 5. Publishing plugins and runtime

**P10. Publisher contract.** Each publisher declares its ID, version, target specification, preset schema, supported capabilities and limits. It receives a read-only course snapshot, resolved player assets and its own preset. It validates the target, builds in an isolated output directory and returns an artifact, diagnostics and a report identifying the source revision. No publisher may rewrite the course or require another publisher to be enabled. Shared libraries are permitted.

**P11. Publish to multiple targets.** Select one or more enabled presets and validate each against the same frozen revision. Show how each handles completion, success, scoring, resume and question reporting. Block only affected outputs when a required behavior cannot be represented. Explain optional reductions and require acknowledgement. Run valid builds independently with separate filenames and reports. Preserve previous successful artifacts on failure. Apply A08 and the build history in S08 to all outputs, omitting inapplicable fields.

### Publisher roadmap

| Plugin | Availability | Deliverable and behavior |
| --- | --- | --- |
| SCORM 1.2 | First release, default for new projects | Single-SCO LMS ZIP with combined status and the 1.2 state budget. |
| SCORM 2004 4th Edition | First release | Single-SCO LMS ZIP with separate completion and success. |
| SCORM 2004 3rd Edition | Later release | Independent single-SCO ZIP using 3rd Edition schemas, metadata, runtime rules and tests. Reject 4th Edition-only features. |
| xAPI | Later release | Web course ZIP with a documented host launch contract. Obtain actor, registration, LRS endpoint and temporary authorization at launch. Send statements with stable activity IDs and retry failed deliveries using the original statement IDs. Declare the supported xAPI version. |
| cmi5 | Later release | LMS-importable ZIP with root `cmi5.xml` and one assignable unit (AU). Honor LMS launch parameters, fetch authorization, read launch data and report session and outcome statements under the declared cmi5 specification. |
| Standalone HTML5 | Later release | Self-contained static site ZIP with `index.html`, relative assets and no LMS, LRS or external service dependency. Support local static hosting offline. Show results in the player and disclose whether browser-local resume is available. |

The editor must build every target offline. Live xAPI and cmi5 sessions require their configured services. Never embed reusable credentials in an output. Use the [xAPI specification](https://github.com/adlnet/xAPI-Spec) for statement exchange and the [cmi5 specification](https://github.com/AICC/CMI-5_Spec_Current/blob/quartz/cmi5_spec.md) for LMS launch, packaging and session rules. The generic xAPI ZIP is a web deployment convention for Enlight.

### SCORM-specific publication and runtime

S01–S07 apply to SCORM plugins. The table below covers the first two publishers. Validate 3rd Edition independently when it ships.

Conformance applies to each generated package and its running SCO. The editor produces and tests these artifacts. Passing an internal preview alone does not establish conformance.

**S01. Package.** Produce a Package Interchange File (ZIP) with `imsmanifest.xml` at the root, edition-specific namespaces, metadata, schema references and required control files. Include a default organization, one launch item referencing one SCO resource, a relative HTML launch path and an inventory of referenced files. Use unique XML identifiers and case-correct relative paths. Validate against local edition schemas and check references, launchability, unsupported assets and missing dependencies. Use default organization sequencing in 2004. Avoid conflicting LMS mastery or completion overrides.

**S02. Adapter contract.** Use the selected edition exclusively. Locate the API in supported parent and opener hierarchies with bounded traversal and exception handling. Initialize once before reading or writing. Check return values and edition-specific error codes, including ambiguous empty reads.

| Operation | SCORM 1.2 | SCORM 2004 4th Edition |
| --- | --- | --- |
| API and session | `API`, `LMSInitialize("")`, `LMSFinish("")` | `API_1484_11`, `Initialize("")`, `Terminate("")` |
| Data and persistence | `LMSGetValue`, `LMSSetValue`, `LMSCommit("")` | `GetValue`, `SetValue`, `Commit("")` |
| Outcome | `cmi.core.lesson_status` | `cmi.completion_status` and `cmi.success_status` |
| Grade | `cmi.core.score.raw/min/max` (0–100) | `cmi.score.raw/min/max` (0–100) and `cmi.score.scaled` (0–1 for this policy) |
| Bookmark and entry | `cmi.core.lesson_location`, `cmi.core.entry` | `cmi.location`, `cmi.entry` |
| Portable suspend budget | `cmi.suspend_data` up to 4,096 characters | `cmi.suspend_data` up to 64,000 characters |
| Time and exit | `cmi.core.session_time` in CMITimespan format, `cmi.core.exit` | `cmi.session_time` in ISO 8601 duration format, `cmi.exit` |

**S03. Reporting policy.** Apply the following mapping in normal learning mode. Send scores on grades only. A learner who passes the quiz early must still complete the required lesson. Respect LMS review and browse modes by keeping them read-only for attempt data.

| Learner state | 1.2 status | 2004 completion | 2004 success |
| --- | --- | --- | --- |
| Started, required work outstanding | incomplete | incomplete | unknown |
| All required work done, ungraded | completed | completed | unknown |
| All required work done, below threshold | failed | completed | failed |
| All required work done, at or above threshold | passed | completed | passed |

**S04. Persistence.** Commit after page changes, submissions, completion changes and explicit save. Also checkpoint dirty state at least every 60 seconds. On Save and Exit, store the bookmark, versioned state, current session duration and suspend exit value before committing and ending the session. On final exit use the edition's normal exit semantics. End an initialized session once, with best-effort handling of unexpected window closure. Never rely solely on unload events.

**S05. Resume.** Restore only a matching suspended attempt. Persist stable IDs, required activity progress, answers, retry count, best grade and module state. Calculate a conservative encoded size bound at publish time, including serialization overhead. Block the target if required state cannot fit and identify the largest contributors. Never truncate. If state is corrupt or incompatible, explain the issue and offer safe recovery before overwriting it.

**S06. Failure handling.** For missing API or failed initialization, show an explicit tracking error with retry and exit. On a rejected write or commit, retain pending data in memory, warn that progress may be unsaved and allow retry while the session is active. Do not confirm a successful save prematurely. Provide redacted diagnostics with operation, error code and explanation. Exclude learner identifiers, answers and raw suspend data.

**S07. LMS target presets.** Save a target name, LMS version, supported editions, optional ZIP byte limit and last verified test date locally. Provide generic profiles and a Moodle native preset restricted to 1.2, since [Moodle documents no native 2004 support](https://docs.moodle.org/502/en/SCORM_FAQ). Treat third-party players as distinct targets. Block unsupported combinations before building and oversize ZIPs before replacing an existing output. Show the largest assets and allow a deliberate target change. An unknown limit is unchecked, never a verified pass.

**S08. Republishing impact.** Keep a local record of each successful build with its course ID, release ID, target, checksum, tracking IDs, completion rules, grading settings and state schema versions. Compare against the author's selected deployed baseline, since a build may never have been uploaded. Distinguish copy edits from removed bookmarks, altered answer keys, changed thresholds and incompatible state. Flag unknown module compatibility. Require acknowledgement of tracking risks and include a staging checklist in the report. Offer a new course identity for an independent release. Never promise that replacing a ZIP preserves LMS registrations. [SCORM Cloud's versioning guidance](https://support.scorm.com/hc/en-us/articles/206163676-SCORM-Cloud-Versioning-Feature) illustrates why administrators need this distinction.

## 6. Quality and release acceptance

- **Q01. Accessibility.** Target [WCAG 2.2 AA](https://www.w3.org/TR/WCAG22/) for the bundled player and starter courses. Require keyboard access, visible focus, screen reader labels, logical reading order, reduced motion and 200% zoom support in the editor and player. Check missing text alternatives, captions, heading structure and contrast before publication. Include manual checks for meaningful alternatives and keyboard interaction. Custom content requires its own review.
- **Q02. Performance.** Proposed benchmark on a four-core Windows 11 laptop with 16 GB RAM and SSD, using 100 pages, 500 components and 500 MB of local assets. Across 20 runs, the 95th percentile must be at most 5 seconds to open an indexed project, 200 ms for a text edit to appear and 3 seconds for a warm page preview. Show progress and allow cancellation during long builds.
- **Q03. Evidence.** For each SCORM profile, retain the test package checksum, validation output, redacted runtime trace, LMS and browser versions, expected and actual results and defects. Run applicable ADL package and SCO conformance tests where available. Record unavailable tests as gaps. Require documented coverage of applicable conformance requirements, successful import and launch in SCORM Cloud and one named customer staging LMS supporting that edition before claiming support. Track results separately by profile. Make no certification claim without formal evidence.
- **Q04. Desktop implementation.** Use Larik's .NET 11 Native AOT desktop pattern with Goo, C# application services, a deterministic F# domain engine and SQLite-backed local projects. Follow the [architecture and verification plan](architecture.md) for plugin execution, replay, browser preview and release packaging. Keep all desktop dependencies out of learner packages.

| Test | Procedure and pass condition | Covers |
| --- | --- | --- |
| T01 Offline handoff | Disconnect networking, create the induction example, archive it, reopen on another matching machine, preview and build both editions. Verify no required network requests or missing assets. | A01–A08, D01, D04 |
| T02 Recovery | Force-close after an autosave, restore, then simulate disk failure and a failed migration. Verify the saved original remains readable and the recovery copy is offered. | D02–D03 |
| T03 Module removal | Disable a used quiz dependency, save unrelated edits, reopen and restore the pinned version. Compare question data and links. Confirm affected export was blocked and now succeeds. Disable one publisher and build the other. | P01–P05 |
| T04 Plugin safety | Install the SDK example offline. Test a dependency cycle, tampered archive, denied file request, hung validator and startup crash. Verify clear diagnostics, recovery and no unauthorized writes. Build twice and compare checksums. | P02–P07 |
| T05 Package | Validate both ZIPs, import and launch each in both test systems. A wrong namespace, nested manifest or missing file must fail local validation. | S01–S02, Q03 |
| T06 Outcomes | Exercise every S03 row. With two submissions allowed, score 3/5 then 4/5 at 80%. Verify 60 then 80, scaled 0.6 then 0.8 in 2004, and failed then passed. Check the LMS record after exit. | A09–A10, S03 |
| T07 Resume | Suspend midway, relaunch, finish and exit. Verify location, answers, retries, time format, exactly one termination per session and no progress leakage into a fresh attempt. Verify review leaves scores unchanged. | S02–S05 |
| T08 Limits and errors | Test each encoded budget at the limit and one character over. Simulate missing API, corrupt state and commit rejection. Check recovery, warnings and redaction. | S04–S06 |
| T09 Usability | Complete the example by keyboard, review with NVDA on Windows and VoiceOver on iOS, inspect responsive layouts and record benchmark results. | A02–A07, Q01–Q02 |
| T10 Reuse | Insert the same paired block twice offline. Change one copy, delete the original and reopen. Check independent IDs, media, internal links and text alternatives. Cancel an insertion with a missing dependency and verify no change. | A11 |
| T11 Accessible interaction | Inspect an accordion and quiz at 360 and 1280 px. Compare the overlays to actual keyboard and screen reader behavior. Remove a button name, locate the finding and repair it from the editor. | A12, Q01 |
| T12 Trust and activation | Import a project referencing an installed test plugin. Confirm zero plugin executions before trust. After trust, invoke one command, verify unrelated modules stay idle and run an unopened required validator during publish. | P08–P09 |
| T13 Target checks | Try 2004 against native Moodle and verify a block. Build 1.2 at the configured size limit, then lower the limit by one byte and verify the previous output remains intact. | S07 |
| T14 Update rehearsal | Suspend in release A. Build an unpublished draft, then compare a typo fix and a deleted bookmarked page separately against A. Verify different risk reports. In the simulator, restore the first and handle the missing bookmark safely in the second. | S05, S08 |
| T15 No publisher | Disable all publishers. Create, edit, preview, save and reopen a graded course. Verify scoring and navigation still work. Re-enable a publisher and recover its saved preset without editing the course. | D05–D07, P10 |
| T16 Shared source | Hash the course data and assets. Publish to both initial targets together, replay the same learner actions and compare internal outcomes and edition-specific reports. Switch presets and repeat with one invalid target. Confirm unchanged source hashes, identical source revision IDs and successful independent output for the valid target. | D05–D07, P10–P11 |
| T17 Native desktop | Install the published Windows x64 build offline. Exercise outline, palette, editor and preview with keyboard and screen reader at two display scales. Verify focus returns to the selected block and preview uses the packaged player assets. | A02, A07, Q01, Q04 |
| T18 Transaction recovery | Interrupt an asset import and a quiz move before and after commit. Reopen, replay from a checkpoint and compare nodes, asset references and IDs with the last committed revision. Verify a stale preview cannot supersede a newer one. | D01–D05, Q04 |
| T19 Module execution | Exercise equivalent bundled and installed contributions. Force a worker timeout and containment failure. Confirm no unrestricted execution, no partial registration and continued use of the editor. Inspect the learner ZIP for private records and desktop code. | P01–P07, P10, Q04 |

### Additional publisher release tests

Run T15–T16 against each new publisher when available. Retain the artifact checksum, target version, redacted test results and environment details for each release.

| Plugin | Required scenario before release |
| --- | --- |
| SCORM 2004 3rd Edition | Disable the 4th Edition plugin. Validate the output against 3rd Edition schemas, reject an invalid edition marker and repeat T05–T08 for this edition under Q03. |
| xAPI | Launch against a test LRS. Verify actor, activity, registration, score, completion and success. Interrupt delivery and retry. Confirm a single stored statement per event and no embedded credentials. |
| cmi5 | Import into a compatible LMS, launch with a fresh registration, verify authorization, initialized, completed, passed or failed, and terminated statements in the correct session. Check LMS satisfaction against the configured moveOn rule. Reject invalid launch parameters. |
| Standalone HTML5 | Extract and serve locally with internet access blocked. Complete the course and verify media, navigation, assessment and results without external requests or LMS API discovery. Check the disclosed resume behavior with browser storage unavailable. |

## 7. Optional modules after the first release

These are deferred. Each module must satisfy P01–P09, work offline and pass its own scenario before release. The order favors capabilities that build on the existing editor and publishing contracts.

### Next priorities

| Module and inspiration | Proposed behavior | Acceptance scenario |
| --- | --- | --- |
| M01 Module profiles · [VS Code profiles](https://code.visualstudio.com/docs/configure/profiles) | Save and exchange named sets of module IDs, versions and non-sensitive settings, such as Essentials, Assessment and Accessibility Review. Preview changes and dependency conflicts. Exclude binaries, trust decisions and permissions. Apply to new projects by default. | Import Assessment offline with one missing plugin. Show the missing version, allow cancellation and leave existing project locks untouched. |
| M02 Question banks · [Storyline draws](https://www.articulatesupport.com/article/Storyline-360-Drawing-Slides-from-a-Question-Bank) | Draw a specified count without replacement by topic. Allow fixed questions. Store selected IDs and option order for the course attempt, including retries. Validate supply and suspend budget before publication. | Draw two safety and three equipment questions. Resume after question two and retry with the same five in the same order. Reject a pool with only two eligible equipment questions. |
| M03 Question reporting · [Storyline LMS reporting](https://www.articulatesupport.com/article/quiz-data-sent-to-an-lms-in-articulate-storyline) | Let the author opt into per-question SCORM interactions. Preview exactly which fields leave the player. Map question and submission IDs, response, result and latency by edition. Omit question descriptions in 1.2. Default to aggregate reporting. | Submit twice and verify distinct submission records without duplicates on resume. Simulate unsupported interaction fields and warn while retaining aggregate score and completion. Confirm zero interaction writes when disabled. |
| M04 Offline review · [Review 360 comments](https://www.articulatesupport.com/article/Storyline-360-Using-Integrated-Review-360-Comments) | Export a read-only review snapshot for the desktop viewer. Reviewers return a comments file anchored to release and node IDs. Support replies, resolution and stale comment review. Keep comments and reviewer details out of learner builds. | Merge two reviewers' files after moving one block and deleting another. Attach the moved thread, flag the orphan and import the files again without duplication. |

For M01, switching the default profile affects only subsequently created projects. To apply a profile to an existing project, show the modules being enabled, upgraded or disabled and the affected content. Require an explicit apply action and use the same backup, permission and rollback rules as individual module changes.

### Larger authoring extensions

**M05. Branching practice.** Combine [H5P branching scenarios](https://h5p.org/branching-scenario) with a [Storyline-style course map](https://www.articulatesupport.com/article/Storyline-360-Using-Story-View). Start with a single ungraded scenario component containing decisions, feedback and multiple endings. Keep its paths inside the player. Reaching any designated ending completes that component once. Show unreachable nodes, broken choices and paths without an ending. Provide a keyboard-operable list equivalent to the map. Test a safety drill with two endings, suspend after a choice and confirm both paths can independently reach course completion without visiting the other branch.

**M06. Translation workflow.** Follow the [Rise XLIFF workflow](https://www.articulatesupport.com/article/Rise-360-Manually-Translate-Your-Content) with stable segment IDs for content, feedback, alt text and player labels. Let authors map caption files and media per locale. Require plugin schemas to identify translatable fields for localized output. Detect stale sources, missing translations and damaged placeholders before applying imports. Publish one ZIP per locale with its own language metadata and course identity. Test an offline round trip after moving a block and editing one source string. Restore unchanged translations, flag the stale one and verify the original course and answer keys remain intact.

## 8. Design sources and open decisions

The [Adapt Framework](https://github.com/adaptlearning/adapt_framework) and its [course structure guide](https://github.com/adaptlearning/adapt_framework/wiki/Framework-in-five-minutes) informed the responsive hierarchy. Adapt's [plugin guide](https://github.com/adaptlearning/adapt_framework/wiki/Developing-plugins) and [Spoor tracking extension](https://github.com/adaptlearning/adapt-contrib-spoor) informed the separation of components, themes, menus, extensions and tracking. Enlight adds desktop recovery, project-level version pins and a separate editor extension API. This proposal assumes independent implementation and no Adapt code reuse or binary compatibility.

Use the [SCORM packaging overview](https://scorm.com/scorm-explained/technical-scorm/content-packaging/), [runtime field reference](https://scorm.com/scorm-explained/technical-scorm/run-time/run-time-reference/), [SCORM 1.2 developer cookbook](https://scorm.com/wp-content/assets/cookbook/CookingUpASCORM_v1_2.pdf) and [ADL 2004 4th Edition test suite](https://github.com/adlnet/SCORM-2004-4ed-Test-Suite) when preparing test fixtures. The applicable edition's normative specification takes precedence over summaries.

Before release planning, confirm the first customer LMS and edition, any upload size limit, whether macOS must ship alongside Windows, and who can approve third-party plugin signing keys. If customers need separate LMS results per lesson, revisit the single-SCO decision before implementing tracking.
