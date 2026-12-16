[CmdletBinding()]
param(
    [Parameter(Mandatory)] [string] $Executable,
    [Parameter(Mandatory)] [string] $Staging,
    [switch] $TestPackage
)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$work = Join-Path ([IO.Path]::GetFullPath($Staging)) ('msi-' + [Guid]::NewGuid().ToString('N'))
[void][IO.Directory]::CreateDirectory($work)
Copy-Item -LiteralPath $Executable -Destination (Join-Path $work 'DiskLoom.exe')
Copy-Item -LiteralPath (Join-Path $root 'LICENSE') -Destination (Join-Path $work 'License.txt')
Copy-Item -LiteralPath (Join-Path $root 'DirectoryAtlas.ico') -Destination (Join-Path $work 'DiskLoom.ico')
$framework = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
if (!(Test-Path -LiteralPath $framework)) { $framework = Join-Path $env:WINDIR 'Microsoft.NET\Framework\v4.0.30319' }
$compiler = Join-Path $framework 'csc.exe'
$builder = Join-Path $work 'WindowsInstaller.exe'
& $compiler /nologo /warnaserror+ /codepage:65001 /langversion:5 /optimize+ /target:exe "/out:$builder" (Join-Path $PSScriptRoot 'WindowsInstaller.cs')
if ($LASTEXITCODE) {throw 'Could not compile Windows Installer helper.'}
$directives = @(
    '.OPTION EXPLICIT', '.Set CabinetNameTemplate=payload.cab', '.Set DiskDirectoryTemplate=.',
    '.Set MaxDiskSize=0', '.Set Cabinet=ON', '.Set Compress=ON', '.Set CompressionType=LZX',
    '.Set CompressionMemory=21', 'DiskLoom.exe AppExe', 'License.txt License'
)
[IO.File]::WriteAllLines((Join-Path $work 'files.ddf'),$directives,[Text.Encoding]::ASCII)
Push-Location -LiteralPath $work
try {
    & (Join-Path $env:WINDIR 'System32\makecab.exe') /F files.ddf | Out-Null
    if ($LASTEXITCODE -or !(Test-Path -LiteralPath 'payload.cab')) {throw 'Windows MakeCab failed.'}
    $output = Join-Path $work 'DiskLoom-Setup.msi'
    $buildArgs = @($work, $output)
    if ($TestPackage) { $buildArgs += '--test' }
    & $builder @buildArgs | Write-Verbose
    if ($LASTEXITCODE) {throw 'Could not assemble the MSI package.'}
    Write-Output $output
} finally { Pop-Location }
