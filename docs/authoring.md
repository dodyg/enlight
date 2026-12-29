# Authoring workspace

The open course has three panes. Both dividers move by pointer and keyboard.

- **Outline** (left): lessons, and under each its articles, blocks and components.
- **Canvas** (middle): the selected lesson in the [shared player](player-contract.md#editor-preview).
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

Moving keeps a node's ID, so links and prerequisites still point to it. Undo selects what it brought back. Delete is refused for the last lesson, a graded question, and anything another node links to or waits for. Redo lasts until the next edit or until the course is closed.
