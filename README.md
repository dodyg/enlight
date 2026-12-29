# Enlight

Enlight is a prototype desktop-first tool for authoring responsive learning courses offline. The design supports publishing one editable course through independent plugins, starting with SCORM 1.2 and SCORM 2004 4th Edition. The [publishing roadmap](docs/requirements.md#publisher-roadmap) also covers SCORM 2004 3rd Edition, xAPI, cmi5 and standalone HTML5.

See the [product requirements](docs/requirements.md) for the authoring workflow, plugin contracts, SCORM profiles and release tests.

## Run the prototype

On Windows with the pinned .NET SDK and Visual Studio C++ developer shell targeting x64, run the following commands in PowerShell. The preview requires the WebView2 runtime.

```powershell
./tools/Publish-Native.ps1 -Rid win-x64
./artifacts/win-x64/Enlight.exe
```

The native prototype displays two sample lessons. Course editing, SQLite recovery and worker containment have separate development checks. The preview is not yet wired to saved projects or SCORM publishing.

Run a focused check with `./tools/Invoke-Checks.ps1 -Task C04` for asset recovery and search, `-Task C05` for archives, or `-Task F04` for scheduling. Use `./tools/Publish-Native.ps1 -Rid win-x64 -PreviewOnly` for the native preview probe. See the [implementation plan](IMPLEMENTATION-PLAN.md), [Larik reuse inventory](docs/larik-reuse.md) and [port register](docs/ports.md).

The [desktop architecture](docs/architecture.md) follows [Larik](https://github.com/dodyg/larik) for the .NET 11 Native AOT shell, Goo workspace, F# domain engine, SQLite storage and isolated extensions. A shared HTML5 player serves preview and publishing.
