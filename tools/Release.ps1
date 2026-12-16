[CmdletBinding()]
param(
    [string] $OutputDirectory,
    [switch] $SkipTests,
    [switch] $NoSource
)
# Builds only. Publishing a release is a separate explicit operation.
$ErrorActionPreference='Stop'
$root=Split-Path -Parent $PSScriptRoot
$stage=Join-Path ([IO.Path]::GetTempPath()) ('DiskLoom-Release-'+[Guid]::NewGuid().ToString('N'))
$payload=Join-Path $stage 'portable'
[void][IO.Directory]::CreateDirectory($payload)
$assets=Join-Path $stage 'assets'
[void][IO.Directory]::CreateDirectory($assets)
if (!$SkipTests) { & (Join-Path $PSScriptRoot 'Test.ps1') }
$exe=Join-Path $payload 'DiskLoom.exe'
& (Join-Path $root 'build.ps1') -Destination $exe | Out-Null
$version=[Reflection.AssemblyName]::GetAssemblyName($exe).Version.ToString(3)
$installer=& (Join-Path $PSScriptRoot 'New-Msi.ps1') -Executable $exe -Staging $stage
Copy-Item -LiteralPath $installer -Destination (Join-Path $assets 'DiskLoom-Setup.msi')
Copy-Item -LiteralPath (Join-Path $root 'Guide.html') -Destination (Join-Path $payload "盘序 DiskLoom $version 交互手册.html")
Copy-Item -LiteralPath (Join-Path $root '使用说明.txt') -Destination $payload
Copy-Item -LiteralPath (Join-Path $root 'LICENSE') -Destination (Join-Path $payload 'License.txt')
Add-Type -AssemblyName System.IO.Compression.FileSystem
$archive=Join-Path $assets 'DiskLoom-Portable.zip'
[IO.Compression.ZipFile]::CreateFromDirectory($payload,$archive,[IO.Compression.CompressionLevel]::Optimal,$false,[Text.Encoding]::UTF8)
if (!$NoSource) {
    $pending=git -C $root status --porcelain --untracked-files=normal
    if ($LASTEXITCODE -or $pending) {throw 'Commit the reviewed public source tree first, or use -NoSource for local smoke tests.'}
    git -C $root archive --format=zip "--prefix=DiskLoom-$version/" "--output=$(Join-Path $assets 'DiskLoom-Source.zip')" HEAD
    if ($LASTEXITCODE) {throw 'git archive failed.'}
}
$checks=@(Get-ChildItem -LiteralPath $assets -File | Sort-Object Name | ForEach-Object {
    (Get-FileHash -LiteralPath $_.FullName).Hash.ToLowerInvariant()+'  '+$_.Name
})
[IO.File]::WriteAllLines((Join-Path $assets 'SHA256SUMS.txt'),[string[]]$checks,[Text.Encoding]::ASCII)
if (!$OutputDirectory) {$OutputDirectory=Join-Path $root ('dist\DiskLoom-'+$version)}
$OutputDirectory=[IO.Path]::GetFullPath($OutputDirectory)
if (Test-Path -LiteralPath $OutputDirectory) {throw "Choose a fresh output directory. Assets remain at $assets"}
[void][IO.Directory]::CreateDirectory($OutputDirectory)
Get-ChildItem -LiteralPath $assets -File | Copy-Item -Destination $OutputDirectory
Copy-Item -LiteralPath $payload -Destination (Join-Path $OutputDirectory 'portable') -Recurse
Write-Output "DiskLoom $version   $OutputDirectory"
Write-Output $checks
