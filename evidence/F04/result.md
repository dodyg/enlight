# F04 · Preview feasibility, partial

Local Windows ARM64 host from [F01](../F01/result.md), win-x64 Native AOT build under emulation. The two lesson fixtures in Preview.cpp contain inline HTML and CSS and require no server. The installed WebView2 runtime was present. A disconnected installation has not been tested.

- `./tools/Invoke-Checks.ps1 -Task F04` passed all five scheduling cases covering replacement, cancellation, failure, queued timer and disposal.
- `./tools/Publish-Native.ps1 -Rid win-x64 -PreviewOnly` ran the Native AOT x64 probe under emulation with the locally installed WebView2 runtime. The host disabled networking for the embedded browser before loading the first activity. The probe checked navigator.onLine, accessible heading and disclosure names and an expanded-state property, focused the disclosure in the DOM and used a browser-local Enter key event to verify that the details opened. No desktop key injection was used.
- The probe exercised both directions of the outline keyboard handler, resized the hidden window and compared controller bounds with the Goo pane boundary at 100% and 150% UI scale. These measurements do not establish monitor DPI or human screen reader behavior. NVDA was not present at the standard installation path or on PATH. The app now uses F6 to enter the preview and F6 or Tab traversal to request focus back on the selected lesson.
- The published shell reproduced Goo 0.34.2 IL2080 on the Cell closure and IL2114 on resolveTypeFlags, both involving reflected members that trimming may remove. IL3050 on WinApi.FnPtr concerns delegate marshalling. The [diagnostic list](../../tools/accepted-ilc-warnings.json) matches only the three observed members for development. Investigate input, rendering and callback failures on actual hardware before release. Any new diagnostic fails publishing.

## Hands-on round 1, 2026-12-29

The user ran the published win-x64 build of commit cccaa8c (the authoring workspace, which replaced the two inline fixtures) on the same ARM64 host under emulation, Windows 10.0.26300, with the starter course. The observations are the user's; the display scales were read from Windows.

| Check | Result |
| --- | --- |
| Up and Down select rows of the outline | Passed |
| F6 enters the preview, Tab shows a focus ring (on Suspend), F6 returns to the selected lesson | Passed |
| Tab through the preview returns to the selected lesson | Passed, 10 of 10 |
| Enter opens "What if the route is blocked?" and shows the answer | Passed |
| Moving to another monitor, resizing the window and dragging both dividers: preview stays in its pane | Passed |
| F6 and Tab at 150% and on the 100% monitor | Passed |
| With Wi-Fi off, launch, open the course and see the lesson | Passed |

F6 was not counted over repeated runs. Creating the course by keyboard alone was not separately confirmed. An early "something failed" report was traced to unclear instructions, and no failure was reproduced.

## Hands-on round 2, 2026-12-29, NVDA 2026.3

Same build and course. The wording is what the user copied from NVDA's Speech viewer or typed.

| Check | NVDA said | Result |
| --- | --- | --- |
| Selected lesson in the outline | "Lesson 2, Marked walkways toggle button pressed" | Passed |
| Entering the preview with F6 and Tab | "button suspend" | Passed |
| Headings with H | "Lesson preview document", "heading level 3 Marked walkways", "Text heading level 4", "Walkway check heading level 4" | Passed |
| Expandable control, before and after Enter | "What if the route is blocked? button collapsed", "expanded" | Passed |
| Returning with F6 | "Lesson 2, Marked walkways toggle button pressed" | Passed |

For U04: an outline row is announced as a toggle button, not a tree item, and the component title "Text" is read as a heading in the preview.

## Still open

Physical x64 hardware has not been used. Every observation above is from the x64 build under emulation on ARM64.
