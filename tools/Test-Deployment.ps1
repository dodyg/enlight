# F06 development fixture. No shortcuts, registry changes, update keys or project data.
param([ValidateSet('win-x64','win-arm64')][string]$Rid = 'win-x64')
$ErrorActionPreference = 'Stop'
$source = Join-Path (Split-Path $PSScriptRoot) "artifacts/$Rid"
$payload = @(
    'Enlight.exe', 'Enlight.Preview.dll', 'SDL3.dll', 'e_sqlite3.dll',
    'goo-accesskit-0.23.dll', 'AccessKit-LICENSE.txt', 'libSkiaSharp.dll', 'SkiaSharp-LICENSE.txt', 'SkiaSharp-NOTICES.txt',
    'goo-harfbuzz.dll', 'goo-harfbuzz-gpu.dll', 'Vulkan/Runtime/HarfBuzz-COPYING.txt',
    'WebView2-LICENSE.txt', 'scripts/Enlight.Scripting.Worker.exe'
)
$payload += Get-ChildItem -LiteralPath (Join-Path $source 'player') -Recurse -File |
    ForEach-Object { [IO.Path]::GetRelativePath($source, $_.FullName).Replace('\', '/') }
$manifest = foreach ($name in $payload) {
    $path = Join-Path $source $name
    if (!(Test-Path -LiteralPath $path -PathType Leaf)) { throw "Missing published file $name" }
    @{ path = $name; sha256 = (Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash.ToLowerInvariant() }
}
$base = [IO.Path]::GetFullPath((Join-Path $env:LOCALAPPDATA 'Enlight/DeploymentProbes'))
$run = [guid]::NewGuid().ToString('N')
$root = Join-Path $base $run
New-Item -ItemType Directory -Path $root | Out-Null
try {
    foreach ($mode in 'timeout','missing') {
        $installRoot = Join-Path $root $mode
        $target = Join-Path $installRoot 'versions/0.1.0'
        New-Item -ItemType Directory -Path $target | Out-Null
        foreach ($file in $manifest) {
            if ($mode -eq 'missing' -and $file.path.StartsWith('scripts/')) { continue }
            $to = Join-Path $target $file.path
            New-Item -ItemType Directory -Force -Path (Split-Path $to) | Out-Null
            Copy-Item -LiteralPath (Join-Path $source $file.path) -Destination $to
            if ((Get-FileHash -LiteralPath $to -Algorithm SHA256).Hash -ne $file.sha256) {
                throw "Deployment checksum mismatch for $($file.path)"
            }
        }
        Set-Content -LiteralPath (Join-Path $installRoot 'current.txt') -Value '0.1.0' -NoNewline
        # Run outside the repository, without any prior project or browser profile.
        Push-Location $installRoot
        try {
            $version = Get-Content -Raw -LiteralPath 'current.txt'
            Write-Host "F06 $Rid $mode"
            & (Join-Path $installRoot "versions/$version/Enlight.exe") probe-deployment (Join-Path $installRoot 'profile') $mode
            if ($LASTEXITCODE -ne 0) { throw "Deployment probe $mode failed with exit $LASTEXITCODE" }
        } finally { Pop-Location }
    }
} finally {
    # Only this invocation's unique child of the per-user probe folder is disposable.
    $resolved = (Resolve-Path -LiteralPath $root).ProviderPath
    if ((Split-Path $resolved) -ne $base -or (Split-Path $resolved -Leaf) -ne $run -or
        (Get-Item -LiteralPath $resolved).Attributes.HasFlag([IO.FileAttributes]::ReparsePoint)) {
        throw "Unexpected probe directory. Cleanup stopped."
    }
    # WebView2 can hold the fresh profile lock for several seconds after the shell exits.
    $deadline = [DateTime]::UtcNow.AddSeconds(20)
    while ($true) {
        try {
            Remove-Item -LiteralPath $resolved -Recurse -Force -ErrorAction Stop
            break
        } catch {
            if ([DateTime]::UtcNow -ge $deadline) { throw }
            Start-Sleep -Milliseconds 250
        }
    }
}
