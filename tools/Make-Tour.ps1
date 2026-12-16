[CmdletBinding()]
param([string] $FFmpeg,[string] $OutputFile)
# Render only our WPF demo windows. The desktop, real scans and user accounts are not recorded.
$ErrorActionPreference='Stop'
$root=Split-Path -Parent $PSScriptRoot
if (!$FFmpeg) {$FFmpeg=(Get-Command ffmpeg.exe -CommandType Application -ErrorAction Stop | Select-Object -First 1).Source}
$FFmpeg=(Resolve-Path -LiteralPath $FFmpeg).ProviderPath
$work=Join-Path ([IO.Path]::GetTempPath()) ('DiskLoom-tour-'+[guid]::NewGuid().ToString('N'))
[void][IO.Directory]::CreateDirectory($work)
if (!$OutputFile) {$OutputFile=Join-Path $work 'tour.mp4'}
if (Test-Path -LiteralPath $OutputFile) {throw 'Please choose a new output file.'}
$render=Join-Path $work 'render.exe'
& (Join-Path $root 'build.ps1') -Destination $render -TestSource (Join-Path $PSScriptRoot 'RenderProduct.cs') | Out-Null
& $render $work --tour
if ($LASTEXITCODE) {throw 'Capture failed.'}
$compiler=Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (!(Test-Path -LiteralPath $compiler)) {$compiler=Join-Path $env:WINDIR 'Microsoft.NET\Framework\v4.0.30319\csc.exe'}
$film=Join-Path $work 'walkthrough.exe'
& $compiler /nologo /codepage:65001 /langversion:5 /optimize+ /warnaserror+ /reference:System.Drawing.dll "/out:$film" (Join-Path $PSScriptRoot 'Walkthrough.cs')
if ($LASTEXITCODE) {throw 'Walkthrough build failed.'}
& $film $work (Join-Path $root 'DirectoryAtlas.ico') $FFmpeg $OutputFile
if ($LASTEXITCODE) {throw 'Film export failed.'}
Write-Output $OutputFile
