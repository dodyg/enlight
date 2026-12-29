# F01 · Windows development inventory

Enlight base e8a064b, main, existing plan and documentation preserved. Verified clean Larik reference checkout at 3682178c654e6845ea37c9014ed1756a4a1102b4 via git rev-parse and status. See [port register](../../docs/ports.md).

- Windows build 26300 ARM64. No physical x64 runner attached. Use Windows x64 emulation for development and a Windows x64 CI job for native verification. Reserve reference hardware measurements for R01.
- dotnet --info and --list-sdks confirmed SDK 11.0.101, runtime 11.0.1 and cached win-x64 ILCompiler 11.0.1. Get-Command cl.exe,link.exe succeeded after entering VS 18 Insiders developer shell with host_arch=arm64 and arch=x64. Both file versions 14.52.37035.0. Windows SDK 10.0.26100.0.
- Edge 159.0.4402.72, WebView2 runtime 159.0.4402.78 and Chrome 159.0.8154.113 installed. Node 26.8.2, npm 11.19.1. Pin local TypeScript in F03. Installed runtime availability does not prove clean offline distribution. F04 and F06 own preview and deployment checks.
- Inspected cached NuGet manifests for the pinned Larik versions. MIT covers FSharp.Core, Microsoft.Data.Sqlite, Goo 0.34.2, Goo.Widgets 0.25.0, R3, SkiaSharp and native assets, TUnit, fake time and DotNetProve 0.1.19. Markdig and Jint use BSD-2-Clause, FsCheck BSD-3-Clause. LeanCorpus 4.2.2 ships Apache 2.0 in LICENCE. Recheck transitive and redistributed files at R03.
- No staging owner, credentials, upload limits or signing authority specified. H02 owns trust configuration, R03 release signing and R02 confirmation of staging targets for SCORM 1.2 and 2004 4th Edition. Keep these external checks pending. Next F02.
