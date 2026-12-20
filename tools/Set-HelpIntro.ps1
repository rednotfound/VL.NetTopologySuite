<#
.SYNOPSIS
    Folds a help patch's notes into its introductions: rewrites the intros, deletes the notes, and
    moves what lies below each intro down by the height that intro gained.

.DESCRIPTION
    The maintainer, 2026-12-14: "尽可能不写注释，help patch写一大段总介绍" and "对所有的patch 都走尽可能少的
    注释的路线，顶多保留osm的 enable边上的那个吧". Placing notes beside nodes cost round after round and
    still came out misaligned; a block of text under the heading cannot be misplaced.

    A text pad is a Pad holding a Comment-stringtype string and no label. A heading (fontsize 20) is
    never touched. -Intros maps text pad Ids to their new text: each gets its height recomputed, and
    every element whose top lies below its old bottom moves down by the difference (cumulatively,
    top to bottom), so the maintainer's relative layout stays. -Keep maps note Ids to keep to their
    new text (the arrow beside an OpenStreetMap Enabled toggle). Every other text pad is a note and
    is deleted. Edits in place; the .vl stays the source of truth. Run Test-VLPatch afterwards.

.NOTES
    Carried from vl-mapsui (tools\Set-HelpIntro.ps1), 2026-12-20; only the help folder differs.

.EXAMPLE
    .\tools\Set-HelpIntro.ps1 -Name 'HowTo Buffer a geometry' -Intros @{ 'Id1' = "Para one.`n`nPara two." } -Keep @{ 'Id2' = '<----  Switch on to fetch tiles' }
#>
param(
    [Parameter(Mandatory)][string]$Name,
    [Parameter(Mandatory)][hashtable]$Intros,
    [hashtable]$Keep = @{},
    # Optional: a new width for every intro, so the text reads as one block (Mapsui's are 600).
    [int]$Width = 0,
    [switch]$WhatIf
)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$path = Join-Path (Split-Path $PSScriptRoot -Parent) "help\VL.NetTopologySuite\$Name.vl"
if (-not (Test-Path $path)) { throw "no such patch: $path" }
$bytes = [IO.File]::ReadAllBytes($path)
if (-not ($bytes[0] -eq 0xEF -and $bytes[1] -eq 0xBB -and $bytes[2] -eq 0xBF)) { throw "no BOM: $path" }
$t = [IO.File]::ReadAllText($path)
if ($Width -gt 0) {
    foreach ($id in $Intros.Keys) {
        $t = [regex]::Replace($t, '(<Pad Id="' + $id + '" Bounds="-?\d+,-?\d+,)\d+', ('${1}' + $Width))
    }
}

function Encode([string]$s) {
    $s = ($s -replace "`r`n", "`n").Trim("`n")
    $s.Replace('&', '&amp;').Replace('<', '&lt;').Replace('>', '&gt;').Replace('"', '&quot;').Replace("`n", '&#xD;&#xA;')
}

$rx = [regex]'(?s)[ \t]*<Pad Id="(?<id>\w+)" Bounds="(?<x>-?\d+),(?<y>-?\d+),(?<w>\d+),(?<h>\d+)"[^>]*\sValue="(?<v>[^"]*)">(?<body>(?:(?!</Pad>).)*?<p:stringtype[^>]*>Comment</p:stringtype>(?:(?!</Pad>).)*?)</Pad>\r?\n'
$pads = @($rx.Matches($t))
$byId = @{}; foreach ($p in $pads) { $byId[$p.Groups['id'].Value] = $p }
foreach ($k in @($Intros.Keys) + @($Keep.Keys)) { if (-not $byId.ContainsKey($k)) { throw "$Name : $k is not a text pad here" } }
$isHeading = { param($p) $p.Groups['body'].Value -match '<p:fontsize[^>]*>20</p:fontsize>' }

# The new heights, and the shifts they cause.
$shifts = @()
foreach ($id in $Intros.Keys) {
    $p = $byId[$id]
    $w = [int]$p.Groups['w'].Value
    $perLine = [Math]::Floor($w / 6.3)
    $lines = 0
    foreach ($para in ($Intros[$id] -replace "`r`n", "`n") -split "`n") { $lines += [Math]::Max(1, [Math]::Ceiling($para.Length / $perLine)) }
    $newH = 18 * $lines + 10
    $top = [int]$p.Groups['y'].Value; $oldH = [int]$p.Groups['h'].Value
    # Everything that starts below the intro's top moves, not only what starts below its old bottom:
    # in HowTo Test how geometries relate the A box began 7 px above the intro's bottom, stayed put
    # and ended up under the B box (2026-12-20).
    $shifts += [pscustomobject]@{ Id = $id; Bottom = $top + 10; Delta = $newH - $oldH; NewH = $newH; Lines = $lines }
}

# 1. Notes: delete, or keep with new text. Back to front so indices stay valid.
$deleted = 0
foreach ($p in ($pads | Sort-Object Index -Descending)) {
    $id = $p.Groups['id'].Value
    if ($Intros.ContainsKey($id) -or (& $isHeading $p)) { continue }
    if ($Keep.ContainsKey($id)) {
        $new = [regex]::Replace($p.Value, '\sValue="[^"]*"', ' Value="' + (Encode $Keep[$id]) + '"', 1)
        $t = $t.Remove($p.Index, $p.Length).Insert($p.Index, $new)
    } else { $t = $t.Remove($p.Index, $p.Length); $deleted++ }
}

# 2. Every element below an intro's old bottom moves by that intro's delta (summed over intros above it).
$protected = @($Intros.Keys) + @($pads | Where-Object { & $isHeading $_ } | ForEach-Object { $_.Groups['id'].Value })
$moved = 0
$t = [regex]::Replace($t, '(<(?:Node|Pad|ControlPoint)\b[^>]*?\sBounds=")(-?\d+),(-?\d+)', {
    param($m)
    $y = [int]$m.Groups[3].Value
    $own = [regex]::Match($m.Value, '\sId="(\w+)"').Groups[1].Value
    $d = 0
    foreach ($s in $shifts) { if ($y -ge $s.Bottom -and $own -ne $s.Id) { $d += $s.Delta } }
    # A heading or intro moves with the intros above it, never with its own.
    if ($d -eq 0) { return $m.Value }
    $script:moved++
    $m.Groups[1].Value + $m.Groups[2].Value + ',' + ($y + $d)
})

# 3. The intros' text and height (after the move, so their own y is already right).
foreach ($s in $shifts) {
    $im = [regex]::Match($t, '<Pad Id="' + $s.Id + '" Bounds="(-?\d+),(-?\d+),(\d+),(\d+)"([^>]*?)\sValue="[^"]*"')
    $new = '<Pad Id="' + $s.Id + '" Bounds="' + $im.Groups[1].Value + ',' + $im.Groups[2].Value + ',' + $im.Groups[3].Value + ',' + $s.NewH + '"' + $im.Groups[5].Value + ' Value="' + (Encode $Intros[$s.Id]) + '"'
    $t = $t.Remove($im.Index, $im.Length).Insert($im.Index, $new)
}

"$Name : $($Intros.Count) intro(s) ($(($shifts | ForEach-Object { "$($_.Lines) lines, +$($_.Delta) px" }) -join '; ')), $deleted notes deleted, $($Keep.Count) kept, $moved elements moved"
if (-not $WhatIf) { [IO.File]::WriteAllText($path, $t, [Text.UTF8Encoding]::new($true)) }
