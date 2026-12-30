# C06 · Shell connected to saved courses, partial

Run on 2026-12-29 on top of commit d6a1ad3 with these changes uncommitted. Windows build 26300 ARM64 development host. Fixtures are the starter course in [Templates.cs](../../src/Enlight.Desktop/Templates.cs) and a synthetic transcript.

## What passed

- `./tools/Invoke-Checks.ps1 -Task C06`, 5 of 5. The checks drive the launcher and course objects the window uses:
  - A lesson title edit, a quiz edit and move and a text asset, exported by one device profile and imported by another. Canonical content and the asset digest matched.
  - Autosaved changes kept after reopening, then returned to the last Save. The return replayed and could be undone.
  - A second writer and a damaged journal opened read-only. A copy got a new identity and its media. A project with an unknown required feature was not copied.
  - A refused journal write kept the course open, Save As kept the edit, and a second close discarded it.
  - A process killed before and after committing a quiz move reopened at the last committed revision.
- C02 3/3 with 2 proofs, C03 2/2, C04 4/4 and C05 3/3 after the core and storage changes.
- `./tools/Publish-Native.ps1 -Rid win-x64 -DeploymentOnly`, both modes, with only the three accepted ILC diagnostics. Each mode edited a title through Goo, then reopened the course, exported it, restored it and compared canonical content.
- The published app was launched normally under ARM64 emulation. The start screen, a recovered course with its preview, and Close course hiding the preview were checked in window captures. Buttons were invoked through UI Automation.

## Desktop and transfer recheck

Working tree based on `d70d671`, Windows ARM64 host running win-x64 Native AOT under emulation. [F04](../F04/result.md) and [F06](../F06/result.md) have passed.

- `./tools/Invoke-Checks.ps1 -Task C06` passed 6/6. The transfer case uses the same quiz fields, move and media commands as the editor. A separate process runs the autosave callback and is killed immediately after the database commit. Reopening offers recovery, and returning to the last manual save restores the original content. A failed save followed by more typing requires a fresh warning before discard.
- The focused C04 (4/4) and C05 (3/3) checks passed, including interruption during asset promotion and commit, failed migration and rollback.
- The two deployment fixtures use independent verified application copies, browser profiles and settings. WebView2 emulates offline networking. Both edit a lesson, type a question in the inspector, send Ctrl+S and check for the saved edits and absence of a pending recovery on reopen. The probes use process-local key events and Goo text commands.
- The first copy adds an image, a duplicate from a template and a dark theme to the edited fixture. The second copy restores the transferred archive, then reopens it read-only with a writer present. Both reads matched the sender's SHA-256 over canonical course data, module pins, theme and original media digests. Each asset is checked against its recorded hash.

## Deployment runs

The first extended deployment check passed both modes. After the final editor changes, `./tools/Publish-Native.ps1 -Rid win-x64 -DeploymentOnly -OfflineKit artifacts/Enlight-C06-win-x64.zip` built the executable but the timeout-worker fixture stalled at the “open lesson” keyboard step. The same executable then passed both modes and transfer with `./tools/Test-Deployment.ps1 -Rid win-x64 -OfflineKit artifacts/Enlight-C06-win-x64.zip`. The intermittent keyboard issue remains unresolved.

All 38 kit entries matched their source files. The development ZIP has SHA-256 `AEFBEA8B4B3BBEDDF819A6328B03E316023E69B8D95000EF0162E9C55529D396`. It excludes browser profiles and courses.

## Follow-up on the working tree based on 297ccb8

Windows ARM64, .NET 11, x64 Native AOT under emulation. The first deployment and same-binary recheck stalled in the timeout-worker fixture at “preview focus”. With the probe waiting for outline focus and printing the last key and HRESULT, F6 reached the editor with the row focused and WebView2 returned 0x80070057 from directional entry. The bridge now retries that specific rejection with programmatic focus. It propagates any remaining failure. The probe still requires a transfer and successful Tab return. Earlier intermittent failures at other keyboard stages have not been ruled out.

Recompiled the bridge with the x64 command from `tools/Publish-Native.ps1` and ran `./tools/Test-Deployment.ps1 -Rid win-x64 -OfflineKit artifacts/Enlight-warehouse-win-x64.zip`, then repeated without the kit argument. Both runs passed the timeout and missing-worker modes and the one-host writable and read-only transfer. Only the three already recorded Goo ILC warnings appeared in the native build.

All 39 development kit entries matched the published files, license and offline instructions. SHA-256 `60A2175097262F81F0B63A8EF50F126FCA36C8E0FE0BB89BB449CDC5B1D36C27`. This local artifact is outside Git and is distinct from the earlier kit above. Build a new kit from the same revision on another checkout if needed and record its own digest.

## Remaining qualification

Use the [offline procedure](offline.md) on two disconnected Windows installations. Only one host was available here. The native picker flow, a physical keyboard and preview and publishing of the transferred fixture on a separate receiver remain unobserved. The deployment probes publish their own fixtures before the transfer. Archive, restore and Save As still run on the window thread. R01 covers large project performance.
