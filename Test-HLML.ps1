# Run against reviewed HLML Studio sources. Build and run tests in a new directory.
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$SourceRoot,
    [Parameter(Mandatory)][string]$Stage,
    [string]$GameExe
)
$ErrorActionPreference = 'Stop'
$root = (Resolve-Path -LiteralPath $SourceRoot).Path
if ($GameExe) { $GameExe = (Resolve-Path -LiteralPath $GameExe).Path }
if (Test-Path -LiteralPath $Stage) { throw 'Choose a new, empty staging path.' }
$target = [IO.Path]::GetFullPath($ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($Stage))
if ($target.StartsWith($root.TrimEnd('\') + '\', [StringComparison]::OrdinalIgnoreCase)) {throw 'Stage must be outside the source tree.'}
$inputs = @('Source','Checks','Mods\ResponseControl.ini','Aircraft\Active.hlplane','README.txt','Studio.ini','0Harmony.dll','Harmony-LICENSE.txt')
foreach ($rel in $inputs + @('Source\Build.ps1','Checks\Fixture.cs')) {
    if (!(Test-Path -LiteralPath (Join-Path $root $rel))) {throw "Missing source input $rel"}
}
[void][IO.Directory]::CreateDirectory($target)
foreach ($rel in $inputs) {
    $to = Join-Path $target $rel
    [void][IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($to))
    Copy-Item -LiteralPath (Join-Path $root $rel) -Destination $to -Recurse
}
function Invoke-StudioOffline([string]$folder,[string[]]$options) {
    $p = Start-Process -FilePath (Join-Path $folder 'HLML.exe') -WorkingDirectory $folder -ArgumentList $options -PassThru -Wait -WindowStyle Hidden
    if ($p.ExitCode -ne 0) {
        Get-Content -LiteralPath (Join-Path $folder 'BuildCheck.log') -Tail 10 -ErrorAction SilentlyContinue
        throw "HLML failed during $($options[0])"
    }
}
function Assert-Entries($archive,[string[]]$expected) {
    $names = @($archive.Entries | ForEach-Object { $_.FullName })
    if ($names.Count -ne $expected.Count -or (Compare-Object -ReferenceObject $expected -DifferenceObject $names -CaseSensitive)) {
        throw "Unexpected ZIP manifest. Review these entries before sharing. $names"
    }
}
Push-Location -LiteralPath $target
try {
    & .\Source\Build.ps1
    $compiler = "$env:windir\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
    & $compiler /nologo /target:exe /platform:x64 /optimize+ /out:Fixture.exe /r:0Harmony.dll /r:HLML.exe /r:System.Numerics.dll /r:System.Drawing.dll .\Checks\Fixture.cs
    if ($LASTEXITCODE) {throw 'Fixture compilation failed.'}
    & .\Fixture.exe
    if ($LASTEXITCODE) {throw 'Synthetic checks failed.'}
    Invoke-StudioOffline $target @('--preview')
    if ((Get-Item -LiteralPath 'Preview.png').Length -lt 100) {throw 'Preview was empty.'}
    Invoke-StudioOffline $target @('--export')
    $archives = @(Get-ChildItem -File -Filter '*.zip')
    if ($archives.Count -ne 1) {throw 'Expected one exported ZIP.'}
    $zip = $archives[0].FullName
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    $release = [IO.Compression.ZipFile]::OpenRead($zip)
    try {
        Assert-Entries $release @('HLML.exe','0Harmony.dll','Harmony-LICENSE.txt','Aircraft/Active.hlplane','Mods/ResponseControl.ini','Studio.ini','README.txt')
    } finally { $release.Dispose() }
    $unpacked = Join-Path $target 'Extracted'
    [IO.Compression.ZipFile]::ExtractToDirectory($zip,$unpacked)
    $model = [IO.Compression.ZipFile]::OpenRead((Join-Path $unpacked 'Aircraft\Active.hlplane'))
    try { Assert-Entries $model @('Aircraft.ini','Model.obj','Model.mtl') } finally { $model.Dispose() }
    foreach ($rel in 'HLML.exe','0Harmony.dll','Harmony-LICENSE.txt') {
        if ((Get-FileHash -LiteralPath $rel).Hash -ne (Get-FileHash -LiteralPath (Join-Path $unpacked $rel)).Hash) {throw "Export mismatch for $rel"}
    }
    Invoke-StudioOffline $unpacked @('--preview')
    if ($GameExe) {
        Invoke-StudioOffline $unpacked @('--check',('"{0}"' -f $GameExe))
        Get-Content -LiteralPath (Join-Path $unpacked 'BuildCheck.log') -Tail 8
    } else {Write-Output 'Game compatibility was skipped.'}
    Write-Output "Offline checks passed. No gameplay tested. Candidate ZIP at $zip"
} finally { Pop-Location }


