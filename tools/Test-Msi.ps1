[CmdletBinding()]
param([string] $Staging = [IO.Path]::GetTempPath(), [switch] $ExerciseInstall)
# Only a package built here with fresh product, component and folder IDs may be installed.
$ErrorActionPreference='Stop'
$root=Split-Path -Parent $PSScriptRoot
$work=Join-Path ([IO.Path]::GetFullPath($Staging)) ('DiskLoom-MsiCheck-'+[guid]::NewGuid().ToString('N'))
[void][IO.Directory]::CreateDirectory($work)
$program=Join-Path $work DiskLoom.exe
& (Join-Path $root 'build.ps1') -Destination $program | Out-Null
$msi=& (Join-Path $PSScriptRoot 'New-Msi.ps1') -Executable $program -Staging $work -TestPackage
$msi=$msi.ToString().Trim()
$folder=Split-Path -Parent $msi
$proof=Get-Content -LiteralPath (Join-Path $folder 'proof.txt') -Encoding UTF8
if ($proof[1] -notmatch '^DiskLoom-Test-[0-9A-F]{8}$' -or $proof[0] -notlike "{$($proof[1].Substring(14))*") {throw 'Invalid test product'}
$dir=Join-Path $env:LOCALAPPDATA ('Programs\'+$proof[1])
$shortcut=Join-Path ([Environment]::GetFolderPath('Programs')) ($proof[1]+'.lnk')
$target=Join-Path $dir 'DiskLoom.exe'
$hash=(Get-FileHash -LiteralPath $program).Hash

function Invoke-TestInstaller([string] $Action,[string] $Name,[string] $Extra='') {
    $log=Join-Path $work "$Name.log"
    $parameters="$Action ""$msi"" /qn /norestart /L*v ""$log"" $Extra"
    $p=Start-Process -FilePath (Join-Path $env:WINDIR 'System32\msiexec.exe') -ArgumentList $parameters -PassThru -Wait -WindowStyle Hidden
    if ($p.ExitCode -ne 0) {throw "MSI $Name failed ($($p.ExitCode)). See $log"}
    Write-Output "OK MSI $Name"
}

# Use MSI's own engine in UI-less read-only mode, including AppSearch. Extracting an
# administrative image does not exercise the .NET Framework launch condition.
function Test-InstallPlan {
    $wi=New-Object -ComObject WindowsInstaller.Installer
    $session=$null
    try {
        $wi.GetType().InvokeMember('UILevel','SetProperty',$null,$wi,@(2)) | Out-Null
        if ($wi.GetType().InvokeMember('UILevel','GetProperty',$null,$wi,$null) -ne 2) {throw 'Unexpected MSI UI level'}
        $session=$wi.GetType().InvokeMember('OpenPackage','InvokeMethod',$null,$wi,@($msi,1))
        foreach ($key in 'AppSearch','LaunchConditions','CostInitialize','FileCost','CostFinalize') {
            $code=$session.GetType().InvokeMember('DoAction','InvokeMethod',$null,$session,@($key))
            if ($code -ne 1) {throw "MSI $key failed with code $code"}
        }
        $props=@{}
        foreach ($key in 'ProductCode','ALLUSERS','LoomDir','NETRELEASE') {
            $props[$key]=$session.GetType().InvokeMember('Property','GetProperty',$null,$session,@($key))
        }
        if ($props.ProductCode -ne $proof[0] -or $props.ALLUSERS -or $props.LoomDir.TrimEnd('\') -ne $dir -or [int]($props.NETRELEASE.TrimStart('#')) -lt 528040) { throw 'Invalid per-user installation plan' }
        Write-Output 'OK per-user path, .NET Framework detection and launch conditions'
    } finally {
        if ($session) { [void][Runtime.InteropServices.Marshal]::FinalReleaseComObject($session) }
        [void][Runtime.InteropServices.Marshal]::FinalReleaseComObject($wi)
    }
}

Write-Output "MSI test output   $work"
Test-InstallPlan
$extract=Join-Path $work 'extract'
Invoke-TestInstaller '/a' 'extract' "TARGETDIR=""$extract"""
$expanded=@(Get-ChildItem -LiteralPath $extract -Recurse -Filter DiskLoom.exe -File)
if ($expanded.Count -ne 1 -or (Get-FileHash -LiteralPath $expanded[0].FullName).Hash -ne $hash) {throw 'MSI payload mismatch'}
Write-Output 'OK embedded application hash'
if (!$ExerciseInstall) {return}
if ((Test-Path -LiteralPath $dir) -or (Test-Path -LiteralPath $shortcut)) { throw 'Test location already in use' }
Invoke-TestInstaller '/i' 'install'
try {
    if ((Get-FileHash -LiteralPath $target).Hash -ne $hash -or !(Test-Path -LiteralPath $shortcut)) {throw 'Installed file or link missing'}
    $link=(New-Object -ComObject WScript.Shell).CreateShortcut($shortcut)
    if ($link.TargetPath -ne $target) {throw 'Invalid link target'}
    Write-Output 'OK Start menu target'
    $sample=Join-Path $dir ($proof[1]+'.atlas-plan')
    [IO.File]::WriteAllText($sample,'installer sample '+$proof[0])
    Invoke-TestInstaller '/fomus' 'repair'
    if ((Get-FileHash -LiteralPath $target).Hash -ne $hash) {throw 'Repaired file mismatch'}
} finally {
    Invoke-TestInstaller '/x' 'uninstall'
}
if ((Test-Path -LiteralPath $target) -or (Test-Path -LiteralPath $shortcut)) {throw 'Uninstaller left application or shortcut'}
if (!(Test-Path -LiteralPath $sample) -or [IO.File]::ReadAllText($sample) -ne 'installer sample '+$proof[0]) {throw 'Uninstaller removed the external plan'}
if ((Resolve-Path -LiteralPath $dir).Path -ne (Join-Path $env:LOCALAPPDATA ('Programs\'+$proof[1])) -or @(Get-ChildItem -LiteralPath $dir -Force).Count -ne 1) {throw 'Unexpected test content'}
Move-Item -LiteralPath $dir -Destination (Join-Path $work 'preserved-data')
Write-Output 'OK uninstall removes owned files and preserves user-created plans'
