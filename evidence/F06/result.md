# F06 · Combined deployment probe, automated part passed

Run on 2026-12-29 at commit bfc81a1. Windows build 26300 ARM64 development host, win-x64 Native AOT build under emulation. MSVC 14.52.37032.0 targeting x64, installed WebView2 runtime 159.0.4402.78.

`./tools/Publish-Native.ps1 -Rid win-x64 -DeploymentOnly` exited 0 from the x64 Visual Studio developer shell. Publishing reported only the three accepted ILC diagnostics (IL2080, IL2114, IL3050). Enlight.exe is 12,696,064 bytes.

[Test-Deployment.ps1](../../tools/Test-Deployment.ps1) copied the listed payload into a new per-user folder for each mode, compared SHA-256 digests with the published files and launched the app from there with an empty browser profile. The `missing` mode leaves out the script worker. The probe folders were removed afterward.

| Stage | Worker timeout, ms | Worker missing, ms |
| --- | ---: | ---: |
| Initial preview | 810 | 711 |
| Windows UI Automation | 412 | 390 |
| Second lesson at 150% | 183 | 200 |
| First lesson | 200 | 203 |
| Preview focus | 201 | 203 |
| Tab to outline | 202 | 202 |
| Editor focus | 205 | 203 |
| Text input | 201 | 189 |
| Edited preview | 189 | 202 |
| Worker timeout and restart / unavailable | 1409 | 200 |
| Navigation after worker failure | 185 | 205 |
| Retained edit after worker failure | 202 | 187 |

One run per mode. Stages advance on a UI timer, so these times are progress records, not latency measurements.

## What passed

- UI Automation found both lesson buttons, the selected lesson state, the title field, the preview button and the expanded disclosure inside WebView2 (mask 63).
- Outline navigation, F6 into the preview, Tab back to the outline, F2 into the title field and Enter to apply the title.
- Preview bounds matched the pane boundary at 100% and at a simulated 150% scale with a resized window.
- The worker answered, was killed after a deliberate 500 ms hang, and a new worker answered. With the worker absent, launch failed as expected. In both modes navigation still worked and the edited title was retained.

## Limits of this evidence

- The window was offscreen. Keys were posted to the SDL queue or sent through the browser protocol, and the title text was inserted through Goo's text command. No physical keyboard was used.
- The edited preview stage checks the title held by the shell. It does not read the edited heading back from WebView2.
- The per-user folder was new, but the machine was the development host with the WebView2 runtime installed. This is not a clean or disconnected machine test.
- No native x64 hardware, real monitor DPI change or screen reader was tested. win-arm64 was not run.
- Digests confirm the copy only. There is no signing, installer or upgrade test. R03 owns these.

F06 depends on F04, whose [hands-on checks](../F04/result.md) remain open. Keep F06 open until they are observed.
