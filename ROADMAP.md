# Enlight product roadmap

Enlight is an offline-first desktop tool for building learning courses. The proposed direction is **Markdown for authored prose, structured data for learning interactions, and independent modules for delivery**. A formatting toolbar and live learner preview make Markdown usable without memorizing its syntax. A separate rich text editor is out of scope.

This roadmap ranks product investments. The [implementation plan](IMPLEMENTATION-PLAN.md) controls task status and release gates. [REMAINING.MD](REMAINING.MD) describes the current handoff. New IDs below are proposals. Existing X and Y IDs refer to the plan and retain their dependencies.

## Release boundary

The first release targets SCORM 1.2 and SCORM 2004 4th Edition. The desktop already supports structured lessons, basic formatted text, media, templates, quizzes, preview, module management and offline Help. Both publishers have local simulator coverage. The next release gate is the C06 handoff between two disconnected machines.

- Finish the outstanding first-release work through U05 and B06. Preserve the ability to author, save, reopen and preview with every publisher disabled.
- Qualify accessibility and performance in R01, real LMS behavior in R02, and installation and recovery in R03. R04 verifies the finished candidate.
- Keep the new roadmap separate from that qualification baseline. Schedule these features for subsequent releases unless the first-release scope is explicitly revised. All X01–X04 and Y01–Y06 tasks start after R04.

## Recommended priorities

Rank indicates product value. Dependencies determine build order. The first useful Markdown milestone combines MD01–MD03 so authors can immediately compare source and learner output.

| Rank | Investment | First useful outcome | Relative effort |
| --- | --- | --- | --- |
| 1 | MD01–MD03 · Markdown foundation, editing and rendering | Edit a lesson with a toolbar and see the same result in preview and both SCORM editions | High |
| 2 | AUTH01 · Global search and replace | Find a term across lessons, inspect each match and undo a replacement batch | Medium |
| 3 | MD05 · Markdown import and export | Turn an existing training manual into an editable course with managed images | Medium–high |
| 4 | QA01 · Course Health | Find issues in one place and jump directly to the affected field | Medium |
| 5 | AUTH02 · Whole-course templates | Start from an approved course structure, theme and assessment policy | Medium |
| 6 | X02 · Standalone HTML5 | Deliver an offline-capable static site without an LMS | Medium |
| 7 | Y02 · Question banks | Draw questions by topic and preserve the draw across retries and resume | Medium–high |
| 8 | AUTH03 · Version history | Compare named checkpoints and restore an earlier revision safely | Medium–high |
| 9 | I03 · Image hotspots | Explore a diagram using pointer, keyboard or an equivalent text list | Medium |
| 10 | I10 · Interactive video | Pause for a question, resume accurately and retain progress | High |

**Status.** Built as switchable modules and checked headlessly: MD01–MD03, MD05, AUTH01–AUTH03, QA01, X02, Y02, I01–I03, I10, MD04, MD06, MEDIA02, QA02 and AUTH04. Then, at the owner's request and ahead of the release boundary above: QA03–QA05, MEDIA01, MEDIA03, ASMT01, ASMT02, DESIGN01, DESIGN02, I04, I05, I07–I09, I11, I12, AUTH05, AUTH06, LEARN01, LEARN02, MOD01, Y01, Y03–Y06, I06, AUTH07, X01, X03, X04, PDF handouts and CSV, Moodle XML and QTI question import. None of it has been checked in a native AOT publish or by hand in the desktop app. Narration and screen recording have not been tried by a person. xAPI and cmi5 have met only a stand-in store, and SCORM 3rd Edition no real LMS. Word and PowerPoint import and the rest of this roadmap are not done.

### Extension and library delivery

| Item | Available | Boundaries |
| --- | --- | --- |
| MOD02 | Version 1 activity editor panels, property ordering, hints and author-triggered text transformations. Existing package verification, worker and permissions apply. | This is the first extension contract. Introduce additional provider types below with their first concrete consumers. |
| MOD03 | Starter activity generator, sample course fixture, lint, sandbox console, compatibility report and signed offline organizational catalogs. | One publisher per catalog. Discovery and installation are explicit. |
| MEDIA04 | Local licensed stock collections, reusable icons, image preview, path-only SVG conversion to PNG, searchable attribution and rights. | Authors supply files and credits. No online provider is configured. |
| TEAM01 | Shared folder revisions for assets, block templates and article layouts. Compare before pinning, detect version conflicts and use local copies offline. | A Git working copy can host the folder. Synchronization with a remote remains under the team's Git client. |

See [SDK commands](docs/module-sdk.md#developer-workflow-mod03) and [library workflows](docs/authoring.md#asset-sources-and-shared-libraries). E01 covers editor contracts, library toggles, media safety and pinning. The [SDK rehearsal](tools/Test-ModuleSdk.ps1) checks package development and catalog verification. Manual desktop, native AOT and multi-machine qualification remain open.

## Markdown design

### Storage and compatibility

Keep the course hierarchy in the [project model](docs/project-format.md). A course contains optional groups, lessons, articles, blocks and components. Markdown belongs in text-bearing fields. Assessment keys, completion rules, learner state, prerequisites, asset ownership and module locks remain typed records. A Markdown heading inside a component never silently reorganizes the outline.

Today [TextData](src/Enlight.Contracts/Learner.cs) carries text, summary and detail under `org.enlight.text`. The [current formatter](docs/authoring.md#formatted-text) understands emphasis, paragraphs and simple lists. Preserve those semantics for existing courses. The proposed versioned author payload below illustrates how to extend that component without changing its ID.

```json
{
  "moduleId": "org.enlight.text",
  "schemaVersion": 2,
  "payload": {
    "dialect": "enlight-markdown-v1",
    "text": "## Before entry\n\nWear **protective footwear**.",
    "summary": "Why does this matter?",
    "detail": "Read the posted requirements for each zone."
  }
}
```

- Store UTF-8 source as the editable representation. Parse trees, indexes, rendered output and source maps are derived and rebuildable. Never persist SCORM-specific values in the Markdown.
- Start with text bodies and disclosure details. Keep titles, disclosure headings, choice labels and alternative text plain. Introduce formatted prompts, feedback and accordion bodies only after defining field-specific rules.
- Read existing schema 1 courses unchanged. Offer a conversion preview with a diff, preserve stable IDs and links, and create a recoverable checkpoint. Opening or cancelling must never rewrite the project. Test literal punctuation, existing lists, disclosures and text that would acquire new meaning.
- Commit schema changes and content together through project transactions. Preserve unknown data. If a required dialect or extension is unavailable, retain its source, identify the affected node and block outputs that would lose meaning.

### Editing experience

| Mode | Author experience |
| --- | --- |
| Split, default | Edit Markdown beside the live learner preview. Selecting content in preview locates its source component. |
| Source | Expand the editor for long passages. Show syntax highlighting, line diagnostics and a formatting toolbar. |
| Preview | Inspect learner output at Fit, 360, 768 and 1280 px with the current attempt intact. |
| Focus | Hide secondary panes while writing. Escape restores the previous layout, selection and scroll position. |

The toolbar should offer headings, bold, italic, strikethrough, links, lists, quotes and code. Add table and callout tools with MD04. Each command edits source, preserves selection where practical and produces one undo step. Use Ctrl+B, Ctrl+I and Ctrl+Shift+K for bold, italic and links after checking key conflicts. Keep Ctrl+K for Enlight commands, Ctrl+S for save, F1 for Help and F6 for preview. Provide a searchable action for every toolbar command.

### Dialect and safe rendering

Use a documented CommonMark subset with selected GitHub Flavored Markdown extensions. Freeze examples and expected output for each dialect version. Avoid promising full compatibility with either specification.

| Stage | Syntax | Rendering rules |
| --- | --- | --- |
| Core | Paragraphs, headings, emphasis, strong text, strikethrough, quotes, ordered and unordered lists, thematic breaks, inline and fenced code, links | Use semantic elements. Nest headings beneath the surrounding course heading. Treat code as literal text. |
| MD04 | Tables, task lists, callouts, footnotes, definition lists, code highlighting | Require table headers, keyboard-accessible references, readable narrow layouts and text labels for callouts. Task lists are illustrative unless backed by a structured activity. |
| MD06 | Course links, managed images and component references | Resolve stable IDs, validate ownership and permissions and report broken references at the source span. |
| Optional later | Mathematics and Mermaid diagrams | Bundle renderers locally. Limit input and execution, require accessible alternatives and reject active or externally loaded content. |

Disable raw HTML, scripts, arbitrary frames and automatic remote embeds. Validate link schemes and destinations. Never fetch remote content while parsing, importing or previewing. Keep author-only metadata, private paths, notes, credentials and unpublished fields outside the [learner projection](src/Enlight.Application/LearnerProjection.cs).

Parse once in the authoring pipeline and project only allowlisted semantic content into the versioned [player contract](docs/player-contract.md). Prefer the same TypeScript renderer for preview, standalone and SCORM. Keep source mapping in the editor. Use safe DOM construction, theme tokens and bounded input sizes. Compare results across preview and packaged players with shared fixtures.

### Reuse Larik deliberately

Use the [pinned Larik revision](https://github.com/dodyg/larik/tree/3682178c654e6845ea37c9014ed1756a4a1102b4) and [porting rules](docs/larik-reuse.md#porting-rules). Evaluate these candidates before porting.

| Larik source | Proposed use in Enlight |
| --- | --- |
| `src/Larik.Markdown/Parser.cs` and `Analysis.cs` | Adapt the Markdig configuration, syntax traversal, UTF-8 checks, diagnostics and source mapping. Exclude manuscript directives and citation rules. |
| `src/Larik.Editor/Formatting.cs` and `src/Larik.Desktop/FormatBar.cs` | Reuse selection transformations and toolbar patterns where compatible. Bind them to Enlight drafts, focus and undo. |
| `src/Larik.Markdown/OutlineText.cs`, `Counts.cs` and `WordCounter.cs` | Evaluate for visible text extraction, indexing, statistics and learning-duration estimates. |
| `src/Larik.Markdown/RestrictedYaml.cs` | Evaluate bounded metadata parsing for explicit imports. Accept only documented course metadata. |
| `src/Larik.Assets/Cropping.cs` | Evaluate non-destructive crop and rotation for managed media. Retain the original bytes. |

Check Native AOT compatibility, package licenses and tests before adopting a dependency. Keep the build independent of a Larik checkout. Preserve MIT notices and record source blobs and changes in [the port register](docs/ports.md). Adapt browser rendering and course-specific behavior in Enlight.

### Markdown modules

| Module | Proposed default | Responsibility |
| --- | --- | --- |
| Markdown Core | Required | Version handling, parsing, source spans, safe projection and compatibility checks |
| Editor, Preview | On independently | Formatting assistance and author preview controls. Keep plain source access and required delivery rendering available. |
| Import, Export | On independently | Convert documents into reviewable course changes and export portable content |
| Tables, Callouts, Code | On independently | Editing tools and insertion commands for supported extensions |
| Linter | On | Optional writing and accessibility guidance with source locations. Mandatory safety checks always run. |
| Mathematics, Diagrams | Off independently | Local rendering and author assistance for specialized content |

Honor device blocks, new-course defaults, course selections and safe mode. Disabling authoring assistance hides its commands without changing stored source. Preserve rendering needed by existing content or report an explicit missing dependency before publication.

## Markdown implementation sequence

| ID | Depends on | Deliverable and focused acceptance check |
| --- | --- | --- |
| MD01 · Foundation | Existing text model and Larik review | Specify `enlight-markdown-v1`, parser limits, diagnostics, schema compatibility and source spans. Check Unicode, malformed input, literal HTML, legacy syntax and unchanged reopen. |
| MD02 · Editor | MD01 | Add source editing, toolbar, shortcuts, highlighting, split and focus modes. Format a selection, undo, redo, autosave, recover and confirm exact source and selection. |
| MD03 · Shared rendering | MD01, integrate with MD02 | Extend the learner contract and render in the shared player. Compare semantic output at three widths and in both SCORM ZIPs. Check theme changes preserve the attempt, unsafe links stay inert and private data stays out. |
| MD04 · Extensions | MD03 | Add tables, task lists, callouts, footnotes, definition lists and code highlighting incrementally. Test narrow tables, accessible labels, unique reference IDs and safe fallback. |
| MD05 · Import and export | MD02, MD03, managed asset services | Start with one document, then ordered folders. Preview the outline and assets. Verify cancellation, failed writes, duplicated filenames and a supported round trip. Add MD04 syntax as it becomes available. |
| MD06 · Course references | MD03, MD05, module registry | Resolve internal links, assets and fenced component directives. Rename, move, duplicate and insert a template. Verify ID remapping, validation, missing-module recovery and unchanged scoring. |

### Import and export contract

Use the following mapping only during an explicit import. Show the proposed structure, unsupported syntax, missing files and generated IDs before committing. An author can revise the mapping or cancel without changing the project.

| Markdown input | Proposed result |
| --- | --- |
| First H1 | Course title, with filename fallback when absent |
| H2 | Lesson |
| H3 | Article within the current lesson |
| H4 and deeper | Local prose headings |
| Horizontal rule | New block within the article, outside code fences |
| Paragraphs, lists and other prose | Markdown text component |
| Local image | Copy into the managed library, retain alt text and link by asset ID |
| Restricted YAML front matter | Allowlisted title, language, description and tags |
| Registered component directive | Reference a structured component after schema and dependency checks |

Create the default lesson, article and block when the document omits levels. Never drop introductory text. Require deterministic folder order and reject escaping paths. Preserve unresolved directives as editable source with a diagnostic. Never install code or grant permissions during import.

```markdown
# Warehouse induction
## Safety equipment
Read the posted requirements before entering the warehouse.

### Required equipment
- Helmet
- Protective footwear

> [!WARNING]
> Follow the site instructions for the marked crossing.

## Emergency procedures
[Review equipment](enlight://lesson/550e8400-e29b-41d4-a716-446655440000)
```

The example should produce two lessons and retain the introductory paragraph before the first H3. The illustrative link needs a matching stable ID or an explicit mapping. Under MD06, support `![Crossing](asset://<asset-id>)` and `:::component type="flashcard" id="<node-id>"` followed by a closing `:::`. Keep activity data, responses and scoring outside the prose.

Export readable Markdown with relative asset paths. For lossless structured round trips, offer a companion manifest with IDs, ordering and typed component data. Report unsupported conversions before export. Keep the existing Enlight archive as the full editable backup.

## Phase A · Everyday authoring

Start with the Markdown milestone above. Build the following tools on the same source locations, course commands and asset references. The phases group related work. A high-priority item such as X02 can ship independently when its dependencies are ready.

| Proposal | Author workflow | Acceptance check |
| --- | --- | --- |
| AUTH01 · Search and replace | Extend [CourseIndex](src/Enlight.Search/CourseIndex.cs) with scope by lesson, field, language and component type. Preview matches in context and select replacements. | Skip IDs, answer keys, destinations and code by default. Reject stale matches, jump to a source span and undo the batch in one action. |
| AUTH02 · Course templates | Expand block and article reuse to complete courses with structure, theme, assets, assessment settings and module requirements. Preview before creating. | Create two independent courses. Remap internal references and exclude grants, history, private notes and learner data. Report missing modules. |
| AUTH03 · Version history | Name a checkpoint, compare outline, prose, settings and media changes, then restore a revision. Keep autosave recovery separate. | Preserve referenced assets and project identity. Create a pre-restore checkpoint. Leave published artifacts untouched. |
| AUTH04 · Course statistics | Show word count, estimated reading time, media duration and practice time per lesson and course. Expose assumptions. | Exclude Markdown punctuation and private fields. Distinguish unknown durations and alternative paths from required time. |
| AUTH05 · Cross-course clipboard | Copy a subtree, inspect dependencies and resolve conflicting asset names or external references before pasting. | Remap IDs, reuse identical media, avoid carrying trust settings and undo the whole paste. |
| AUTH06 · Writing assistance | Offer offline spelling, grammar and terminology checks with course dictionaries and locale-specific exclusions. | Ignore code and URLs. Explain each suggestion and let authors accept, dismiss or undo it. |
| AUTH07 · Local course catalog | Browse courses by tags, owner, language, review date and status. Show overdue reviews and missing folders. | Rebuild the catalog from local sources without editing courses or exposing private metadata to learners. |

### Quality and diagnostics

- **QA01 · Course Health.** Combine existing validation results in a dashboard grouped by severity, lesson and target. Start with broken references, missing assets, unavailable modules, unreachable lessons, impossible pass conditions and resume-size limits. Show the cause, suggested fix and direct navigation. Recheck edited items. Keep mandatory validation active when the dashboard is disabled.
- **QA02 · Accessibility review.** Add checks for missing alternatives, captions, heading order, link labels and contrast. Include a manual checklist for keyboard order, screen readers, zoom and motion. Separate automatic findings from judgments requiring a person. A clean report alone cannot establish WCAG conformance.
- **QA03 · Preview comparison.** Show phone, tablet and desktop widths side by side using the same content revision. Let authors reproduce a learner path without updating the real attempt. Flag overflow and compare theme variants.
- **QA04 · Package inspection.** Inspect manifest, launch entry, missing files, runtime calls, tracking limits and target-specific warnings. Replay representative completion, failure, suspend and resume cases in the simulator. Keep real LMS evidence separate.
- **QA05 · Editorial consistency.** Detect inconsistent terms, stale translations, empty instructions and duplicate titles. Check local links offline. Make external URL checks a separate, explicitly initiated operation.

### Media tools

1. **MEDIA01 · Image editor and optimizer.** Evaluate Larik's crop controls. Add crop, rotate, resize, compression and before/after size estimates. Preserve originals and record reversible edits. Generate target-specific derivatives during publishing. Verify that reverting one use leaves other uses intact.
2. **MEDIA02 · Audio and captions.** Record narration, trim and normalize audio, edit timed transcripts and import/export WebVTT. Support keyboard scrubbing and validate timing against the selected media.
3. **MEDIA03 · Screen and video tools.** Add screen capture, trim and poster selection. Warn before edits invalidate captions or interaction cues. Preview the result and let the author cancel without changing the source.
4. **MEDIA04 · Asset sourcing.** Provide reusable icons, sanitized SVG, licensed stock media and local collections. Track attribution, license constraints and offline availability. Require explicit action for online searches and downloads.

## Phase B · Interactive learning

Add each interaction as a separately switchable component with structured data, an editor, a learner view, validation and a Help example. Reuse Markdown for instructions and feedback. Define completion, scoring, keyboard behavior and resume state before adding an interaction to a publisher.

| ID | Component | First usable behavior |
| --- | --- | --- |
| I01 | Tabs | Navigate labeled panels by keyboard, preserve the active panel and support optional visit requirements. |
| I02 | Flashcards | Flip a card, mark confidence and revisit difficult cards. Announce each side to screen readers. |
| I03 | Image hotspots | Place labeled regions using relative coordinates. Offer an equivalent text list and preserve visited regions across resizing and resume. |
| I04 | Timeline | Present ordered events with dates, media and an accessible chronological list. |
| I05 | Process steps | Walk through a procedure with back, next and an optional completion rule. |
| I06 | Carousel | Browse captioned items with explicit controls and a position indicator. Keep automatic motion off by default. |
| I07 | Matching | Pair items through selection or dragging. Preserve stable pair IDs when shuffled. |
| I08 | Fill in the blanks | Specify accepted answers and case, whitespace and locale rules. Explain mismatches. |
| I09 | Ordering | Reorder steps using move controls or dragging. Announce position changes and support retry. |
| I10 | Interactive video | Start with managed local video. Pause at timed cues for questions, feedback or links. Define seek and replay behavior. Resume without scoring twice. |
| I11 | Glossary | Define terms once, link from prose and open accessible definitions without losing reading position. |
| I12 / Y05 | Branching scenarios | Edit decisions and outcomes visually or by keyboard. Validate paths and complete through either ending after resume. Use the planned Y05 implementation. |

Remaining candidates include guided software simulations (I17) and isolated coding exercises (I18). Require an execution isolation design before accepting learner code.

### Additional interaction delivery

Batch 1 covers I14, I15, I16 and I27. Batch 2 covers I13, I19, I21 and I29. See [authoring instructions](docs/authoring.md#interactive-components). Each entry is an independently switchable built-in editor tool with a shared learner renderer. Focused checks use the headless editor and the browser at 360 px, including a round trip through the SCORM suspend codec. The combined Release run passed 9/9 checks (eight interactions and the I06 carousel regression). An incomplete attachment displays a repair note in preview. Native deployment and real LMS qualification remain separate.

| ID | Component | Implemented behavior and verification |
| --- | --- | --- |
| I14 | Before and after | Two described images with a draggable range control. Verified pointer dragging, keyboard adjustment and restored divider position. |
| I15 | Downloadable resources | Managed PDF, TXT, DOCX, XLSX and PPTX files. Verified PDF archive recovery, a browser download, suggested filename and tracking of requests. |
| I16 | Interactive checklist | Independent tasks and live totals. Verified partial progress survives resume and checking every task completes the activity. |
| I27 | Reveal cards | Keyboard-operated prompts, separate disclosures and visit tracking. Verified formatted Markdown and the revealed answer survive resume. |
| I13 | Interactive diagrams | Labeled nodes, directed connections and selectable explanations. Verified keyboard navigation, restored selection and completion after visiting all nodes. |
| I19 | Drag and drop zones | Drag items or select a destination. Verified an incorrect placement, resumed assignments and corrected the answer by dragging. |
| I21 | Image sequencing | Authors define the correct order. Verified keyboard reordering, accessible pictures and resuming the solved sequence. |
| I29 | Interactive data charts | Signed bar values, annotations and a data table. Verified restored bar selection and keyboard exploration through the table. |

## Phase C · Professional course development

### Assessment and learner experience

| Workstream | Scope and evidence |
| --- | --- |
| Y02 / M02 · Question banks | Tag by topic, difficulty and objective. Configure randomized draws, check supply, preserve draws on retry and resume, and measure worst-case saved state for each target. |
| ASMT01 · Assessment designer | Add sections, randomization, timing with accommodations, weights, partial credit, hints and remediation. Simulate boundary scores, timeouts and repeat attempts before publishing. |
| ASMT02 · Question types | Add true/false, numeric tolerance, short answers, image responses and categorization. Separate graded items from practice, surveys and Likert scales. Define which responses require human review. |
| Y03 / M03 · Question reporting | Make per-item reporting opt-in. Map stable IDs, responses, results and repeated submissions to supported targets. Verify aggregate fallback and disclose omitted fields. |
| LEARN01 · Course map | Visualize prerequisites, objectives, conditional paths and gaps in coverage. Share graph validation with Y05. Provide an equivalent outline editor. |
| LEARN02 · Learner tools | Add configurable navigation, search, bookmarks, personal notes and personalized paths. Explain persistence and privacy when storage is unavailable or limited. |

### Design, teamwork and localization

- **DESIGN01 · Brand kits.** Extend themes with approved palettes, licensed fonts, spacing, covers and reusable layouts. Preview a theme gallery in light and dark modes. Check contrast and font redistribution. Scope any custom CSS to the learner view and restrict external resources.
- **DESIGN02 · Certificates.** Design printable completion records with course, date and permitted learner fields. Distinguish locally generated certificates from verified LMS records.
- **Y04 / M04 · Offline review.** Exchange comments and approvals against a specific revision. Merge the same file twice without duplication. Resolve moved and deleted targets explicitly. Exclude discussion and reviewer identity from output.
- **TEAM01 · Shared libraries.** Version approved assets, layouts and templates. Preview updates and pin versions for reproducible builds. Explore optional Git synchronization with explicit conflict resolution after local checkpoints and review exchange work reliably.
- **Y06 / M06 · Translation.** Export and import XLIFF using stable segments. Protect Markdown structure, placeholders and answer keys. Flag stale translations, support localized media and verify independent locale identities.

### Import and reuse

Follow MD05's preview, mapping, validation and cancellation workflow. Stage conversion locally, display omissions and preserve the original file. Never execute imported scripts, macros or embedded packages.

| Priority | Sources | Expected result |
| --- | --- | --- |
| First | Markdown, Word, PowerPoint | Map headings, slides, notes and media into an editable outline. Let authors exclude presenter notes. |
| Next | CSV, Moodle XML, QTI | Map supported questions, feedback and scores into banks. Report unsupported grading rules per item. |
| Later | HTML, PDF, H5P, Adapt projects | Extract supported content, show uncertain reading order and map known interaction types. Require review of lossy conversions. |
| Inspection | Existing SCORM archives | Inspect metadata, launch structure and reusable permitted assets. Explain why an archive cannot guarantee recovery of its original authoring model. |

### Independent delivery modules

Keep every publisher independently selectable. Each receives a validated learner projection, declares capabilities and reports incompatible components before writing files. Never rewrite the course to accommodate a target.

| Plan ID | Publisher | Qualification target |
| --- | --- | --- |
| X01 | SCORM 2004 3rd Edition | Own schemas, settings and launch checks. Reject mismatched manifests and test with 4th Edition disabled. |
| X02 | Standalone HTML5 | Self-contained static site with local media and no tracking requests. Verify local hosting and results with browser storage disabled. |
| X03 | xAPI | Pin the specification and host launch contract. Use temporary authorization, stable statement IDs and retries without duplicate statements. |
| X04 | cmi5 | Validate course structure, assignable unit launch, authorization, session order and satisfaction in a compatible LMS with X03 disabled. |

Further exports include a printable PDF, EPUB, Word handout, PowerPoint deck, searchable static website and QTI, Moodle XML or CSV question sets. Define an explicit fallback for each interactive component. Keep answer keys out of learner handouts and label instructor exports clearly.

## Phase D · Optional assistance and ecosystem

### AI and speech services

Keep providers disabled by default. Start with selected text and a local provider. Show the proposed change as an editable diff and apply accepted changes through ordinary undoable commands. Remote processing requires explicit approval of the provider and data sent. Exclude credentials, private notes and unrelated course content. Cancellation or service failure must leave the course usable offline.

- **AI01** generates an outline from a brief or imported document and suggests objectives, questions, distractors and feedback for author review.
- **AI02** rewrites selected prose for clarity or reading level, proposes translations and checks instructional alignment. Preserve Markdown references and grading rules.
- **AI03** drafts alternative text, transcribes speech, aligns captions and synthesizes narration. Require review of accuracy, rights and pronunciation before use.
- **AI04** answers questions using selected course content and installed Help. Link to source sections and require explicit confirmation for edits.

### Module platform across all phases

Introduce platform changes alongside the first feature that needs them. Keep persistence, transactions, undo, recovery, permissions, mandatory validation and publishing coordination in the host. Preserve the existing [module SDK](docs/module-sdk.md) and [package trust model](docs/plugin-packages.md).

1. **Y01 / M01 · Module profiles.** Build named profiles on existing new-course defaults. Preview dependencies and missing packages before applying a profile. Verify cancellation leaves grants and project pins untouched. Changes to defaults affect future courses only.
2. **MOD01 · Module manager.** Add category and capability filters, dependency views, settings, Help examples and diagnostics for load time, memory where measurable and failures. Explain the effect of disabling a dependency before making changes.
3. **MOD02 · Extension contracts.** Current package fields and sandboxed activities cover simple contributions. Introduce versioned, permission-scoped contracts incrementally. Use host-mediated operations for files, network and learner tracking. Test compatibility and failure isolation before exposing new APIs to packages.
4. **MOD03 · Developer tools and distribution.** Provide scaffolding, fixture courses, package linting, a sandbox console and compatibility reports. Support signed offline catalogs and optional organizational repositories. Make online discovery explicit and keep installation separate from trust decisions.

| Proposed extension points | First consumers |
| --- | --- |
| `Importer`, `ContentTransformer`, `AssetProcessor` | MD05, bulk edits and image optimization |
| `EditorPanel`, `PropertyEditor`, `DashboardWidget` | Markdown controls, interaction settings and Course Health |
| `CourseTemplate`, `LayoutProvider`, `AssessmentProvider` | Starter courses, branded layouts and question banks |
| `ReviewProvider`, `AIProvider`, `ReportProvider` | Review exchange, optional assistance and diagnostics |
| `ExportProvider` | Document and question exports alongside existing independent course publishers |

When a module is missing or disabled, preserve its data and references on save. Explain how to restore editing. Block delivery when required behavior cannot be represented safely. Verify that re-enabling the module restores the original content and that unrelated features still work.

## How to take the next item into implementation

1. Check the release boundary and the [implementation plan](IMPLEMENTATION-PLAN.md). When scheduling a proposal, assign a task ID supported by the check runner and register focused checks in [required-checks.json](tests/required-checks.json). Roadmap labels such as MD01 are planning references.
2. Start MD01 with fixtures for an existing text course, a newly formatted lesson, malformed input and a missing module. Agree on the source, migration and learner contracts before building the toolbar.
3. For each item, document the module owner, dependencies, default state, permissions, compatibility and failure behavior. Include a small working example in offline Help.
4. Run only relevant checks during development. Use `./tools/Invoke-Checks.ps1 -Task <ID>` for a registered task. Exercise disable, reopen, re-enable, keyboard access and offline use where applicable. For changes affecting delivery, compare preview with the affected published targets.
5. Record evidence and outstanding limitations in the implementation plan as each task lands. Reserve full qualification for the completed release candidate at R04 or the equivalent gate for subsequent releases.
