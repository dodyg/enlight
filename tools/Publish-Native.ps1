[CmdletBinding(DefaultParameterSetName='Default')]
param([Parameter(Mandatory)][ValidateSet('win-x64','win-arm64')][string]$Rid,
      [Parameter(ParameterSetName='Preview')][switch]$PreviewOnly,
      [Parameter(ParameterSetName='Deployment')][switch]$DeploymentOnly,
      [Parameter(ParameterSetName='Deployment')][string]$OfflineKit)
$ErrorActionPreference = 'Stop'
if ($OfflineKit -and !$DeploymentOnly) { throw "Use -OfflineKit with -DeploymentOnly." }
$root = Split-Path $PSScriptRoot
$output = Join-Path $root "artifacts/$Rid"
$arch = $Rid.Substring(4)
if ($env:VSCMD_ARG_TGT_ARCH -ne $arch) { throw "Enter the Visual Studio developer shell targeting $arch." }
$log = dotnet publish "$root/src/Enlight.Desktop" -c Release -r $Rid --self-contained true -p:PublishAot=true -p:PublishTrimmed=true -p:IlcTreatWarningsAsErrors=false -o $output
$publishExit = $LASTEXITCODE
$log | Write-Host
if ($publishExit) { exit $publishExit }
$known = Get-Content -Raw "$PSScriptRoot/accepted-ilc-warnings.json" | ConvertFrom-Json
foreach ($line in $log) {
    if ($line -match '\b(warning|error) [A-Z]+\d+' -and
        !($known | Where-Object { $line.Contains("warning $($_.code): $($_.member)(") })) {
        throw "Unexpected native diagnostic: $line"
    }
}
$web = dotnet msbuild "$root/src/Enlight.Desktop/Enlight.Desktop.csproj" -getProperty:PkgMicrosoft_Web_WebView2
if ($LASTEXITCODE -or !$web) { throw "WebView2 SDK unavailable" }
$work = New-Item -ItemType Directory -Force "$root/artifacts/bridge/$Rid"
Push-Location $work
try {
    cl.exe /nologo /EHsc /std:c++17 /MT /LD /O2 "/I$web/build/native/include" "$root/src/Enlight.Desktop/AccessibilityProbe.cpp" "$root/src/Enlight.Desktop/Preview.cpp" "$web/build/native/$arch/WebView2LoaderStatic.lib" user32.lib ole32.lib advapi32.lib version.lib shlwapi.lib /link "/OUT:$output/Enlight.Preview.dll" "/IMPLIB:Preview.lib"
    if ($LASTEXITCODE) { exit $LASTEXITCODE }
    $access = dotnet msbuild "$root/src/Enlight.Desktop/Enlight.Desktop.csproj" -getProperty:PkgGoo_Accessibility
    if ($LASTEXITCODE -or !$access) { throw "Goo.Accessibility unavailable" }
    Copy-Item "$access/LICENSE-MIT" "$output/AccessKit-LICENSE.txt"
    Copy-Item "$web/LICENSE.txt" "$output/WebView2-LICENSE.txt"
    $skia = dotnet msbuild "$root/src/Enlight.Assets/Enlight.Assets.csproj" -getProperty:NuGetPackageRoot
    if ($LASTEXITCODE -or !$skia) { throw "SkiaSharp package unavailable" }
    $packages = [xml](Get-Content "$root/Directory.Packages.props")
    $version = ($packages.Project.ItemGroup.PackageVersion | Where-Object Include -eq 'SkiaSharp.NativeAssets.Win32').Version
    Copy-Item "$skia/skiasharp.nativeassets.win32/$version/LICENSE.txt" "$output/SkiaSharp-LICENSE.txt"
    Copy-Item "$skia/skiasharp.nativeassets.win32/$version/THIRD-PARTY-NOTICES.txt" "$output/SkiaSharp-NOTICES.txt"
    # The preview serves the same player that a delivery package carries, from beside the executable.
    if (!(Test-Path "$root/src/Enlight.Player/node_modules")) { npm ci --prefix "$root/src/Enlight.Player"; if ($LASTEXITCODE) { exit $LASTEXITCODE } }
    npm run build --prefix "$root/src/Enlight.Player"
    if ($LASTEXITCODE) { exit $LASTEXITCODE }
    $player = New-Item -ItemType Directory -Force "$output/player"
    Copy-Item "$root/src/Enlight.Player/*.html", "$root/src/Enlight.Player/player.css" $player
    Copy-Item "$root/src/Enlight.Player/dist" $player -Recurse -Force
} finally { Pop-Location }
if ($LASTEXITCODE) { exit $LASTEXITCODE }
$exe = Get-Item "$output/Enlight.exe"
Write-Host "$Rid executable bytes: $($exe.Length)"
if ($PreviewOnly) {
    & $exe.FullName probe-preview
    exit $LASTEXITCODE
}
if (!$DeploymentOnly) {
    & $exe.FullName probe
    if ($LASTEXITCODE) { exit $LASTEXITCODE }
}
dotnet publish "$root/src/Enlight.Scripting.Worker" -r $Rid -c Release --self-contained true -p:PublishSingleFile=true -p:DebugType=none -o "$output/scripts"
if ($LASTEXITCODE) { exit $LASTEXITCODE }
if ($DeploymentOnly) {
    & "$PSScriptRoot/Test-Deployment.ps1" -Rid $Rid -OfflineKit $OfflineKit
    exit $LASTEXITCODE
}
& $exe.FullName probe-preview
if ($LASTEXITCODE) { exit $LASTEXITCODE }
& $exe.FullName probe-worker
exit $LASTEXITCODE
