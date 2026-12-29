# F04 · Preview feasibility, partial

Local Windows ARM64 host from [F01](../F01/result.md), win-x64 Native AOT build under emulation. The two lesson fixtures in Preview.cpp contain inline HTML and CSS and require no server. The installed WebView2 runtime was present. A disconnected installation has not been tested.

- `./tools/Invoke-Checks.ps1 -Task F04` passed all five scheduling cases covering replacement, cancellation, failure, queued timer and disposal.
- `./tools/Publish-Native.ps1 -Rid win-x64` built the C++ bridge against Microsoft.Web.WebView2 1.0.4402.50 and ran the hidden preview. Two successive successful NavigationCompleted events produced “Local preview ready”. This checks loading only.
- The published shell reproduced Goo 0.34.2 IL2080 on the Cell closure and IL2114 on resolveTypeFlags, both involving reflected members that trimming may remove. IL3050 on WinApi.FnPtr concerns delegate marshalling. The [diagnostic list](../../tools/accepted-ilc-warnings.json) matches only the three observed members for development. Investigate input, rendering and callback failures on actual hardware before release. Any new diagnostic fails publishing.

## Remaining hands-on checks

1. On Windows x64 with networking disconnected, launch the published app at 100% scaling. Tab through the outline, activate both lessons with the keyboard and verify the right-hand preview changes.
2. Activate Focus preview. Use the keyboard to expand the disclosure. Tab back to the shell and check focus visibility and position.
3. Repeat at 150% and after resizing the window. Check clipping and overlap at the pane boundary.
4. With NVDA running, record the names, selected lesson, heading, expandable control state and focus return. Record actual OS, DPI, screen reader version and failures. Keep F04 open until observed.
