# Authoring workspace

On **Courses**, name a new blank or starter course, open a course folder, import a ZIP archive or select a recent course. The × beside a recent course removes only the shortcut.

The top bar opens **Course**, **Library** and **Modules**. Escape returns to the previous workspace. The toolbar below it contains undo, redo, commands, export and save actions. The bottom bar shows save and preview status.

The open course has three panes. Both dividers move by pointer and keyboard.

- **Outline** (left): lessons, and under each its articles, blocks and components. Click the arrow beside a row to expand or collapse it. The plus button opens the command palette for inserting content.
- **Canvas** (middle): the selected lesson in the [shared player](player-contract.md#editor-preview). Use **Menu** inside the preview to try learner navigation. Escape closes that menu.
- **Inspector** (right): the selected node's title, the text or question it holds, and move, duplicate and delete.

## Keyboard

| Keys | Action |
| --- | --- |
| Up, Down | Select the previous or next row of the outline |
| Right, Left | Open a row, then enter it; close it, then go to its parent |
| Alt+Up, Alt+Down | Move the selection. Past the end of its container it goes into the neighbouring one, on the next lesson if need be |
| Ctrl+D, Delete | Duplicate, delete |
| Ctrl+Z, Ctrl+Y | Undo and redo a structural change. Inside a text field, Ctrl+Z is the field's own typing undo |
| Ctrl+K | Command palette: insert, move to a named lesson and every action above |
| F2, F6 | Title field, preview |
| Ctrl+S | Save |

Dragging a row's mark drops it before, after or into another row. Every such move is also available from the keyboard.

## Editing rules

A field edit is pending until you leave the node, press Enter or Apply, make a structural change, or 15 seconds pass. Undo then takes back that edit and the structural change one at a time. A value that cannot be written, such as a question with one choice, is reported and not applied.

Moving keeps a node's ID, so links and prerequisites still point to it. Undo selects what it brought back. Delete is refused for the last lesson and for anything another node links to or waits for. Deleting a graded question also takes it out of the assessment. Redo lasts until the next edit or until the course is closed.

## Media library

**Library** (beside **Modules**, or Ctrl+K) lists every file the course holds, what kind it is, how often it is used and on which lessons. A file has no name of its own and goes by the first component that shows it. Ctrl+K also inserts an image, audio or video straight from a file.

- The same content is stored once. **Replace** gives a file new content of the same kind, and every component that shows it follows.
- **Remove** of a file in use names the lessons and asks. Unlinking takes captions off their audio or video and removes a component with nothing else to show. Undo brings both back.
- Images ask for alternative text unless marked decorative. Audio and video take a caption, a transcript and one WebVTT caption file.

## Formatted text

Text is stored as typed. The player shows `**bold**` and `*italic*`, makes a list of a block whose lines all start `- ` or `1. `, and starts a paragraph after a blank line. Nothing in it is read as HTML.

## Block templates

Select a block, or an article to take all its blocks, and save it from the library page. Templates live in this device's preferences folder, with their own copy of every file, and are searched by name and contents.

Inserting makes an independent copy after the selected block: new IDs, links among the copied nodes pointed at the copies, and files stored once in the course. A link or prerequisite that pointed outside the selection is left out and listed for repair. A module the course cannot show is named before anything changes, and you can cancel. A damaged template changes nothing. Undo removes the inserted blocks but leaves their files in the library.

There is no window control to create a link yet.

## Completion, scoring and locks

The inspector of an activity sets whether it is required and what completes it. A question is practice until it is marked **Graded**, which puts it in the assessment, and it takes one correct answer or several. A question's inspector and the **Course** page state what completes the course, how it is scored, the fewest correct answers that pass and the submissions allowed. With no graded question the course has no assessment.

A lesson, article, block or activity can stay locked until another lesson is completed. A lock that would go in a circle or could never open is refused. Moving content afterwards can still make something unreachable; the **Course** page and the node's inspector report it.

The **Course** page lists such problems, with a button to go to each: invalid answer keys, fewer than two choices, triggers that do not fit, nothing required, and work that can never be unlocked.

## Theme

Under **Course → Appearance**, choose a light or dark theme, typeface, spacing and logo. The swatches show the applied accent, background and text colours. Enter a hex value and choose **Apply colours**. Clear a field to use its preset value. A colour pair below 4.5 to 1 contrast is flagged. The theme belongs to the project, not to the course: it makes no revision, undo leaves it, and the preview restyles without loading the player again, so the attempt goes on.
