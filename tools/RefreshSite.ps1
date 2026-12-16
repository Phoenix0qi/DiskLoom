[CmdletBinding()]
param([switch] $Screenshots)
# All screenshots come from a scripted off-screen demo. No desktop pixels are captured.
$ErrorActionPreference='Stop'
$root=Split-Path -Parent $PSScriptRoot
$site=Join-Path $root 'docs'
Copy-Item -LiteralPath (Join-Path $root Guide.html) -Destination (Join-Path $site guide.html)
if ($Screenshots) {
    $target=Join-Path ([IO.Path]::GetTempPath()) ('DiskLoom-gallery-'+[guid]::NewGuid().ToString('N'))
    [void][IO.Directory]::CreateDirectory($target)
    $tool=Join-Path $target 'render.exe'
    & (Join-Path $root 'build.ps1') -Destination $tool -TestSource (Join-Path $PSScriptRoot RenderProduct.cs) | Out-Null
    & $tool $target
    if ($LASTEXITCODE) {throw 'Rendering failed.'}
    $images=@('map-0','map-1','map-2','map-3','map-4','map-5','rings','detail','home','preview','preview-rings','advice','insight','types','queue','changes')
    foreach ($image in $images) {
        Copy-Item -LiteralPath (Join-Path $target "$image.png") -Destination (Join-Path $site media)
    }
}
Write-Output "Site directory   $site"
