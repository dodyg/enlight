# Exercise the SDK without installing packages on the developer's device.
[CmdletBinding()]
param([Parameter(Mandatory)][string]$Worker)
$ErrorActionPreference = 'Stop'
$workerFile = (Resolve-Path -LiteralPath $Worker).Path
$repo = Split-Path $PSScriptRoot
$moduleHost = Join-Path $repo 'tools/Enlight.ModuleHost'
dotnet build $moduleHost -c Release -v:q
if ($LASTEXITCODE) { throw 'Could not build ModuleHost.' }
$dll = Join-Path $moduleHost 'bin/Release/net11.0/Enlight.ModuleHost.dll'
function Invoke-ModuleSdkCheck {
    dotnet $dll @args
    if ($LASTEXITCODE) { throw "ModuleHost failed: $args" }
}
$temporary = [IO.Directory]::CreateTempSubdirectory('enlight-sdk-')
$folder = $temporary.FullName
$key = [Security.Cryptography.ECDsa]::Create()
try {
    $catalog = [IO.Directory]::CreateDirectory((Join-Path $folder 'catalog')).FullName
    $note = Join-Path $folder 'note'
    $sample = Join-Path $repo 'sdk/checklist'
    Invoke-ModuleSdkCheck new $note org.example.note
    Invoke-ModuleSdkCheck lint $sample
    Invoke-ModuleSdkCheck test $note --worker $workerFile
    $output = @('lint', 'test', 'quit') | dotnet $dll console $note --worker $workerFile
    if ($LASTEXITCODE -or !($output -match 'Passed\.')) { throw 'Sandbox failed.' }
    [IO.File]::WriteAllText("$folder/key.pem", $key.ExportPkcs8PrivateKeyPem())
    [IO.File]::WriteAllText("$folder/public.pem", $key.ExportSubjectPublicKeyInfoPem())
    Invoke-ModuleSdkCheck pack $note "$catalog/note.enlplugin" --key "$folder/key.pem"
    Invoke-ModuleSdkCheck catalog $catalog Sample --key "$folder/key.pem"
    Invoke-ModuleSdkCheck verify $catalog Sample --public "$folder/public.pem"
    Invoke-ModuleSdkCheck pack $sample "$catalog/checklist.enlplugin" --key "$folder/key.pem"
    $PSNativeCommandUseErrorActionPreference = $false
    dotnet $dll verify $catalog Sample --public "$folder/public.pem" 2>$null
    if ($LASTEXITCODE -ne 1) { throw 'Accepted changed inventory.' }
    Write-Host 'Passed SDK checks and rejected the changed inventory.'
    $global:LASTEXITCODE = 0
}
finally {
    $key.Dispose()
    # The only disposable directory is the unique child created above.
    if ($temporary.Parent.FullName -eq [IO.DirectoryInfo]::new([IO.Path]::GetTempPath()).FullName.TrimEnd([IO.Path]::DirectorySeparatorChar) -and
        $temporary.Name.StartsWith('enlight-sdk-')) {
        Remove-Item -LiteralPath $temporary.FullName -Recurse -Force
    }
}
