# Publishing

B01 freezes a course and B02 writes packages from it. B03 adds the [SCORM 1.2 publisher](#scorm-12) and B04 the [SCORM 2004 one](#scorm-2004-4th-edition). The publish screen (B05) is not built, so the application has no publish command yet.

## Snapshot

`Snapshot.TakeAsync` in [Enlight.Publishing](../src/Enlight.Publishing/Snapshot.cs) copies one revision and works only from the copy. It returns no snapshot when any finding is an error.

Checks, all of them every time:

- the [course rules](authoring.md#completion-scoring-and-locks), as errors, and weak theme colours as warnings;
- the validators and activity checks of the course's modules, opened or not. A course with an enabled module pin and no module check is refused;
- the learner projection and the [player contract](player-contract.md);
- every delivered file against its digest, only under `assets/originals/`.

A snapshot holds `course.json`, `theme.json`, the files the learner course and the logo use, and the delivery pages with what they import. Unused library files, the editor preview, history, presets, pins, extension data, unknown payload properties and device paths have no way in. `SourceSha256` identifies the course and theme it was taken from.

## Publisher SDK

A module contributes a [`PublisherContribution`](../src/Enlight.Plugin.Abstractions/Modules.cs): target, preset schema version, capabilities, limits, `Validate` and `Build`. `Build` receives the read-only snapshot and its own preset options and returns a [`Package`](../src/Enlight.Plugin.Abstractions/Publishing.cs): the files, the launch page and, when the target wants one, a manifest with its XML schemas. It writes nothing itself.

Only bundled modules can contribute a publisher. A publisher is application code with the rights of the application; returning files is its interface, not a sandbox.

## Packages

`Publisher.PublishAsync` in [Enlight.Publishing](../src/Enlight.Publishing/Publisher.cs) builds each target of a batch on its own from one snapshot.

Before writing, [every package](../src/Enlight.Publishing/PackageRules.cs) is checked: relative ASCII paths with one spelling each, the launch page, every course file beside it under its digest, every file a page or script loads, and the manifest at the root against the supplied schemas. Schemas and manifests resolve nothing from outside.

The [ZIP](../src/Enlight.Publishing/PackageZip.cs) has entries in ordinal order, one fixed time, no attributes and one compression level, and is read back before use. The same files and build give the same bytes.

A target is written in a staging folder in the output folder and replaces its earlier ZIP only when complete. A failure, a size limit or a cancellation leaves the earlier ZIP and its report. The report and the ZIP are moved one after the other, so a crash between the two can leave an old report; its checksum shows that.

## SCORM 1.2

[Enlight.Publishers.Scorm12](../src/Enlight.Publishers.Scorm12/Scorm12Publisher.cs) makes one SCO with a root `imsmanifest.xml`, launched at `scorm12.html`. It sets no mastery score.

- The [adapter](../src/Enlight.Player/src/scorm12/adapter.ts), on the [delivery both editions share](../src/Enlight.Player/src/delivery/tracking.ts), finds `API` above the page or its opener, writes `lesson_status`, the score, the bookmark, `suspend_data`, the session time and `exit`, and commits after page changes, submissions and outcome changes, every 30 seconds and on leaving. It says “Progress saved.” only after an accepted commit.
- Saved progress is a [compact form](../src/Enlight.Player/src/delivery/codec.ts) of the session state. The publisher counts its longest possible length and blocks a course that could pass 4,096 characters.
- Unreadable progress is not replaced until the learner chooses to start again. Review and browse modes write nothing.
- Activities drawn by a module cannot be packaged and block the build.
- The manifest is validated against the [edition's schemas](../src/Enlight.Publishers.Scorm12/Schemas/README.md). The four files travel at the root of the package. Their source states no licence; see that file before distributing.

The [simulator](../src/Enlight.Player/simulator/scorm12.html) is a stand-in LMS for one learner: it keeps the attempt, checks value types and lengths, logs calls and can refuse commits or the start. It is never in a package. Serve a package's files at a web root with `simulator/` and `dist/simulator/` of the player beside them and open `simulator/scorm12.html?sco=../scorm12.html`. The application has no command for this yet.

## SCORM 2004 4th Edition

[Enlight.Publishers.Scorm2004](../src/Enlight.Publishers.Scorm2004/Scorm2004Publisher.cs) makes one SCO with the default sequencing, launched at `scorm2004.html`. It sets no completion threshold or passing score. It references the SDK only, not the 1.2 publisher.

Its [adapter](../src/Enlight.Player/src/scorm2004/adapter.ts) uses `API_1484_11` and behaves as the 1.2 one, except:

- `completion_status` and `success_status` are separate. Success stays `unknown` until the course is complete.
- The score is also written scaled, 0 to 1. `session_time` is an ISO 8601 duration, and a finished attempt exits `normal`.
- An empty read with error 403 means no value yet.
- A course may need up to 64,000 characters of saved progress.

The manifest is validated against the [4th Edition content packaging schemas](../src/Enlight.Publishers.Scorm2004/Schemas/README.md), which travel at the root of the package. Their source states no licence; see that file before distributing.

Its [simulator](../src/Enlight.Player/simulator/scorm2004.html) opens as `simulator/scorm2004.html?sco=../scorm2004.html`. It keeps one attempt and does not clear it after a `normal` exit, as an LMS starting a new attempt would.

## Capabilities, warnings and reports

The [comparison](../src/Enlight.Publishing/Capabilities.cs) shows what each target does with completion, success, score, resume and question reports. A target without completion, or without pass or fail for a graded course, is blocked. A lost score or resume is a warning. Warnings, from any source, have to be acknowledged by code before a target is built.

Each build writes `<name>.report.json` beside the ZIP: course, revision, source checksum, publisher and version, preset ID, module pins, comparison, findings, and the package's size and SHA-256. A failed build writes `<name>.failed.json` and leaves the earlier pair.

## Known gaps

- An activity of an installed module has no learner projection, so a course using one cannot be published.
- Files are held in memory while a snapshot exists. R01 sets size limits.
- No package has been uploaded to a real LMS. The simulators are our own reading of SCORM.
- There is no build history or comparison with a deployed release (S08).
- External links written in text are not reported. The player does not make them clickable.

Run `./tools/Invoke-Checks.ps1 -Task B01` and `-Task B02`, and `-Task B03` and `-Task B04` for SCORM 1.2 and 2004 in Edge.
