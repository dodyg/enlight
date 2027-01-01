# Authoring workspace

On **Courses**, name a new blank or starter course, open a course folder, import a ZIP archive or select a recent course. The × beside a recent course removes only the shortcut.

To choose the built-in tools for future blank and starter courses, open [Modules → New course defaults](plugin-packages.md#new-course-defaults).

The top bar opens **Course**, **Library** and **Modules**. Escape returns to the previous workspace. The toolbar below it contains undo, redo, the outline button, commands, the workspace modes, **Detach preview**, export and save actions. The bottom bar shows save status, any invalid entry and preview status.

The open course has three panes. Both dividers move by pointer and keyboard.

- **Outline** (left): lessons, and under each its articles, blocks and components. Click the arrow beside a row to expand or collapse it. **Add content** inserts at the selection. Right-click a row, or press Shift+F10, for Move up, Move down, Duplicate and Delete.
- **Editor** (middle): the selected item under its path and title. The main content comes first; **Properties** and **Completion rules** open below it. A lesson, group, article or block lists what it holds.
- **Live preview** (right): the selected lesson in the [shared player](player-contract.md#editor-preview), with the selection outlined. Use **Menu** inside the preview to try learner navigation. Escape closes that menu.

## Workspace modes

| Mode | Shows |
| --- | --- |
| Edit | Outline and editor |
| Split | Outline, editor and preview. This is the default. |
| Preview | The learner view at full width, with **Suspend** and **Reset attempt**. Clicks belong to the learner and select nothing. **Back to editing** returns. |
| Focus | The editor alone. Escape returns to the previous mode. |

The modes are also in Ctrl+K, as are **Reset layout**, **Toggle outline** and **Toggle reading and focus order**. Changing mode keeps the selection, the caret and selected text, scroll positions, undo history and the learner attempt.

A narrow window hides the outline first, then the preview, without changing the saved layout. The outline button then shows the outline for a moment in place of the editor. Pane widths, the outline and the mode are remembered on this device and are not part of the course.

**Detach preview** moves the preview to its own window and gives its space to the editor. It is the same player, so the attempt continues. Closing that window, choosing **Dock preview** or choosing Preview mode brings it back.

The **Width** list offers Fit, Mobile (360 px), Tablet (768 px) and Desktop (1280 px). A width larger than the pane is kept: the preview scrolls and says so.

## Using Help

Choose **Help** in the top bar or press **F1**. In the editor you can also press **Ctrl+K** and choose **Open help**. Help opens to a guide for the current screen. Choose **Your first course** for a hands-on walkthrough using the starter course.

Use **Ctrl+F** to search. Try “SCORM Moodle”, “save recovery”, “quiz score” or “captions”. Results include topics containing all the words, with title matches first. Select a topic or use **Previous** and **Next topic** to browse results. **Show all topics** clears the filter. Press **Esc** to return.

Help works without a network. Trusted, enabled packages with help entries contribute **Module guides** for the current course. Their text comes from the package author. Reading it runs no module code. Built-in instructions remain available in safe mode and restricted courses.

## Saving and recovering a draft

Use **Ctrl+S** to update the manual save. If the editor reports an invalid edit, correct it or choose **Discard invalid edit** before saving a copy, exporting or closing. This keeps an older version from being mistaken for the draft.

If writing fails, choose **Save as** to keep the pending edit in a new folder. Closing again after a warning discards the unsaved edit. If you type more, Enlight asks again before discarding the new draft. When opening a second copy of a course that is in use, choose **Save a copy** to edit independently.

## Keyboard

| Keys | Action |
| --- | --- |
| Up, Down | Select the previous or next row of the outline |
| Right, Left | Open a row, then enter it; close it, then go to its parent |
| Alt+Up, Alt+Down | Move the selection. Past the end of its container it goes into the neighbouring one, on the next lesson if need be |
| Ctrl+D, Delete | Duplicate, delete |
| Ctrl+Z, Ctrl+Y | Undo and redo a structural change. Inside a text field, Ctrl+Z is the field's own typing undo |
| Ctrl+K | Command palette: insert, move to a named lesson and every action above |
| Shift+F10 | Outline actions for the selected row |
| Escape | Close a menu or the temporary outline, then leave Focus mode |
| F2, F6 | Title field, preview |
| Ctrl+S | Save |

Dragging a row's mark drops it before, after or into another row. Every such move is also available from the keyboard.

## Editing rules

Typing is kept as you go. It is written after a short pause, when you leave the item, press Enter or make a structural change, and at least every 15 seconds. Each burst of typing is one undo step. A value that cannot be written, such as a question with one choice, is reported beside the editor and stays in the fields; the preview keeps showing the last valid version, and you cannot leave the item, save or publish until it is corrected or discarded.

Moving keeps a node's ID, so links and prerequisites still point to it. Undo selects what it brought back. Delete is refused for the last lesson and for anything another node links to or waits for. Deleting a graded question also takes it out of the assessment. Redo lasts until the next edit or until the course is closed.

## Lesson groups, accordions, columns and links

- **Insert lesson group** (Ctrl+K) adds a menu group with one lesson in it. With a lesson or group selected, Ctrl+K also offers **Move into group** and **Move out to the top level**. A lesson inserted while a group is selected goes into it. Dragging in the outline still works.
- An installed module's activity is inserted and edited as the [module SDK](module-sdk.md#in-the-editor) describes.
- **Insert accordion** adds a component with expandable sections. Each section has a heading and text; sections are added, moved up and removed in the editor.
- A block's editor can show its components in **two columns**. They read left to right, then down, and become one column where the preview is narrow.
- Under **Offers a button that goes to**, a lesson, article, block or component links to other lessons. A linked lesson cannot be deleted until the link is cleared.

A question's **Properties** also take optional feedback for a correct and for a wrong answer, shown after "Correct." or "Not correct.". **Course → Learner options** can hide the learner's progress bar.

## Questions

Each choice has its own field with a **Correct** tick. A single-answer question keeps one tick; with **Several answers are correct** any number can be ticked. Choices are added, moved up and removed in the editor, and one left empty is not kept unless it is ticked.

## Selecting from the preview

Clicking a component, block, article or lesson heading in the preview selects it in the outline and editor. Focus stays in the preview, and the click still does what it does for a learner. Links between parts only navigate. A component that runs in its own frame is selected by clicking its surround, and cannot be operated in the preview. See the [preview limits](player-contract.md#preview-engine-limits).

## Media library

**Library** (beside **Modules**, or Ctrl+K) lists every file the course holds, what kind it is, how often it is used and on which lessons. A file has no name of its own and goes by the first component that shows it. Ctrl+K also inserts an image, audio or video straight from a file.

- The same content is stored once. **Replace** gives a file new content of the same kind, and every component that shows it follows.
- **Remove** of a file in use names the lessons and asks. Unlinking takes captions off their audio or video and removes a component with nothing else to show. Undo brings both back.
- Images ask for alternative text unless marked decorative. Audio and video take a caption, a transcript and one WebVTT caption file.

## Formatted text

Text components are written in [Enlight Markdown](markdown.md), stored as typed. The toolbar above the text adds headings, bold, italic, strikethrough, links, lists, quotes, code, tables and callouts; Ctrl+B, Ctrl+I and Ctrl+Shift+K work from the text, and every command is in Ctrl+K. Each command is one undo step. Lines that the learner will not see as written are listed under the text with their line number. Nothing is read as HTML.

Turning off **Markdown editing** under **Modules** hides the toolbar and commands. The source stays editable and the learner sees it formatted as before.

Text made before Markdown keeps its old rules (`**bold**`, `*italic*`, simple lists) until you choose **Convert to Markdown…**, review the converted source and choose **Convert**. Undo returns the old text.

## Search and replace

Ctrl+Shift+F, or **Search and replace** in Ctrl+K, finds words in titles, text, disclosures, questions, choices, feedback, accordion sections, media descriptions and module text. Narrow it to the current lesson or to one kind of content. IDs, answer keys, settings, code and link addresses are never searched. Each match shows its context, can be left out of the replacement and has **Go to**. **Replace** changes all chosen matches in one step that one undo takes back, and is refused if the course changed since the search. It is the **Search and replace** module.

## Markdown import and export

**Import a Markdown document** or **Import a folder of Markdown** in Ctrl+K reads files and shows the outline, images and anything it cannot keep. Nothing changes until you choose **Import**. The lessons are added after the course's own, in one step that one undo removes; imported images stay in the library.

| Markdown | Becomes |
| --- | --- |
| First `#` heading, or front matter `title` | The document's name. The course keeps its title. |
| `##` | A lesson |
| `###` | An article |
| Horizontal rule | A new block |
| An image on its own line | An image component, with its alt text |
| Everything else | A Markdown text component, as written |

Folder files are read in the order of their names. Images must lie beside the document or below it. Other front matter is listed, not imported.

**Export as Markdown** writes the course and an `images` folder, never over an existing file. Text, headings, articles, blocks and images read back. Disclosures become open text, headings inside text move to `####`, and questions, accordions, audio, video, captions and module components are left out; the message names them.

## Course Health

**Course Health** in Ctrl+K lists what the course rules, the accessibility review, the Markdown messages and the publishing check for the chosen target find, by severity and lesson, each with a repair and **Go to it**. It rechecks the course as it stands when opened; **Check again** reruns the publishing check. It is the **Course Health** module. Turning it off does not turn off any check made before publishing.

## Course templates

**Save course as template** in Ctrl+K keeps the whole course on this device: structure, contents, files, theme, assessment settings and the module versions it needs. History, trust decisions and learner data are not kept. Under **New course**, each template shows its lessons and any module that is not installed; **Create from template** makes an independent course with its own identities, with links and graded questions pointing at its own lessons. It is the **Course templates** module.

## Standalone HTML5

Choose the **Web server, no LMS** target under **Publish** to build a static site: unpack it on a web server and open `index.html`. Media is included and nothing is requested from elsewhere. Progress is kept in the learner's browser where it allows that, for one revision; the course works the same where it does not. Completion and scores are reported to no one. Opening the files straight from a folder does not work. The publisher is the **Standalone HTML5** module.

## Version history

**Version history** in Ctrl+K saves a named version of the outline, contents, files, assessment and appearance. **Compare** says what restoring would change. **Restore** first saves the course as it is, then returns to the version; the course keeps its identity, published packages are untouched, and Undo takes back everything but the appearance. Converting older text saves a version first. Versions live in the course's `versions` folder, apart from autosave recovery; **Save as** copies and archives do not carry them. It is the **Version history** module.

## Question banks

**Question banks** in Ctrl+K lists the graded questions. Give a question a **Topic** and it is drawn: each attempt is asked **Questions to draw** of that topic, chosen at random, and keeps them for every submission and after suspend and resume. Questions without a topic are always asked, and questions keep their authored order. Difficulty and objective are notes for authors; learners never receive them. A bank that holds fewer than it draws blocks publishing. The score, pass mark and saved progress count only what an attempt is asked. It is the **Question banks** module; turning it off leaves the draws in force.

## Image hotspots

The Image hotspots module inserts an image with up to 30 marked places. Click the picture to move the chosen place, or type its position in hundredths across and down. Learners open a place from its numbered marker or from the list under the picture, so describe the whole picture in the description and say everything in the list. Completion can wait for every place to be opened.

## Pictures and references in text

With References in text on, a Markdown text component takes a picture kept with the course, written `![description](asset://<id>)`, and a reference to an activity, written as `:::component id="<id>"` with `:::` on the next line. The learner sees the picture in the text and a button that goes to the activity. The component holds the files it names, a missing target stops publishing, and copies of a lesson, block template or course name the copies.

## Narration and captions

The Audio and captions module records narration with the default microphone and lists an audio or video file's captions with their times. Move through the file with the arrow keys in Position in the file (Shift for tenths) and play it with Space. Captions import and export as WebVTT. WAV sound can be trimmed, which moves its captions, and normalized. Each change makes a new file and keeps the old one. The length of an MP3 is not read, so its caption times are not checked against it.

## Interactive video

The Interactive video module inserts a video with up to 30 stops: a practice question, a note or a link to a lesson. In a question's choices, write one a line and `*` before each correct one. Learners cannot seek past an unanswered question, return to where they left and are not asked again. The stops are also listed under the video. Questions here are never scored.

## Accessibility review

Accessibility review (Ctrl+K) lists what Enlight finds: missing descriptions, captions and transcripts, headings that skip a level, link text such as “click here” and weak theme contrast. It then lists what only a person can judge, such as whether a description says what the picture is for, and checks to make by hand. Ticks are kept in `accessibility.txt` in the project folder, are not part of the course or its exports, and are marked when the course has changed since. A review with nothing to report does not show that the course meets WCAG.

## Code, tabs and flashcards

A fenced code block that names its language (`js`, `ts`, `json`, `csharp`, `java`, `c`, `cpp`, `python`, `bash`, `powershell` or `sql`) is coloured. Other code stays plain.

Insert tabs shows one labelled panel at a time, moved between with the arrow keys, Home and End. Choose the completion rule open to require every tab.

Insert flashcards takes up to 100 cards with a front and a back. Learners turn them, mark what they know and go through the rest again. The completion rule completed requires every card to be turned. Marks are never scored.

## Course statistics

Course statistics (Ctrl+K) gives words, reading time, sound and video length and practice time for the course and each lesson, and states what it assumes. Transcripts and descriptions are not counted. MP3 lengths cannot be read and are reported as unknown.

## Block templates

Select a block, or an article to take all its blocks, and save it from the library page. Templates live in this device's preferences folder, with their own copy of every file, and are searched by name and contents.

Inserting makes an independent copy after the selected block: new IDs, links among the copied nodes pointed at the copies, and files stored once in the course. A link or prerequisite that pointed outside the selection is left out and listed for repair. A module the course cannot show is named before anything changes, and you can cancel. A damaged template changes nothing. Undo removes the inserted blocks but leaves their files in the library.

## Completion, scoring and locks

**Completion rules** of an activity set whether it is required and what completes it. A question is practice until it is marked **Graded**, which puts it in the assessment, and it takes one correct answer or several. A question's **Completion rules** and the **Course** page state what completes the course, how it is scored, the fewest correct answers that pass and the submissions allowed. With no graded question the course has no assessment.

A lesson, article, block or activity can stay locked until another lesson is completed. A lock that would go in a circle or could never open is refused. Moving content afterwards can still make something unreachable; the **Course** page and the node's editor report it.

The **Course** page lists such problems, with a button to go to each: invalid answer keys, fewer than two choices, triggers that do not fit, nothing required, and work that can never be unlocked.

## Accessibility review

Open **Course → Accessibility review** to check descriptions, captions, transcripts, headings and theme contrast. **Review in editor** selects the source and requests focus on the matching editor field. An image description copied from its title is a prompt for review. Descriptions still need a human judgment of what the image communicates.

In the outline, turn on **Show reading and focus order**. The preview adds teal R markers to headings and activities in document order and purple T markers to visible keyboard candidates. These editor annotations leave the course and delivery files unchanged. An embedded activity counts as one frame. Tab into it to review its controls individually.

At 360, 768 and 1280 px, try Tab and Shift+Tab, operate controls using only the keyboard and listen to names and heading order with a screen reader. Check radio groups, media and framed controls directly because browser behavior can differ from the numbered candidates. Use F6 to return to the outline. Turn off the overlay to review unobstructed text and focus indicators.

## Appearance and brand kits

**Course → Appearance** is how the course looks. A brand kit is a ready-made look that fills those settings in, so the panel runs in that order:

1. **Brand kit** applies a kit in one step. There are sixteen built-in kits, light and dark, and your saved ones. Each card is a small lesson in the kit's own colours, typeface and spacing, and the one in use is marked.
2. **Adjust the look** holds the settings the kit filled in: theme, typeface, spacing and colours, and the logo. The swatches show the applied colours. Enter a hex value and choose **Apply colours**, or clear a field to use its preset value. A colour pair below 4.5 to 1 contrast is flagged.
3. **Save as a brand kit** keeps the look and logo on this device for other courses.

| | Set by a brand kit | Where |
|---|---|---|
| Theme, typeface, spacing, colours | Yes | Appearance |
| Logo | Only by a saved kit that has one | Appearance |
| Language, progress bar, cover, certificate, learner tools, question reporting | Never | Learner options |

A course takes a copy of the kit. Adjusting the course never changes the kit, and replacing or removing a kit never changes a course. The look belongs to the project, not to the course: it makes no revision, undo leaves it, and the preview restyles without loading the player again, so the attempt goes on.

## More question types

Short answer, number, fill in the blanks, sorting, matching, ordering, image question, true or false and survey. Each is written as a question and lines of answers; the editor says how above the box. A survey is never scored. A question can carry a hint.

## Assessment designer

**Design the assessment** sets the points of each question, part credit for several-answer, matching and category questions, choices in another order each attempt, and a time limit with optional half as much again. It lists boundary scores: what passes with one question wrong, and the most that can be missed. Time counts only while the course is open and visible and is kept by the learner's browser, so it is no proctoring. There are no assessment sections; question banks serve that purpose.

## Sequences, glossary and scenarios

A timeline, a step-by-step process, a carousel and a glossary are lists of titled parts. A carousel item may show a picture with its description; a learner moves with Previous, Next or the arrow keys, and nothing moves on its own. The first use of a glossary term in a lesson opens its meaning. A branching scenario starts each step with `#` and a name, then its text, then a `-> choice => step` line for each way on. A scenario that leads nowhere or cannot end is refused. It is not scored.

## Learner options

**Course → Learner options** decides what the course offers. It can show the learner's progress, have a cover picture above the first lesson, and give a printable completion certificate, which is not proof of identity. **Offer search, bookmarks and notes** adds learner tools that stay in the learner's browser and never reach the learning system.

### Course language

**Course → Learner options → Course language** says which language the course is written in. It does two things:

- The player's buttons, messages and screen reader labels use that language. The preview shows it at once. English, French, Spanish, German, Portuguese, Indonesian and Arabic are built in, and a regional code such as `fr-CA` uses its language. In any other language they stay English.
- Published pages are marked with the code (`<html lang="fr-CA">`), so screen readers pronounce the text correctly and browsers hyphenate and offer translation properly. Arabic, Hebrew, Persian, Urdu and other right-to-left languages also turn the page around. The xAPI and cmi5 manifests carry the code. SCORM manifests do not state it.

Your own text is not translated by this; see [Translation](#translation). Until a language is chosen, pages are marked as English, as before. The details of a failed tracking call are for support staff and stay in English, and so does the label of a module that draws its own content.

## Translation

A translation is a course of its own. In the original, run **Translate the course** and choose **Start a translation**. Enlight saves a linked copy and opens it with the original on the left and the translation on the right. Each text is marked:

| Mark | Meaning |
|---|---|
| Missing | The copy still has the original's text. Translate it, or choose **Same in both languages**. |
| Outdated | The original changed after this was translated. What it said before is shown. Update it, or choose **Still correct**. |
| Translated | It was translated from what the original says now. |
| Not in the translation | The original has a part or field that the copy lacks. Add it in the editor. |

Translations are saved as you type, and the original is only read. A translation that lost code or a link address is flagged, and one that would break the form of a question's answers is not saved. Parts are matched by ID, so either course can be reordered. For a copy made earlier with **Save as**, use **Choose the original**: texts that already differ count as translated from what the original says now.

The link is kept in `translation.json` in the translated course's folder. It is not carried by an archive, a package or **Save as**; choose the original again there.

**Export XLIFF** and **Import a translation** exchange the same texts with a translation tool. On import, a segment whose source changed, or that lost a code or address placeholder, is left alone. Enlight does not translate by itself. The course title and media are not translated. The player's own buttons follow the course language, which starting a translation sets on the copy. See [Course language](#course-language).

## Checking a course

- **Compare** shows the preview at 360, 768 and 1280 px side by side.
- **Editorial consistency** and **Writing check** (Windows spelling) list each problem with its place. Web links are only contacted when you ask.
- **Course map** shows prerequisites, links, lesson objectives and what has no objective, question or required activity.
- **Inspect this package**, on the publishing page, reads a built ZIP and lists what is wrong with it.

## Exchange

- **Translate the course** shows a course beside its translation, and writes and reads XLIFF 1.2. See [Translation](#translation).
- **Review comments** keeps comments and approvals beside the course; export and import the file to exchange them.
- **Copy to the course clipboard** and **Paste** move a lesson, section, block or activity between courses. Graded marks and module trust are not copied.
- **Import questions** reads CSV, Moodle XML and QTI 2.x item files into graded questions. Items with partial scores, pictures or unknown grading are left out and named.
- **Export a learner handout** or **an instructor copy** writes a PDF. Only the instructor copy has answers. Text that needs complex shaping, such as Arabic, may not print correctly.

## Pictures, screen and video

**Edit the image** crops, rotates, resizes and saves a smaller copy, keeping the original to go back to. **Record the screen** records the main screen and pointer without sound for up to ten minutes. A selected MP4 video can be cut without encoding it again, so it starts at the last key frame before the time asked; captions and video stops move with it and one undo brings the whole video back. A frame can be the video's poster.

## Modules

The Modules screen filters by category, shows what a built-in module adds with its Help, and reports how long the built-in modules took to start. Turning a module off keeps what was made with it.

A **profile** keeps the new-course choices under a name. It can be exported as a file and imported elsewhere. Applying one says first what will change and which of its modules are missing. It carries no permission, trust, block or key and changes no existing course.

## Course catalog

The catalog lists the courses opened on this device and those in folders you add, with owner, language, tags, status and review date. It shows overdue reviews and missing folders. These notes are kept on this device, never in a course, so no learner receives them.

## Asset sources and shared libraries

Open **Library** from an open course. The **Asset sourcing** and **Shared libraries** modules appear independently under Modules → Content. Disabling either leaves your local copies and existing course content intact.

### Collect images, audio and video

1. In **Asset sources**, enter the creator or source and usage rights. Give the asset a short name or leave it blank to use the filename.
2. Choose a local stock file and confirm the revision. You can also select a built-in icon. SVG support accepts simple filled paths in a zero-origin viewBox and converts them to a transparent 512 px PNG. Export complex artwork to PNG first.
3. Search by name, creator or license. Preview an image and choose **Add to course**. In **Course library**, use **Insert** to place the copy in your lesson.
4. Add any required credit to the lesson before publishing. Attribution and license records are kept in the library. They do not automatically become learner content or authorize redistribution.

### Share and pin revisions

1. In **Shared libraries**, choose a trusted folder. Enlight uses an **Enlight-library** subfolder. A team share, a synchronized directory or a local Git working copy can hold it.
2. Add licensed media directly. For a reusable layout, first save a block or article under **Course library**. Return to Shared libraries, fill in attribution and rights, then choose **Share** beside the saved template. Review the destination. Template copies include author payloads and referenced files.
3. Use the same name for the next revision. If two authors publish the same revision, refresh and compare before trying again. Never replace an existing revision directory. If a pinned name and version have different content, keep your local copy and ask the publisher for a new revision.
4. On another device choose the shared folder, **Refresh**, review the available revisions and **Pin** the desired one. Enlight checks each copied file. After disconnecting, select a lesson or block and use **Insert layout** or **Add to course** under **Pinned offline**. Pinning a newer revision preserves older pins and existing course copies.

For teams using Git, commit complete revision directories together. Use your normal Git client to synchronize, review simultaneous additions and resolve conflicts before refreshing Enlight. Never merge pieces of two revisions into one. Publish the second change under a new version. Enlight does not store Git credentials or initiate remote operations.

## Interactive components

Select a block or lesson, open **Add content** and choose the activity. You can also use **Ctrl+K** and search for the component name. Enable or disable each insertion tool under **Modules → Content**. Existing activities keep their data when a tool is turned off.

Use Markdown in explanations, instructions, hints and answers. Use the picture and document controls for managed files. Put embedded course references in a separate text component. Missing files or invalid entries show a repair note in preview and a finding in Course Health.

Under **Completion rules**, choose **Required to complete** and **finishes it** to count the interaction. You can also count viewing or explicit acknowledgement. Finishing an activity once records completion. The sorting and ordering activities are ungraded practice with retries.

| Activity | Authoring tips | What counts as finishing |
| --- | --- | --- |
| Before and after | Choose two aligned pictures with the same proportions. Add descriptions that explain the difference. | Move the divider directly or adjust the slider with the arrow keys. |
| Downloadable resources | Attach a PDF, TXT, DOCX, XLSX or PPTX document. Titles become download names. Use trusted files you have permission to distribute. | Request each download. The player cannot verify that a file was saved or read. |
| Interactive checklist | Write one task per item and add optional instructions. | Check all tasks. |
| Reveal cards | Give each prompt an answer. | Reveal each answer at least once. |
| Interactive diagram | Give each node a unique label. Enter destination labels exactly, one per line. Update connections if you rename a node. | Visit all nodes via the numbered diagram, node buttons or connection buttons. |
| Drag and drop zones | Give every item its correct destination. Use at least two different zone names. | Place every item correctly by dragging or using the destination lists. |
| Image sequencing | Add a picture and alternative text to each step. Use Move up to establish the correct order. Avoid captions that give the answer away. | Rearrange the pictures into the authored order. |
| Interactive data chart | Add a label, numeric value and optional annotation to each bar. Use a decimal point and mention units in the title. | Explore every point using the bars or the data table. |

Use up to 30 items per activity. The comparison takes exactly two pictures. Track progress through the learner preview or a publisher with resume support.
