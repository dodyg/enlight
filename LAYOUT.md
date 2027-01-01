# Enlight authoring workspace

**Proposed design.** Put the content editor in the center, keep the course outline on the left and move the live learner preview to the right. Make **Split** the default on desktop. Give authors a full-width **Preview** mode for testing.

The current workspace gives most of the window to the learner view while authors write in a narrow inspector. A long lesson, a set of quiz answers or a video timeline needs room to edit. The selected item should determine what fills the center pane.

Build the workspace with the existing editors before implementing the Markdown toolbar in [ROADMAP.md](ROADMAP.md#markdown-implementation-sequence). The same layout should serve built-in components and installed modules.

## Default desktop layout

```text
┌──────────────────────────────────────────────────────────────────────────────┐
│ Enlight    Course    Library    Modules    Help       Publish   Close course │
├──────────────────────────────────────────────────────────────────────────────┤
│ Undo  Redo  Commands      Edit   [Split]   Preview   Focus      Export  Save │
├────────────────┬───────────────────────────────┬─────────────────────────────┤
│ Course outline │ First lesson / Text           │ Live preview       Fit   ↗  │
│                │                               │                             │
│ ▼ Agentic AI   │ Title                         │ Agentic AI                  │
│   ▼ Lesson 1   │ Welcome                       │                             │
│     ▼ Article  │                               │ Welcome                     │
│       ● Text   │ B   I   Heading   List   Link │                             │
│       ○ Image  │ ───────────────────────────── │ Learn about Agentic AI.     │
│       ○ Quiz   │ Learn about **Agentic AI**.   │                             │
│   ▶ Lesson 2   │                               │ • Reasoning                 │
│                │ - Reasoning                   │ • Planning                  │
│                │ - Planning                    │ • Execution                 │
│                │ - Execution                   │                             │
│                │                               │                             │
│ + Add content  │ ▸ Properties                  │                             │
│                │ ▸ Completion rules            │                             │
├────────────────┴───────────────────────────────┴─────────────────────────────┤
│ Autosaved                    324 words · 2 min read            Preview ready │
└──────────────────────────────────────────────────────────────────────────────┘
```

The example shows the planned Markdown tools and optional reading statistics. Keep the status bar useful without either feature by showing save state, validation feedback and preview readiness.

| Pane | Initial share | Main work |
| --- | ---: | --- |
| Left · Outline | 18% | Navigate, insert, organize and select content. |
| Center · Editor | 42% | Write, configure and validate the selected item. |
| Right · Live preview | 40% | Check the rendered lesson at different learner widths. |

Use the available workspace width after subtracting dividers. Make dividers draggable and keyboard adjustable. Provide collapse, restore and reset layout commands. Remember widths, visibility and preferred mode per user on the device. Keep these preferences out of course archives and published content.

When space is tight, collapse the outline into a drawer first. If the editor and preview still cannot fit at usable widths, show Edit with a one-step switch to Preview. Restore the preferred layout when space returns. Temporary resizing must never overwrite the saved layout.

## Workspace modes

| Mode | Visible workspace | Behavior |
| --- | --- | --- |
| Edit | Outline and editor | Give the remaining width to the editor. Keep the preview session available. |
| Split | Outline, editor and live preview | Show changes as the author types. Selecting a preview component opens its editor. |
| Preview | Full-width learner view | Run the course interactively with learner navigation, assessment and attempt controls. Provide a clear return to editing. |
| Focus | Editor only | Hide secondary panes and nonessential chrome. Escape returns to the previous layout after any open menu or dialog closes. |

Keep the same mode names in the toolbar, command palette and Help. **Edit** corresponds to the roadmap's **Source** mode for Markdown. Other components open their own editors.

Switching modes preserves the selected node, draft, caret, text selection, scroll positions, undo history and learner attempt. Returning from learner testing restores the author's editing position even if the learner navigated to another lesson.

## Contextual editor

Replace the right-hand inspector with a central editor headed by a breadcrumb and an editable title. Give the primary content control the available height. Keep advanced properties and completion rules in collapsible sections. Expand the relevant section when an author follows a validation error.

| Selection | Central workspace |
| --- | --- |
| Course | Metadata, objectives and course configuration |
| Lesson or group | Structure, navigation and applicable prerequisites |
| Article or block | Content arrangement and layout settings |
| Text | Multiline writing area, then Markdown toolbar, highlighting and source diagnostics as MD02 lands |
| Image | Asset selection, alternative text and future crop tools |
| Audio or video | Media selection, captions and future timed interactions |
| Question | Prompt, choices, correct answers, scoring and feedback |
| Flashcards | Card collection and front/back editing when the module is available |
| Installed module | Registered editor or the host's standard field editor |

Use the proposed `EditorPanel` extension point for specialized editors. The host owns selection, validation, undo, saving and preview refresh. A module supplies the editing controls and submits changes through host commands. If a custom editor is unavailable, use supported schema fields where safe. Otherwise preserve the payload and explain how to restore the module.

### Editing and navigation

- Remove the routine **Apply changes** step. Retain each keystroke in the draft and refresh the preview after a short typing pause. Group continuous typing into meaningful undo steps. Keep explicit Save and the existing autosave recovery workflow.
- Before selection changes, saving or publishing, process pending edits. Keep invalid input recoverable, show the error beside the field and label a stale preview as showing the last valid version. Never silently publish an older draft.
- Replace permanent syntax instructions with toolbar tooltips, accessible command names and contextual Help. Keep **F1** for Help, **Ctrl+K** for commands, **Ctrl+S** for Save and **F2** for the title.
- Put Move, Duplicate and Delete in the outline context menu and command palette. Retain drag-and-drop and keyboard reordering. Provide a visible **Add content** action that respects the selected parent.

## Preview behavior

**While authoring**, selecting an outline node reveals the corresponding rendered content. Highlight the selected component without moving keyboard focus away from the editor. Clicking a component in Split selects its outline node and opens its editor. Use stable IDs so identical titles remain distinguishable. Avoid scrolling the preview back to the selection on every keystroke.

**While testing**, clicks, keyboard input and media controls belong to the learner. Keep author selection overlays out of the learner experience. Move **Suspend** and **Reset attempt** into the testing toolbar. Keep the reading and focus order overlay available for accessibility checks. A mode change alone must never reset an attempt.

Offer **Fit**, **Mobile (360 px)**, **Tablet (768 px)** and **Desktop (1280 px)**. Preserve the selected viewport width when the pane is narrower. Indicate any scaling and offer full-size inspection in Preview. Keep **F6** available to reach preview and return to the outline, temporarily revealing hidden panes as necessary.

Provide **Detach preview** for a second monitor. Give the freed space to the editor and share one learner session across windows. Closing the detached window restores the docked layout. Recover an off-screen window when a monitor disconnects.

## Delivery and acceptance

**Progress, 2026-12-30.** Steps 1–3 are built in the Windows shell. Step 4 is limited to the [authoring guide](docs/authoring.md) and Help, because the Markdown editor and the `EditorPanel` contract do not exist yet.

The native win-x64 deployment probe passed in both modes before later small edits to the probe's stage name and pick condition and to Help and hint wording; it has not been rerun on the final files. It covers the modes, caret and selection retention, keyboard resizing of the editor divider, typing-pause commits, an invalid title, and detaching and docking without reloading the player. The .NET suite passed 125 of 135 checks in one run; the other 10 are in H03, H04 and B05, which passed through `tools/Invoke-Checks.ps1`. Window captures showed the editor, collapsible sections, outline context menu and Focus mode; they cannot show the preview.

[Headless workspace tests](tests/Enlight.Tests/U01/WorkspaceTests.cs) run the editor with no window and a stand-in preview: modes, typing without Apply and undo, an invalid title, Add content, the outline menu by keyboard, the collapsible sections, the narrow-window drawer and detaching. Run them with `tools/Invoke-Checks.ps1 -Task U01`. They say nothing about the WebView preview.

Goo is now 0.34.3 and the workspace reaches the preview through `IPreview`. Neither change has been published or probed natively.

Not verified:

- Clicking a part in the preview to select it. The probe stage timed out after the layout change, cause unknown, and the click is now left out of the probe.
- The preview outline around the selection, the testing controls and the width notice, by eye.
- A quiz answer and score surviving mode changes. The probe shows only that the player is not reloaded.
- A second monitor, and recovering the detached window when one disconnects.
- Module panels and disabling and restoring a module in the new editor.

| Step | Scope | Focused verification |
| --- | --- | --- |
| 1 · Workspace shell | Move existing editors to the center. Add panes, modes, keyboard controls and local layout preferences. | Resize, collapse, reopen and reset at desktop and narrow widths. Switch modes with an unsaved draft and resume typing at the same caret. |
| 2 · Editing workflow | Add draft updates, contextual actions and collapsible settings. | Type rapidly, change selection immediately, undo, recover and save. Confirm invalid fields remain visible and recoverable. |
| 3 · Preview integration | Synchronize selection, separate authoring from testing and support detached preview. | Select two identically named components, answer a quiz, switch modes and reconnect the preview. Verify the answer, score and position survive. |
| 4 · Component rollout | Integrate the Markdown editor and specialized module panels as their contracts become available. Update [offline authoring guidance](docs/authoring.md) and contextual Help. | Exercise text, media, questions and a module using only the keyboard. Disable and restore a module without losing its content. |

Use focused checks for each step. Keep full release qualification in the [implementation plan](IMPLEMENTATION-PLAN.md).
