[CmdletBinding()]
param(
    [string[]] $Suite,
    [string] $OutputDirectory = (Join-Path ([IO.Path]::GetTempPath()) ('DiskLoom-check-' + [Guid]::NewGuid().ToString('N')))
)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
[void][IO.Directory]::CreateDirectory($OutputDirectory)
$OutputDirectory = (Resolve-Path -LiteralPath $OutputDirectory).Path
$tests = @(Get-ChildItem -LiteralPath (Join-Path $root 'tests') -Filter '*Tests.cs' | Where-Object {
    !$Suite -or $_.BaseName -in $Suite -or ($_.BaseName -replace 'Tests$', '') -in $Suite
} | Sort-Object Name)
if (!$tests.Count) { throw 'No matching tests.' }
Write-Output "Test artifacts   $OutputDirectory"
$failures = @()
$total = 0
$timer = [Diagnostics.Stopwatch]::StartNew()
foreach ($test in $tests) {
    $name = $test.BaseName
    $program = Join-Path $OutputDirectory "$name.exe"
    try {
        & (Join-Path $root 'build.ps1') -TestSource $test.FullName -Destination $program | Out-Null
        $out = Join-Path $OutputDirectory "$name.log"
        $err = Join-Path $OutputDirectory "$name.err"
        $process = Start-Process -WindowStyle Hidden -FilePath $program -WorkingDirectory $root -RedirectStandardOutput $out -RedirectStandardError $err -PassThru
        if (!$process.WaitForExit(180000)) {
            $process.Kill()
            throw "Timeout in $name"
        }
        $process.WaitForExit()
        $count = @(Select-String -LiteralPath $out -Pattern '^OK\b').Count
        if ($process.ExitCode -ne 0) {
            Get-Content -LiteralPath $err -Tail 15
            Get-Content -LiteralPath $out -Tail 10
            throw "$name exit code $($process.ExitCode)"
        }
        $total += $count
        if ($count) {Write-Output ("PASS  {0,-23}  {1,3} checks" -f $name,$count)} else {Write-Output "PASS  $name"}
    }
    catch {
        $failures += $name
        Write-Warning $_.Exception.Message
    }
}
Write-Output ("{0}/{1} suites passed, {2} OK lines in {3:N1} s" -f ($tests.Count-$failures.Count),$tests.Count,$total,$timer.Elapsed.TotalSeconds)
if ($failures.Count) { throw ('Failed suites   ' + ($failures -join ', ')) }
