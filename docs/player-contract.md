# Enlight player contract v1

The data that crosses between the authoring host, the shared player, preview and the publishers (D05–D07). C# records are in [Learner.cs](../src/Enlight.Contracts/Learner.cs), TypeScript types and validators in [contract.ts](../src/Enlight.Player/src/contract.ts), and the examples both languages read in [tests/fixtures/player](../tests/fixtures/player). Change all of them together.

## Reading rules

A document is UTF-8 JSON with camel-case names. Read it with `LearnerJson.Read` in C# or `parse` in TypeScript. Both refuse it as a whole when:

- `schemaVersion` is not 1;
- a property is missing, unknown or of the wrong type, or an event or message `type` is unknown;
- a value or array element is `null` where the tables below do not allow it;
- a string from a closed set differs, including in case;
- a message disagrees with the course or revision of what it carries.

Every property is always written, with `null` for empty. IDs are hyphenated UUIDs. Counts and ordinals are 32-bit integers. `revision` and `sequence` are integers no larger than 2^53 − 1 in magnitude.

Because unknown properties are refused, any addition needs a new `schemaVersion`. The two module-owned `data` objects are the exception: their contents belong to the module and its `schemaVersion`.

Reading checks shape only. Ranges, references between IDs and grading rules are the player's (L02). The message bridge must also check the sender and compare the revision with the course it loaded (L03).

## Learner course

The immutable data for one revision. A player never edits it.

| Property | Contents |
| --- | --- |
| `schemaVersion`, `courseId`, `revision`, `title` | Identity of the frozen revision. |
| `nodes[]` | `id`, `parentId`, `kind` (`group`, `page`, `article`, `block`, `component`), `title`, `readingOrder`, `prerequisites[]`, `links[]`, `assetIds[]`, `activity` or `null`, and `paired` (only on a block shown in two columns, absent otherwise). Array position is the sibling order. |
| `activity` | `moduleId`, `schemaVersion`, `required`, `trigger`, `data` (object). |
| `assets[]` | `id`, `path` (`assets/<sha256>.<extension>`, relative to the player), `sha256`, `mediaType`. |
| `assessment` or `null` | `questions[]` (component IDs), `passPercent`, `maxSubmissions`, and `draws[]` when the course has question banks: `count` and `questions[]`, each a part of the assessment's, none in two. The state then carries `drawn[]`, the bank questions of the attempt. Both are absent otherwise. |

Bundled activity data, schema 1:

| Module | `data` |
| --- | --- |
| `org.enlight.text` | `text`, `summary`, `detail` |
| `org.enlight.text`, schema 2 | `summary`, `body[]`, `detail[]`. Each item is a content node (`type`, `text`, `href`, `level`, `checked`, `children`) of [Markdown](markdown.md), never markup or source. A player refuses a node type it does not know and a link that is not web or mail. |
| `org.enlight.quiz` | `question`, `choices[]`, `correct[]` (exactly one choice position), optional `feedbackCorrect`, `feedbackIncorrect` |
| `org.enlight.multiple-response` | `question`, `choices[]`, `correct[]` (one or more choice positions), optional `feedbackCorrect`, `feedbackIncorrect` |
| `org.enlight.accordion` | `sections[]` of `title`, `body` |
| `org.enlight.image` | `alt`, `decorative`, `caption` |
| `org.enlight.audio`, `org.enlight.video` | `caption`, `transcript` |

A text module's `text` is plain text. A blank line starts a new block; a block whose lines all start `- `, or all `1. `, is a list; `**bold**` and `*italic*` are emphasis where the marks touch the words. The player builds elements from it and never reads it as HTML.

Each module is one kind of activity, so each question type has its own module ID. Image, audio and video take their file from the node's `assetIds`, by media type. A `text/vtt` asset on an audio or video node is its captions.

Answer keys are learner data. The player grades offline, so a learner who inspects the package can read them.

### What the projection excludes

`LearnerProjection.Create` builds this data from a course by copying named fields. It leaves out source history, review threads, local and project paths, credentials, publisher presets, module pins and extension values. It keeps only assets that a node names in `assetIds`.

Activity payloads are author data, so they are never copied as they are. A bundled payload is read into the learner type above and written again, which drops every other property. Another module [declares](module-sdk.md#learner-side) the properties a learner may receive, and only those are written, each checked against its type. A module or schema that cannot be delivered stops the build at its activity. The preview shows a note in its place.

Titles, lesson text and other visible strings are copied as written. The projection does not search them for private content.

## Player rules

The player checks a course before it starts and refuses it whole when a module is unknown, data or an answer key is invalid, a trigger does not fit its module, the assessment is empty or out of range, or a required activity can never be unlocked.

| `trigger` | Completes when | Modules |
| --- | --- | --- |
| `view` | the component is shown | all but questions |
| `acknowledge` | the learner selects Mark as done | all but questions |
| `open` | the disclosure, or every accordion section, has been opened | text, accordion |
| `ended` | playback reaches the end | audio, video |
| `submit` | a practice question is checked, or the assessment is submitted | questions |

- A question listed in `assessment.questions` is graded. Any other is practice: checking it completes it and never changes the score.
- A question counts only when the selection equals the answer key. The score is compared unrounded with `passPercent`, inclusive.
- Completion needs every required activity and, in a graded course, one submission. Success follows the best score, so it can be `passed` while completion is `incomplete` (S03 is the adapters' mapping).
- Retry clears the graded answers and keeps the best score and completed activities. `restart` begins a new attempt with a new `attemptId`.
- A node with `prerequisites` unlocks when the required activities at or below each named node are done.
- Module state holds `{"submitted": true}` for a checked or submitted question, `{"open": true}` for a text disclosure and `{"open": [], "seen": []}` section positions for an accordion.
- The theme is a player option and not course data. It can also leave out the progress bar.
- Feedback text is shown as plain text after "Correct." or "Not correct.".
- A `paired` block is two columns in reading order, and one column in a narrow container.

## Assessment rules, scenarios and reports

- `assessment.rules` may set `partial`, `shuffle`, `minutes`, `extraTime` and `weights`. A timed attempt keeps `elapsed` and `extended` in the session state, and an attempt that runs out is submitted with unanswered questions wrong.
- A scenario keeps the step it is at as `{"at": n}` and, with trigger `completed`, completes at an ending.
- With the theme option `reports`, the SCORM adapters write each submitted answer to `cmi.interactions`, and the xAPI and cmi5 adapters say `answered`. The score never depends on it.
- With the theme option `tools`, bookmarks and notes are kept in the learner's browser storage and are not part of the session state.
- A video may own an image asset, shown as its poster.

## Hotspots, references and interactive video

`org.enlight.hotspots` carries `alt`, `caption` and `sections`, each with `title`, `body`, `x` and `y` (0 to 100), and one image asset. Which places are open and seen is kept as an accordion's sections are.

Formatted text may hold `image` nodes, whose `href` is the ID of an image among the component's assets and whose `text` describes it, and `componentRef` nodes, whose `href` is an activity's ID.

`org.enlight.interactive-video` carries `caption`, `transcript` and `cues`, each with `at` (seconds), `kind` (`question`, `note` or `link`), `title`, `text`, `choices`, `correct` and `page`. It has a video asset and may have captions. Its state is `{"component":{"at":<seconds>,"done":[<cue positions>]}}`. Its questions are practice and never change the score.

## Tabs, flashcards and code

`org.enlight.tabs` and `org.enlight.flashcards` carry `sections`, each with `title` and `body`, as an accordion does. Tabs keep the one showing in `open` and the visited ones in `seen`. Flashcards keep `{"component":{"at":<card>,"seen":[…],"known":[…]}}`.

A `code` node may name its `language`.

## Events

Every event has `type`, `schemaVersion`, `courseId`, `revision`, `attemptId` and `sequence`. `sequence` starts at 1 in a course attempt and increases by one. No event carries a learner identity.

| `type` | Adds |
| --- | --- |
| `locationChanged` | `bookmark` |
| `activityCompleted` | `activityId` |
| `answersSubmitted` | `submission` (from 1), `answers[]` of `activityId`, `selected[]`, `correct` |
| `scoreChanged` | `percent` (this submission, unrounded, 0–100), `bestPercent` |
| `completionChanged` | `completion`: `incomplete`, `completed` |
| `successChanged` | `success`: `unknown`, `passed`, `failed` |
| `suspended`, `resumed`, `exited` | nothing |

Completion and success are independent. Adapters map them to their target (S03).

## Bookmarks

`pageId` and `nodeId`, the second `null` at the top of a page. Both are stable node IDs, never positions. A publisher decides how to encode them for its target.

## Session state

The portable snapshot of one course attempt (S05).

| Property | Contents |
| --- | --- |
| `schemaVersion`, `courseId`, `revision`, `attemptId` | What the attempt belongs to. |
| `sequence` | Last event number, 0 for a new attempt. |
| `bookmark` | A bookmark or `null`. |
| `completion`, `success` | As in the events. |
| `completedActivities[]` | Activity IDs. |
| `responses[]` | `activityId`, `selected[]`. Includes unfinished answers. |
| `submissions`, `bestPercent` | Submissions used and best score, `null` before the first. |
| `moduleStates[]` | `activityId`, `schemaVersion`, `data` (object). |

A state for another `courseId` is never restored. A state from another revision of the same course is valid input: restore what still resolves, start at the beginning when the bookmark does not, and keep the stored copy until the learner accepts the result. L02 and B05 implement and test that behavior.

## Messages

Every message has `type`, `schemaVersion`, `courseId` and `revision`.

| `type` | Direction | Adds |
| --- | --- | --- |
| `ready` | player to host | nothing |
| `start` | host to player | `course`, `state` or `null` |
| `suspend` | host to player | nothing |
| `event` | player to host | `event` |
| `state` | player to host | `state` |

`start.state` must have the same `courseId`. Its revision may differ.

## Hosted frames

`player.html` is the player in a frame of its own. The page that holds it passes `course`, `revision` and `host` (its origin) in the address. The player reads a message only when it comes from that page at that origin and names that course and revision. It sends `ready`, then a `state` as soon as the course is on screen.

A module other than the bundled seven supplies `modules/<moduleId>.js`, listed in `modules/index.json` as `{"id", "maxState"}`. Its code runs in `component.html`, in a frame sandboxed to `allow-scripts` alone, so it has no origin and reaches neither the player, the host nor an LMS API. It registers with `enlightComponent(activity => …)` and receives `root`, `data`, `state`, `complete()` and `save(state)`. The player accepts only those two requests and a height, only from the frame it made, and keeps state only up to the module's `maxState` characters of JSON, at most 4096. `completed` is the trigger for such an activity, besides `view` and `acknowledge`. A course that names a module without code is refused.

## Editor preview

Hosts with a separate outline can request a collapsible learner menu with `menu=compact` on the player URL. The editor uses this option at every width. The standard standalone player keeps its wide navigation sidebar.

`preview.html` and `dist/preview/` belong to the editor and are not part of a delivery package. They hold the width choice (360, 768, 1280 px or fit), suspend and resume, and reset. These act through `window.enlightPreview`, not through new messages, so the contract has no editor-only message. Resume launches the player again with the last saved state, as a learner's next visit does.

A theme reaches the player after the `#` of its address, as URL-encoded JSON: `preset` (`light` or `dark`), optional `background`, `text`, `accent` and `accentText` as `#rrggbb`, `progress` (`false` hides it), `font` (`system`, `serif`, `mono`), `spacing` (`compact`, `normal`, `roomy`) and `logo` (`url` of a course image under `assets/`, `alt`). Changing only that part loads nothing again. The player ignores any other value. It is not course data and not a contract message.

The editor serves these files to Starling from `player/` beside the executable, at `preview.enlight.invalid`. Every other request is refused. It opens `preview.html?inline`, which makes the player in the preview page itself instead of in a frame.

So that a click can select a part, the page fetches the editor's scripts from the same request handler a few times a second and reports a clicked part on its console. Parts carry `data-node` (components) or `data-part` (lesson heading, article, block).

## Preview engine limits

Starling 0.10.0 differs from the browsers that learners use, so check a course in its target before delivery.

- It delivers no pointer or keyboard input into frames. A module component that runs in `component.html` cannot be used or selected by clicking inside it.
- In a frame from another origin it loads no import past the first level.
- The preview is a picture to assistive technology: a screen reader cannot read the course in it.
- It plays no sound. Video needs H.264 and AAC.
- Typed text reaches the page as key presses of US letters, digits and a little punctuation, so input methods do not work there.
- Tab moves within the preview. F6 leaves it.

A trusted, enabled and pinned package supplies the code, see [module SDK](module-sdk.md#learner-side). The editor writes the verified files to a folder of its own on the device and serves it as `modules/`.

## Checks

`./tools/Invoke-Checks.ps1 -Task L01` round-trips every valid fixture and refuses every entry of `invalid.json` in both languages, and compares the projection of a course holding private markers with `course.json`. C# also refuses duplicate properties and integers written with a fraction or exponent. `JSON.parse` keeps the last duplicate and cannot tell `7.0` from `7`, so TypeScript cannot refuse either.
