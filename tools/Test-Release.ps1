[CmdletBinding()]
param([Parameter(Mandatory)] [string] $Directory)
# Check your own freshly built distribution. This runs Windows Installer's administrative
# extraction on the supplied MSI. Do not use on untrusted packages.
$ErrorActionPreference='Stop'
$directory=(Resolve-Path -LiteralPath $Directory).ProviderPath
$stage=Join-Path ([IO.Path]::GetTempPath()) ('DiskLoom-DistributionCheck-'+[guid]::NewGuid().ToString('N'))
[void][IO.Directory]::CreateDirectory($stage)
$files=@('DiskLoom-Setup.msi','DiskLoom-Portable.zip','DiskLoom-Source.zip')
$lines=@(Get-Content -LiteralPath (Join-Path $directory 'SHA256SUMS.txt'))
if ($lines.Count -ne $files.Count) {throw 'Incomplete manifest'}
foreach ($name in $files) {
    $file=Join-Path $directory $name
    $hash=(Get-FileHash -LiteralPath $file -Algorithm SHA256).Hash.ToLowerInvariant()
    if ($lines -cnotcontains "$hash  $name") {throw "Checksum failed for $name"}
}
Write-Output 'OK hashes of all three distribution files'
Add-Type -AssemblyName System.IO.Compression.FileSystem
function Test-Archive([string] $Name,[string] $Folder) {
    $zip=[IO.Compression.ZipFile]::OpenRead((Join-Path $directory $Name))
    try {
        foreach ($item in $zip.Entries) {
            $absolute=[IO.Path]::GetFullPath((Join-Path $Folder $item.FullName))
            if ([IO.Path]::IsPathRooted($item.FullName) -or $item.FullName.Contains(':') -or
                    !$absolute.StartsWith($Folder+'\',[StringComparison]::OrdinalIgnoreCase)) {throw 'Unexpected archive path'}
            if ($Name -eq 'DiskLoom-Source.zip' -and $item.FullName -match '(?i)\.(exe|dll|msi|zip|atlas-plan|jsonl|gz|log|tmp|csv)$|/\.git/|界面对照|版本备份') {
                throw 'Non-source file in the public archive'
            }
        }
    } finally {$zip.Dispose()}
    [IO.Compression.ZipFile]::ExtractToDirectory((Join-Path $directory $Name),$Folder)
}
$portable=Join-Path $stage 'portable'
Test-Archive 'DiskLoom-Portable.zip' $portable
$exe=Join-Path $portable 'DiskLoom.exe'
$hash=(Get-FileHash -LiteralPath $exe).Hash
$version=[Reflection.AssemblyName]::GetAssemblyName($exe).Version.ToString(3)
$expected=@('DiskLoom.exe','License.txt','使用说明.txt',"盘序 DiskLoom $version 交互手册.html")
if (Compare-Object $expected @((Get-ChildItem -LiteralPath $portable -Force).Name)) {throw 'Portable file list mismatch'}
$src=Join-Path $stage 'source'
Test-Archive 'DiskLoom-Source.zip' $src
$root=Join-Path $src "DiskLoom-$version"
foreach ($file in 'build.ps1','Guide.html','LICENSE','docs\index.html','docs\guide.html','docs\media\tour.mp4','tools\WindowsInstaller.cs','tests\ArchiveTests.cs') {
    if (!(Test-Path -LiteralPath (Join-Path $root $file))) {throw "Missing release file $file"}
}
$manual=(Get-FileHash -LiteralPath (Join-Path $portable $expected[3])).Hash
if ((Get-FileHash -LiteralPath (Join-Path $root 'Guide.html')).Hash -ne $manual -or
    (Get-FileHash -LiteralPath (Join-Path $root 'docs\guide.html')).Hash -ne $manual) {throw 'Manual mismatch'}
Write-Output "OK $version portable file list, source tree and guide"
$msi=Join-Path $directory 'DiskLoom-Setup.msi'
$wi=New-Object -ComObject WindowsInstaller.Installer
$session=$null
try {
    $wi.GetType().InvokeMember('UILevel','SetProperty',$null,$wi,@(2)) | Out-Null
    if ($wi.GetType().InvokeMember('UILevel','GetProperty',$null,$wi,$null) -ne 2) {throw 'Unexpected MSI UI level'}
    $session=$wi.GetType().InvokeMember('OpenPackage','InvokeMethod',$null,$wi,@($msi.ToString(),1))
    foreach ($key in 'AppSearch','LaunchConditions','CostInitialize','FileCost','CostFinalize') {
        if ($session.GetType().InvokeMember('DoAction','InvokeMethod',$null,$session,@($key)) -ne 1) {throw "MSI action $key failed"}
    }
    $props=@{}
    foreach ($key in 'ProductName','ProductVersion','ProductCode','ALLUSERS','LoomDir','NETRELEASE') {
        $props[$key]=$session.GetType().InvokeMember('Property','GetProperty',$null,$session,@($key))
    }
    if ($props.ProductName -cne '盘序 DiskLoom' -or $props.ProductVersion -ne $version -or
        $props.ProductCode -ne '{8D7DEA94-DD53-424C-8EC1-FFDF67BC2570}' -or $props.ALLUSERS -or
        $props.LoomDir.TrimEnd('\') -ne (Join-Path $env:LOCALAPPDATA 'Programs\DiskLoom') -or
        [int]($props.NETRELEASE.TrimStart('#')) -lt 528040) {throw 'Invalid production installer metadata'}
} finally {
    if ($session) {[void][Runtime.InteropServices.Marshal]::FinalReleaseComObject($session)}
    [void][Runtime.InteropServices.Marshal]::FinalReleaseComObject($wi)
}
Write-Output 'OK production product, version, target path, AppSearch and launch requirements'
$image=Join-Path $stage 'msi-image'
$log=Join-Path $stage 'extract.log'
$arguments="/a ""$msi"" /qn /norestart /L*v ""$log"" TARGETDIR=""$image"""
$p=Start-Process -FilePath (Join-Path $env:WINDIR 'System32\msiexec.exe') -ArgumentList $arguments -Wait -PassThru -WindowStyle Hidden
if ($p.ExitCode -ne 0) {throw "MSI extract failed. See $log"}
$expanded=@(Get-ChildItem -LiteralPath $image -Recurse -Filter DiskLoom.exe -File)
if ($expanded.Count -ne 1 -or (Get-FileHash -LiteralPath $expanded[0].FullName).Hash -ne $hash) {throw 'MSI payload mismatch'}
Write-Output 'OK portable and embedded executable SHA-256 match'
$built=Join-Path $stage 'source-build.exe'
& (Join-Path $root 'build.ps1') -Destination $built | Out-Null
if ([Reflection.AssemblyName]::GetAssemblyName($built).Version.ToString(3) -ne $version) { throw 'Source archive did not build the same version' }
Write-Output "OK source archive builds in a separate directory   $stage"
