param(
    [string]$Destination,
    [string]$TestSource
)
$ErrorActionPreference = 'Stop'
$srcDir = $PSScriptRoot
if (!$Destination) { $Destination = Join-Path $srcDir 'DiskLoom.exe' }
$frameworkDir = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
if (!(Test-Path (Join-Path $frameworkDir 'csc.exe'))) { $frameworkDir = Join-Path $env:WINDIR 'Microsoft.NET\Framework\v4.0.30319' }
$compiler = Join-Path $frameworkDir 'csc.exe'
$opts = @('/nologo','/warn:4','/warnaserror+','/unsafe+','/optimize+','/platform:anycpu','/codepage:65001','/utf8output','/langversion:5')
$opts += @("/out:$Destination","/win32icon:$(Join-Path $srcDir 'DirectoryAtlas.ico')","/win32manifest:$(Join-Path $srcDir 'app.manifest')")
$opts += @("/resource:$(Join-Path $srcDir 'Theme.xaml'),theme.xaml","/resource:$(Join-Path $srcDir 'DirectoryAtlas.ico'),app.ico","/resource:$(Join-Path $srcDir 'Example.json'),example.json","/resource:$(Join-Path $srcDir 'Guide.html'),guide.html")
foreach ($assembly in @('System.dll','System.Core.dll','System.Xaml.dll','System.Web.Extensions.dll','System.Xml.dll','System.Drawing.dll','System.Windows.Forms.dll')) {
    $opts += "/reference:$(Join-Path $frameworkDir $assembly)"
}
foreach ($assembly in @('WindowsBase.dll','PresentationFramework.dll','PresentationCore.dll')) {
    $opts += "/reference:$(Join-Path $frameworkDir "WPF\$assembly")"
}
if ($TestSource) { $opts += @('/target:exe','/main:DirectoryAtlas.Verification','/define:ATLAS_TEST') }
else { $opts += '/target:winexe' }
$opts += (Get-ChildItem -LiteralPath $srcDir -Filter '*.cs').FullName
if ($TestSource) { $opts += $TestSource }
& $compiler @opts
if ($LASTEXITCODE -ne 0) { throw "C# compiler exit code $LASTEXITCODE" }
Write-Output $Destination
