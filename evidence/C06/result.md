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

## Not observed

- F06, a dependency of C06, is still open behind the [F04 hands-on checks](../F04/result.md).
- "Two offline installations" was two device profiles on one connected machine, not two machines.
- The folder, open-file and save-file choosers were replaced in checks and never opened in the app. Ctrl+S, typing on a physical keyboard and a screen reader were not tried.
- The window has no quiz or media editing. Those edits in the checks go through the session.
- Archive, restore and Save As run on the window thread. A large course would freeze the window while they run. R01 measures size limits.
