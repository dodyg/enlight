# F04 · Preview feasibility, partial

Local Windows ARM64 host from [F01](../F01/result.md), win-x64 Native AOT build under emulation. The two lesson fixtures in Preview.cpp contain inline HTML and CSS and require no server. The installed WebView2 runtime was present. A disconnected installation has not been tested.

- `./tools/Invoke-Checks.ps1 -Task F04` passed all five scheduling cases covering replacement, cancellation, failure, queued timer and disposal.
- `./tools/Publish-Native.ps1 -Rid win-x64 -PreviewOnly` ran the Native AOT x64 probe under emulation with the locally installed WebView2 runtime. The host disabled networking for the embedded browser before loading the first activity. The probe checked navigator.onLine, accessible heading and disclosure names and an expanded-state property, focused the disclosure in the DOM and used a browser-local Enter key event to verify that the details opened. No desktop key injection was used.
- The probe exercised both directions of the outline keyboard handler, resized the hidden window and compared controller bounds with the Goo pane boundary at 100% and 150% UI scale. These measurements do not establish monitor DPI or human screen reader behavior. NVDA was not present at the standard installation path or on PATH. The app now uses F6 to enter the preview and F6 or Tab traversal to request focus back on the selected lesson.
- The published shell reproduced Goo 0.34.2 IL2080 on the Cell closure and IL2114 on resolveTypeFlags, both involving reflected members that trimming may remove. IL3050 on WinApi.FnPtr concerns delegate marshalling. The [diagnostic list](../../tools/accepted-ilc-warnings.json) matches only the three observed members for development. Investigate input, rendering and callback failures on actual hardware before release. Any new diagnostic fails publishing.

## Remaining hands-on checks

1. On Windows x64 with networking disconnected, launch the published app at 100% scaling. Tab through the outline, activate both lessons with the keyboard and verify the right-hand preview changes.
2. Activate Focus preview. Use the keyboard to expand the disclosure. Tab back to the shell and check focus visibility and position.
3. Repeat at 150% and after resizing the window. Check clipping and overlap at the pane boundary.
4. With NVDA running, record the names, selected lesson, heading, expandable control state and focus return. Record actual OS, DPI, screen reader version and failures. Keep F04 open until observed.
