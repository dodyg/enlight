[CmdletBinding()]
param(
    [Parameter(Mandatory,ParameterSetName='Focused')][ValidatePattern('^[A-Z][0-9]{2}$')][string]$Task,
    [Parameter(Mandatory,ParameterSetName='Release')][switch]$Full
)
$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $true
$env:TESTINGPLATFORM_TELEMETRY_OPTOUT = '1'
Push-Location (Split-Path $PSScriptRoot)
try {
    $required = Get-Content tests/required-checks.json -Raw | ConvertFrom-Json -AsHashtable
    $filter = @()
    if (!$Full) {
        $Task = $Task.ToUpperInvariant()
        $required.tests = @($required.tests | Where-Object { $_.StartsWith("Enlight.Tests.$Task.") })
        if (!$required.tests.Count) { throw "No checks registered for $Task" }
        $filter = @('--treenode-filter', "/*/Enlight.Tests.$Task/*/*")
        if ($Task -notin 'F03','C02') { $required.proofs = @{} }
    }
    $name = if ($Full) { 'release' } else { $Task }
    $reports = (New-Item -Force -ItemType Directory "artifacts/reports/$name/$([guid]::NewGuid())").FullName
    Write-Host "Running $name checks in $reports"
    # Built first: the L02 browser fixture loads the compiled player.
    if ($Full -or $Task -in 'F03','L01','L02','L03','U02','U03','U04','U05','B06','B01','B02','B03','B04','B05','D01','D02','D03','D05','A01','A02','Q01','X02','A03','Y02','I03','D06','E02','I10','QA02','MD04','I01','I02','AUTH04','QA04','MEDIA01','ASMT02','ASMT02','DESIGN01','I04','QA05','ASMT01','I12','Y06','Y06','AUTH05','MOD01','X03','MEDIA03','I06','I13','I14','I15','I16','I19','I21','I27','I29','Y01','AUTH07') {
        npm.cmd --prefix src/Enlight.Player ci --ignore-scripts --no-audit --no-fund
        npm.cmd --prefix src/Enlight.Player run build
    }
    # H03, H04 and B05 run packages in the worker as it is shipped.
    if ($Full -or $Task -in 'H03','H04','B05') {
        dotnet publish src/Enlight.Scripting.Worker -r win-x64 -c Release --self-contained true -p:PublishSingleFile=true -p:DebugType=none -o artifacts/worker
        $env:ENLIGHT_WORKER = (Resolve-Path artifacts/worker/Enlight.Scripting.Worker.exe).Path
    }
    $required | ConvertTo-Json -Depth 5 | Set-Content "$reports/register.json"
    dotnet run --project tests/Enlight.Tests -c Release -- @filter --report-trx --report-trx-filename tests.trx --results-directory $reports
    if ($required.proofs.Count) {
        dotnet tool restore
        dotnet build tests/Proofs -c Release
        dotnet dotnet-prove tests/Proofs/bin/Release/net11.0/Enlight.Proofs.dll --report json > "$reports/proofs.json"
    } else {
        '{"checks":[]}' | Set-Content "$reports/proofs.json"
    }
    if ($Full -or $Task -eq 'L01') { node src/Enlight.Player/test/contract.mjs }
    & "$PSScriptRoot/Check-Reports.ps1" -TestReport "$reports/tests.trx" -ProofReport "$reports/proofs.json" -Register "$reports/register.json"
    if ($LASTEXITCODE) { throw 'Report validation failed' }
    $reports | Set-Content "artifacts/reports/$name/latest.txt"
} finally {
    Pop-Location
}
