<#
  Puts the website together in dist\site, ready to open or to host. It has no scripts and loads nothing from other sites.

    .\site\build.ps1                          the version in VERSION
    .\site\build.ps1 -Version 0.1.0-beta.4    links to that release
    .\site\build.ps1 -Url https://...         also fills in what link previews need: the address it will have
#>
param([string]$Version, [string]$Url)
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot
$out = Join-Path $root 'dist\site'
if (-not $Version) { $Version = (Get-Content (Join-Path $root 'VERSION') -Raw).Trim() }
if ($Version -notmatch '^\d+\.\d+\.\d+(-beta\.\d+)?$') { throw "'$Version' is not a version Sorted uses" }
if ($Url -and $Url -notmatch '^https://[^"<>\s]+$') { throw 'The address has to start with https://' }

# Empties the folder but keeps it, so this works while a preview of it is open
New-Item -ItemType Directory $out -Force | Out-Null
Get-ChildItem $out -Force | Remove-Item -Recurse -Force
'site.css', 'fonts', 'images' | ForEach-Object { Copy-Item (Join-Path $PSScriptRoot $_) $out -Recurse }

$utf8 = New-Object Text.UTF8Encoding $false
$html = [IO.File]::ReadAllText((Join-Path $PSScriptRoot 'index.html'), $utf8)
if ($Url) { $html = $html.Replace('@URL@', $Url.TrimEnd('/') + '/') } else { $html = $html -replace '(?m)^.*@URL@.*\r?\n', '' }
$html = $html.Replace('@DOWNLOAD@', "https://github.com/yyppsk/sorted/releases/download/v$Version/Sorted-$Version-setup.exe").Replace('@VERSION@', $Version)
if ($html -match '@[A-Z]+@') { throw "Nothing fills in $($Matches[0])" }
[IO.File]::WriteAllText((Join-Path $out 'index.html'), $html, $utf8)
"Built dist\site for Sorted $Version"
