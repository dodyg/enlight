# Larik ports

Source [3682178](https://github.com/dodyg/larik/tree/3682178c654e6845ea37c9014ed1756a4a1102b4) · [MIT notice](../third-party/Larik/LICENSE). These files are unchanged. F02 verifies build configuration and F03 verifies the tool manifest and report checker.

Source | Git blob | Destination
--- | --- | ---
global.json | b840a0cb07936155f2125b3e2b972a42823efc6f | global.json
Directory.Build.props | df990939e0dfb2b49caf566b72a850d6fd3e8e2f | Directory.Build.props
nuget.config | 765346e5343d46ac83654843869dc06b65b2bdc4 | nuget.config
dotnet-tools.json | b448c952f369dc0a55eed20eb7d8addf3adaceae | dotnet-tools.json
tools/Check-Reports.ps1 | 52357f1063faa4a5184cf0eed765613a35de6275 | tools/Check-Reports.ps1
LICENSE | 3095cc881283fd1c0e3c203598fb199958684e3b | third-party/Larik/LICENSE
src/Larik.Contracts/Larik.Contracts.csproj | 35e3d8428b7cfcc172d63391c605ca228f0e4703 | src/Enlight.Contracts/Enlight.Contracts.csproj

## Adapted and renamed sources

Destination paths mirror the source under Enlight names unless noted. Each task identifies the verification in the [plan](../IMPLEMENTATION-PLAN.md).

Source | Git blob | Changes and check
--- | --- | ---
Directory.Packages.props | 5dba1ea488db3aa0a5df465f8d7693068d8058b3 | F02–F05 · Select used dependencies and add WebView2
src/Larik.Application/Analysis.cs | 4200a1fc24d4964b335fe0fccdc39ac4d7b7d20b | F04 · Application interfaces renamed
src/Larik.Application/SaveCoordinator.cs | 4f8d2766969c38ae00943d4c0789c44e8e476467 | F04 · Extracted ITimers into Analysis.cs
src/Larik.Core/Larik.Core.fsproj | d961f5e72680e8583f5ae53eac8707e7543d8dc1 | F02 · Core project with Enlight compile list
src/Larik.Desktop/Larik.Desktop.csproj | fc1e52fc0e21440a117ee3dcbcaef792d18522ff | F02/F04 · Desktop project with new dependency set
src/Larik.Desktop/Program.cs | 984737b1849c55b933d70b7ca8f453e466a38b9f | F02 · Program.cs command dispatch for Enlight probes
src/Larik.Desktop/WorkspaceWindow.cs | e70bb631932da86c780fb67c40e6d325276cb4f0 | F04 · Workspace.cs Goo window lifecycle and panes
src/Larik.Reactive/Larik.Reactive.csproj | f14c26ef05555ead7d51fe343d400df5771db36d | F04 · Reactive project names
src/Larik.Reactive/LatestWork.cs | a83c4851e29b17630076bae1e62c27ffb806ed76 | F04 · Reactive namespace only
src/Larik.Reactive/Timers.cs | da935499f5e28e2e74788395775e9fb58ebcaaa2 | F04 · Reactive namespace only
src/Larik.Scripting.Hosting/Sandbox.cs | e1605fda22a7368cacc7436e3ebf1f8dfe0d8432 | F05 · Sandbox.cs identity, job failure probe
src/Larik.Scripting.Worker/Larik.Scripting.Worker.csproj | 7df3ca60e264c6f52ea40dd9d913b512758d95af | F05 · Single-file worker with Jint
src/Larik.Scripting.Worker/Program.cs | 84105b2e1995506c0aa3c2e7f64bc17b36dbdb50 | F05 · Program.cs adapted denial probes and bounded protocol
tests/Larik.Tests/Larik.Tests.csproj | 1dbc2fe37cde53924af4d8a3f4574884c60b3e2c | F02 · Test project with focused references
tests/Larik.Tests/P04/LatestWorkTests.cs | dabecd01baa65030e05b83c51d92e29167281dcd | F04 · Renamed test namespace
tests/Proofs/Larik.Proofs.csproj | b73c1234bb700ab30e550dc443731d30e9013d89 | F03 · Enlight.Proofs.csproj references Enlight.Core
tests/Proofs/Prove.cs | 19431914a2ce9901399eb8e390acae523b1afff8 | F03 · Extracted marker attributes in RevisionSpecs.cs
tests/Proofs/RevisionSpecs.cs | 9553582aac377707af16cc9b41ea916b118f1c1b | F03 · RevisionSpecs.cs with Enlight guard and negative control
tools/accepted-ilc-warnings.json | d35ff9933893325680f13abd879ffd5ffa009cad | F04 · Three reproduced Goo diagnostics only
tools/Invoke-Checks.ps1 | 27ff4dd3d164825e650bfcfbb91460900093c040 | F03 · Task filtering and fresh report directories
tools/Publish-Native.ps1 | 1cb0d265a7b97b1b6dc787495bdcfdaf7058a2c8 | F02/F05 · Adapted publish checks, worker and bridge
tools/Test-ReportGate.ps1 | 62d2c32d55a8b03911c6093e4118ad1ca7810d61 | F03 · Fixture selection and renamed test
src/Larik.Application/ProjectSession.cs | e5019ec0e33bf8418262079afdf319ab847ef820 | C02 · Commit-before-advance session
src/Larik.Application/SaveCoordinator.cs | 4f8d2766969c38ae00943d4c0789c44e8e476467 | C03 · Deadline and pending edit model in Storage/SaveCoordinator.cs
src/Larik.Core/Engine.fs | 15d2dd68ae0afc72e56ca11de2a86cdca6b2838e | C02 · Course decisions in Engine.fs
src/Larik.Core/Replay.fs | 1e339f2ccd738ce50c738863df0929e1a694a758 | C02 · Replay pattern in Application/ProjectSession.cs
src/Larik.Core/Tree.fs | 8bca950277f0c91f4491ef404c05b39d5aad5383 | C02 · Adapted hierarchy and ordering in Tree.fs
src/Larik.Storage/Larik.Storage.csproj | 3e048d977ea6a33b107826d89e8c0c5d193c3b6c | C03 · Reduced Storage project
src/Larik.Storage/Open.cs | dae479df322ff078ae189e6205808cf1f9b0915f | C03 · Project checks in Storage/Project.cs
src/Larik.Storage/Writer.cs | d8c21ddebc1080ba92f208243894d248e9fd1faf | C03 · Atomic update pattern in Storage/Project.cs
src/Larik.Assets/Import.cs | 49511e1fb8ef075f25f49b2f143701303c89cde2 | C04 · Assets/Raster.cs extraction, adapted media detection in Library.cs
src/Larik.Assets/Usage.cs | 73025d9259c936b3a4fb0cdf80328328fee824f5 | C04 · Assets/Library.cs, course node reference lookup
src/Larik.Desktop/WorkspaceWindow.cs | e70bb631932da86c780fb67c40e6d325276cb4f0 | F04 · Workspace.cs, keyboard routing and explicit focus handles
src/Larik.Search/Index.cs | d2f624e571baf613295c3801244876986d9ffce7 | C04 · Search/CourseIndex.cs, rebuild from course and asset fields
src/Larik.Search/Matching.cs | 9a90d8bc4206b0af782285ed859ff5a15e550640 | C04 · Search/Matching.cs, namespace change only
src/Larik.Storage/Archives.cs | 27a4f3b625b9711ad6157ce3c50e127818f1b285 | C05 · Storage/ArchiveChecks.cs and Transfer.cs, bounded extraction, pins and course history
src/Larik.Storage/Intents.cs | baaafe100a14027d1f3bf9c7c0ff0f0e1d159cc7 | C04 · Storage/AssetFiles.cs, single-writer SQLite intent with staged originals
src/Larik.Storage/Open.cs | dae479df322ff078ae189e6205808cf1f9b0915f | C04 · Storage/MappingRetry.cs, reused WAL mapping retry and narrowed lock retry
src/Larik.Storage/StorageFiles.cs | 9f9fb863b6e9ba5f05b7cec6de1044503726d714 | C05 · Inventory records, SHA-256 and verified staging
src/Larik.Desktop/Binder.cs | fed9885e3b69a8874b40eb4dccddd18c25de464b | F04 · Adapted accessible title input and submit handling in Workspace.cs
src/Larik.Desktop/Recents.cs | 3f8b1f86fd92efbb2e6e17ca8d8f63c6ee1d2e9a | C06 · Recents.cs without namespace, short place and clear list
src/Larik.Desktop/Launcher.cs | c5dbc69263a432361fa86cc576ed2c0560f4ba0d | C06 · Launcher.cs, course lifecycle without rename, backups or view. H02 · Workspace.Start and ModuleDesk adapt the session safe mode toggle for optional modules
src/Larik.Desktop/Desk.cs | f33884ec816c72ab85c235e037d0c96887d0482f | C06 · IPicker in Picker.cs. Desk.cs takes only the testable-window-actions pattern
src/Larik.Desktop/WorkspaceWindow.cs | e70bb631932da86c780fb67c40e6d325276cb4f0 | C06 · WindowPicker in Picker.cs
src/Larik.Desktop/GooDispatcher.cs | 743e18357fc21f70c0bbf937f0482971ff9c130e | C06 · Post only, in Picker.cs
src/Larik.Desktop/CombinedProbe.cs | 024ebe27b036775dbf9db13654d05b2779f63ff9 | F06 · Per-stage time and allocation evidence in a nonblocking window probe
src/Larik.Desktop/EditorBench.cs | de1510671c827ece4ca0119bbd6fed6be0d1c55b | F06 · Exercise real Goo text editing and verify retained input
installer/Install.ps1 | b82e379cdb78deba6b5f53060738d1b4f1f7ad07 | F06 · Temporary per-user version directories without shortcuts
installer/New-ReleaseManifest.ps1 | 69d1a2942565da45421c83dacef1bc8da7d62f77 | F06 · Local payload digest verification only. Signing remains R03.
src/Larik.Protocol/Protocol.cs | 8ca7d2933138e26c5e102a305ddef2bb2583863c | L01 · Strict source-generated options in Contracts/Learner.cs, adds refusal of unknown and duplicate properties
src/Larik.Contracts/Events.cs | 4ddc9034ed94370077ab985eefc3d164d3a29e9f | L01 · Discriminated record pattern only, learner events and messages in Contracts/Learner.cs
tests/Larik.Tests/L03/SyncTests.cs | 3c0663722e82578ec11f926845ee6313aed3385e | L01 · Shared fixture comparison pattern only, L01/PlayerContractTests.cs and Player/test/contract.mjs
src/Larik.Plugin.Abstractions/Larik.Plugin.Abstractions.csproj | 35e3d8428b7cfcc172d63391c605ca228f0e4703 | H01 · Plugin.Abstractions project, adds the Contracts reference
src/Larik.Plugin.Abstractions/Modules.cs | 2800c577f4f335ff65f674386922095245cc8912 | H01 · HelpTopic unchanged. API level, command, field, context and plugin contracts adapted to declared contributions, new validator, activity, theme, navigation and publisher kinds. Manuscript contributions, events, settings and extension data left out
src/Larik.Plugin.Hosting/Larik.Plugin.Hosting.csproj | 22afa1d705c7163f127c9194a8275741b593aad1 | H01 · Enlight project names
src/Larik.Plugin.Hosting/HelpRules.cs | e9d95e5d61090219c0a0112fe28c55c8b6d0fa25 | H01 · Namespace change only
src/Larik.Plugin.Hosting/PluginHost.cs | 188dda17c7d76a1dd7971d7e2c54c19e139138f3 | H01 · Atomic registration, limits, failure record and release over a bundled registry. Manifest checks and name reservation before module code runs. Listeners, settings and data access left out
tests/Larik.Tests/D11/PluginTests.cs | 379564d1b23ade42e09633f19f918422d25c5f4d | H01 · Registration, help, API range, safe mode, time limit and failure cases rewritten in H01/PluginTests.cs
src/Larik.Desktop/Updates.cs | e6be7be24dee8e823b3b9f35003845ca69b14489 | H02 · Signed list and digest verification in Plugin.Hosting/Packages.cs, over ZIP entries with a publisher-bound key. Install and rollback left out
src/Larik.Scripting.Hosting/Packages.cs | 26cf5033156e1feffb0ab84c0d0c655cc85ad569 | H02 · Read-without-running and returned refusals only, in Plugin.Hosting/Packages.cs
src/Larik.Scripting.Hosting/ScriptHost.cs | 3439e9e99083b52c26e3546cd8987ebc719ac087 | H03 · One sandboxed process for each run, bounded line reading, call limit and permission check at each request in Scripting.Hosting/ModuleWorker.cs and Plugin.Hosting/PackagedModules.cs. Proposals, events and storage left out
src/Larik.Scripting.Jint/Interpreter.cs | 989f79b733ccaa713aa8949f35b8a3be91650e9e | H03 · Restricted engine and prelude with one bridge in Scripting.Worker/Interpreter.cs, with Enlight registration and requests
src/Larik.Scripting.Worker/Program.cs | 84105b2e1995506c0aa3c2e7f64bc17b36dbdb50 | H03 · One JSON message on each line, as `--module` beside the F05 modes
src/Larik.Plugin.Hosting/PluginHost.cs | 188dda17c7d76a1dd7971d7e2c54c19e139138f3 | H03 · Listeners with a bounded queue each, over declared contributions
src/Larik.Desktop/Updates.cs | e6be7be24dee8e823b3b9f35003845ca69b14489 | H04 · Verify a copy before it takes its place, in Plugin.Hosting/ModuleStore.cs
src/Larik.Desktop/ModulesView.cs | 883ec8e995bfc3a00269a6a55bbc33bb7b853da2 | H04 · Page of modules with search, adapted to versions, pins and approvals in Desktop/ModulesView.cs
src/Larik.Scripting.Hosting/Grants.cs | c26dd4e67e691c1b7cdcefd6de3d14f9975e2fcf | H02 · Device-local grants bound to content and project in Plugin.Hosting/DeviceModules.cs. JSON file, folder in the key, a damaged file is an error
src/Larik.Desktop/Outliner.cs | b04f7e8aefef85df4ce8f6428cd2c438acc52124 | U01 · A grip as drag source and placement by height in the row, in Desktop/Authoring.cs
src/Larik.Desktop/HelpView.cs | 43430d475df7c17e9aa98ee9e682780e27fd2f00 | U01 · Grouped topic navigation and title-prioritized search adapted for the native Enlight help reader in Desktop/HelpView.cs and HelpGuide.cs
src/Larik.Desktop/HelpTopics.cs | 5e0047084839b57183a1619cd9634987ad523cfa | U01 · Built-in and module topic organization adapted to course-specific guides and inert manifest text in Desktop/HelpGuide.cs
src/Larik.Desktop/Look.cs | ecb4e0692c423b58b0cba02da765a731e32d842a | Desktop · selected SVG paths, icon cache, theme scope and recent-item row adapted in Studio.cs and Workspace.cs. Kit.Search adapted for Escape handling in HelpView.cs

U02 took no further Larik source. It builds on the C04 asset import already recorded above. Larik's review templates and format bar solve different problems (review checklists, and rich-text spans in a document model Enlight does not have).
src/Larik.Markdown/Parser.cs | 81b12c7370f75bba7cd390d42b80bcd4e1a1a2a6 | MD01 · From local commit 5177bf5: parser configuration and source locations only, in Enlight.Application/Markdown.cs. Manuscript directives, citations and YAML left out. D01 checks.
src/Larik.Editor/Formatting.cs | b4215868f566aa1e41309eef2f36ed963b30f294 | MD02 · From local commit 5177bf5: now internal in Enlight.Desktop/Formatting.cs, with table and callout commands added. D02 checks.
