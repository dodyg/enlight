# Enlight

Enlight is a prototype desktop-first tool for authoring responsive learning courses offline. The design supports publishing one editable course through independent plugins, starting with SCORM 1.2 and SCORM 2004 4th Edition. The [publishing roadmap](docs/requirements.md#publisher-roadmap) also covers SCORM 2004 3rd Edition, xAPI, cmi5 and standalone HTML5.

See the [product requirements](docs/requirements.md) for the authoring workflow, plugin contracts, SCORM profiles and release tests.

## In-app help

Choose **Help** or press **F1** for an offline guide to the current screen. Start with **Your first course** for a short walkthrough. Use **Ctrl+F** to search topic titles and instructions, then **Esc** to return to your work. See [using Help](docs/authoring.md#using-help).

## Run the prototype

On Windows with the pinned .NET SDK and Visual Studio C++ developer shell targeting x64, run the following commands in PowerShell. The preview requires the WebView2 runtime.

```powershell
./tools/Publish-Native.ps1 -Rid win-x64
./artifacts/win-x64/Enlight.exe
```

The native prototype creates, opens and saves `.enlight` courses, recovers unsaved changes and exports and imports archives. The [authoring workspace](docs/authoring.md) supports lesson, quiz and media editing. Built-in [publishers](docs/publishing.md) produce SCORM 1.2 and SCORM 2004 4th Edition packages. LMS qualification remains open.

Run a focused check with `./tools/Invoke-Checks.ps1 -Task C04` for asset recovery and search, `-Task C05` for archives, `-Task C06` for the shell and saved courses, or `-Task F04` for scheduling. Use `./tools/Publish-Native.ps1 -Rid win-x64 -PreviewOnly` for the native preview probe. See the [implementation plan](IMPLEMENTATION-PLAN.md), [Larik reuse inventory](docs/larik-reuse.md) and [port register](docs/ports.md).

The [desktop architecture](docs/architecture.md) follows [Larik](https://github.com/dodyg/larik) for the .NET 11 Native AOT shell, Goo workspace, F# domain engine, SQLite storage and isolated extensions. A shared HTML5 player serves preview and publishing.

To prepare the [C06 offline handoff](evidence/C06/offline.md) in the x64 Visual Studio developer shell, use `./tools/Publish-Native.ps1 -Rid win-x64 -DeploymentOnly -OfflineKit artifacts/Enlight-C06-win-x64.zip`. Choose a new output path for each run. The ZIP contains the verified desktop build and instructions, without test profiles.
