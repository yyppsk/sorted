<#
  Puts the website together in dist\site, ready to open or to host. It is plain files: no scripts, no server code,
  and nothing loaded from other sites. Every link inside it is relative, so it also works from a folder of another site.

    .\site\build.ps1                          the newest release in CHANGELOG.md
    .\site\build.ps1 -Version 0.1.0-beta.4    links to that release
    .\site\build.ps1 -Url https://...         for another address than the usual one

  help.html comes from the guides in docs\wiki. A link in them that leads nowhere stops the build.
#>
param([string]$Version, [string]$Url = 'https://sorted.pranjal.fyi/')
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot
$out = Join-Path $root 'dist\site'
# Not from VERSION: between releases that is the next one, which nobody can download yet
if (-not $Version -and [IO.File]::ReadAllText((Join-Path $root 'CHANGELOG.md')) -match '(?m)^## \[(\d[^\]]*)\] - ') { $Version = $Matches[1] }
if ($Version -notmatch '^\d+\.\d+\.\d+(-beta\.\d+)?$') { throw "'$Version' is not a version Sorted uses" }
if ($Url -notmatch '^https://[^"<>\s]+$') { throw 'The address has to start with https://' }
$repo = 'https://github.com/yyppsk/sorted'
$utf8 = New-Object Text.UTF8Encoding $false
function Read-Text($path) { [IO.File]::ReadAllText($path, $utf8).Replace("`r`n", "`n") }

# ---- The guides, from Markdown. Only what docs\wiki uses: headings, lists, tables, code, bold and links ----

$guides = 'install', 'using', 'troubleshooting'
$ids = @{}      # 'using#update' -> the id it has on the page

function Get-Slug($heading) { ($heading.ToLowerInvariant() -replace '[^a-z0-9 -]', '') -replace ' ', '-' }

function Resolve-Link($to, $guide) {
    if ($to -match '^https://') { return $to }
    if ($to -match '^(?:(\w+)\.md)?(?:#(.+))?$') {
        $page = $guide; if ($Matches[1]) { $page = $Matches[1] }
        if ($guides -contains $page) {
            $id = $ids["$page#$($Matches[2])"]
            if (-not $id) { throw "docs\wiki\$guide.md links to $to, which isn't there" }
            return "#$id"
        }
    }
    # Something else in the repository
    $path = [IO.Path]::GetFullPath((Join-Path "$root\docs\wiki" ($to -replace '#.*')))
    if (-not (Test-Path $path)) { throw "docs\wiki\$guide.md links to $to, which isn't there" }
    $anchor = ''; if ($to -match '#.*') { $anchor = $Matches[0] }
    "$repo/blob/main/" + $path.Substring($root.Length + 1).Replace('\', '/') + $anchor
}

function Convert-Inline($text, $guide) {
    $text = $text.Replace('&', '&amp;').Replace('<', '&lt;').Replace('>', '&gt;').Replace('"', '&quot;')
    # Code first, and out of the way, so that nothing inside it is taken for bold or a link
    $code = New-Object Collections.ArrayList
    $text = [regex]::Replace($text, '`([^`]+)`', { param($m) "$([char]1)$($code.Add($m.Groups[1].Value))$([char]1)" })
    $text = [regex]::Replace($text, '\[([^\]]+)\]\(([^)]+)\)', { param($m) '<a href="' + (Resolve-Link $m.Groups[2].Value $guide) + '">' + $m.Groups[1].Value + '</a>' })
    $text = $text -replace '\*\*(.+?)\*\*', '<b>$1</b>'
    $text = $text.Replace("'", '&rsquo;') -replace '(?<!=)&quot;(.+?)&quot;', '&ldquo;$1&rdquo;'
    [regex]::Replace($text, "$([char]1)(\d+)$([char]1)", { param($m) '<code>' + $code[[int]$m.Groups[1].Value] + '</code>' })
}

function Convert-Guide($guide) {
    $lines = (Read-Text "$root\docs\wiki\$guide.md") -replace '(?s)<picture>.*?</picture>\n', '' -split "`n"
    for ($i = 0; $i -lt $lines.Count; $i++) {
        $line = $lines[$i]
        if (-not $line.Trim()) { continue }
        if ($line -match '^(#+) (.+)$') {
            $level = $Matches[1].Length + 1; $text = $Matches[2]
            $id = $ids["$guide#$(Get-Slug $text)"]; if ($level -eq 2) { $id = $ids["$guide#"] }
            "<h$level id=`"$id`">$(Convert-Inline $text $guide)</h$level>"
        }
        elseif ($line -match '^```') {
            $block = while ($lines[++$i] -notmatch '^```') { $lines[$i].Replace('&', '&amp;').Replace('<', '&lt;') }
            "<pre tabindex=`"0`"><code>$($block -join "`n")</code></pre>"
        }
        elseif ($line -match '^\|') {
            $rows = @(while ($i -lt $lines.Count -and $lines[$i] -match '^\|') { , @($lines[$i++].Trim().Trim('|') -split '\|' | ForEach-Object { Convert-Inline $_.Trim() $guide }) }); $i--
            '<table><thead><tr>' + (-join ($rows[0] | ForEach-Object { "<th>$_</th>" })) + '</tr></thead><tbody>'
            $rows | Select-Object -Skip 2 | ForEach-Object { '<tr>' + (-join ($_ | ForEach-Object { "<td>$_</td>" })) + '</tr>' }
            '</tbody></table>'
        }
        elseif ($line -match '^(- |\d+\. )') {
            $list = 'ol'; if ($line[0] -eq '-') { $list = 'ul' }
            "<$list>"
            while ($i -lt $lines.Count -and $lines[$i] -match '^(?:- |\d+\. )(.+)$') { "<li>$(Convert-Inline $Matches[1] $guide)</li>"; $i++ }
            $i--; "</$list>"
        }
        else { "<p>$(Convert-Inline $line $guide)</p>" }
    }
}

# Two guides may use the same heading, but an id can only be used once
$contents = @()
foreach ($guide in $guides) {
    $headings = [regex]::Matches(((Read-Text "$root\docs\wiki\$guide.md") -replace '(?s)```.*?```', ''), '(?m)^(#+) (.+)$')
    $ids["$guide#"] = $guide
    $contents += "        <a href=`"#$guide`">$($headings[0].Groups[2].Value)</a>", '        <div>'
    foreach ($h in $headings | Select-Object -Skip 1) {
        $slug = Get-Slug $h.Groups[2].Value
        $id = $slug; if ($ids.Values -contains $id) { $id = "$guide-$slug" }
        $ids["$guide#$slug"] = $id
        if ($h.Groups[1].Length -eq 2) { $contents += "          <a href=`"#$id`">$(Convert-Inline $h.Groups[2].Value $guide)</a>" }
    }
    $contents += '        </div>'
}
$body = ($guides | ForEach-Object { Convert-Guide $_ }) -join "`n"

# ---- The pages ----

$logo = ((Read-Text "$root\docs\brand\lettering-on-light.svg") -replace '<title>.*?</title>').Trim()
$logo = $logo.Replace('<svg xmlns="http://www.w3.org/2000/svg" width="560"', '<svg class="logo" role="img" aria-label="Sorted"')
$release = "$repo/releases/download/v$Version/Sorted-$Version"
$pages = @{}
foreach ($page in 'index.html', 'help.html') {
    $html = (Read-Text (Join-Path $PSScriptRoot $page)).Replace('@GUIDE@', $body).Replace('@CONTENTS@', $contents -join "`n").Replace('@LOGO@', $logo)
    $html = $html.Replace('@URL@', $Url.TrimEnd('/') + '/').Replace('@DOWNLOAD@', "$release-setup.exe").Replace('@RELEASE@', $release).Replace('@VERSION@', $Version)
    if ($html -match '@[A-Z]+@') { throw "Nothing fills in $($Matches[0]) in $page" }
    $pages[$page] = $html
}
foreach ($page in $pages.Keys) {
    foreach ($link in [regex]::Matches($pages[$page], 'href="([\w.]+\.html)?#([^"]+)"')) {
        $to = $page; if ($link.Groups[1].Value) { $to = $link.Groups[1].Value }
        if (-not $pages[$to].Contains("id=`"$($link.Groups[2].Value)`"")) { throw "$page links to $($link.Value), which isn't there" }
    }
}

# Empties the folder but keeps it, so this works while a preview of it is open
New-Item -ItemType Directory $out -Force | Out-Null
Get-ChildItem $out -Force | Remove-Item -Recurse -Force
'site.css', 'fonts', 'images' | ForEach-Object { Copy-Item (Join-Path $PSScriptRoot $_) $out -Recurse }
foreach ($page in $pages.Keys) { [IO.File]::WriteAllText((Join-Path $out $page), $pages[$page], $utf8) }
"Built dist\site for Sorted $Version"
