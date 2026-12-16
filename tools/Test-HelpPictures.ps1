<#
.SYNOPSIS
    Every help patch opened in vvvv, its windows photographed and compared with the pictures kept in
    test\VL.NetTopologySuite.PatchTests\Pictures. PASS or FAIL; a FAIL writes a difference picture to look at.

.DESCRIPTION
    The third check, after the xunit suite (what a node computes) and Test-Patches.ps1 (a patch
    starts in vvvv's runtime): what a patch DRAWS, and what its editor shows - the drawn Geometry
    IOBoxes (the HDE viewers), readouts, a red node. Written 2026-12-09 in VL.Mapsui, carried here 2026-12-12.

    Each patch goes through vvvv-dev\tools\Shoot-Patch.ps1, which keeps the family's rules: it
    refuses while any vvvv runs, checks the pid it started, closes only that one with WM_CLOSE and
    answers No to a save dialog, and leaves the window open when the log shows mouse input. Nothing here fetches, so the pictures do not depend on the network.

    A pixel differs when its R+G+B differs by more than -Threshold; a picture fails when more than
    -Tolerance percent of its pixels differ, or its size changed. A picture that moves on its own
    (an animation) needs a line in $tolerances below, with the reason - measured by running twice.

    About 60 s a patch. Run .\build.ps1 first: vvvv loads VL.NetTopologySuite from dist\.

.PARAMETER Update
    Write the pictures taken as the new reference instead of comparing. Look at them before committing.

.EXAMPLE
    .\tools\Test-HelpPictures.ps1
    .\tools\Test-HelpPictures.ps1 -Name 'Draw a geometry' -Update
#>
param(
    [string]$Name = '',
    [switch]$Update,
    [int]$Wait = 45,
    [int]$Threshold = 30,
    # 0.002 % is about 20 pixels of an editor picture. Not VL.Mapsui's 0.2 %: here the picture is the
    # editor, and a wrong number in a readout moved 0.01 % (Buffer's Distance 0.25 -> 0.4, 2026-12-12)
    # - that limit passed it. Every patch measured 0.00 % between two runs, but the one with an LFO.
    [double]$Tolerance = 0.002,
    [string]$Shooter = (Join-Path (Split-Path (Split-Path $PSScriptRoot -Parent) -Parent) 'vvvv-dev\tools\Shoot-Patch.ps1')
)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$RepoRoot = Split-Path $PSScriptRoot -Parent
$pictures = Join-Path $RepoRoot 'test\VL.NetTopologySuite.PatchTests\Pictures'
$help = Join-Path $RepoRoot 'help\VL.NetTopologySuite'

# Patches not photographed, and why. Printed on every run, so none is forgotten.
$skip = @{
}

# Pictures that change on their own between runs, with the percentage allowed and why.
$tolerances = @{
    # An LFO drives the position: 0.08 % and 0.17 % in two runs, 2026-12-12.
    'HowTo Walk along a line - editor' = @(0.5, 'an LFO moves the point and the piece')
}

if (-not (Test-Path $Shooter)) { Write-Host "no Shoot-Patch.ps1 at $Shooter" -ForegroundColor Red; exit 1 }
if (Get-Process vvvv -ErrorAction SilentlyContinue) { Write-Host 'a vvvv is running - close it first (this script never closes one it did not start)' -ForegroundColor Red; exit 1 }

Add-Type -AssemblyName System.Drawing
if (-not ('HelpPictureDiff' -as [type])) {
    # Every loaded System.Drawing and GDI+ assembly: Bitmap lives in one, its interfaces in others.
    $refs = [AppDomain]::CurrentDomain.GetAssemblies() | Where-Object { $_.Location -and $_.GetName().Name -match '^(System\.Drawing|System\.Private\.Windows|System\.Runtime|System\.Runtime\.InteropServices|System\.Private\.CoreLib|netstandard)' } | ForEach-Object Location
    Add-Type -ReferencedAssemblies $refs @"
using System; using System.Drawing; using System.Drawing.Imaging; using System.Runtime.InteropServices;
public static class HelpPictureDiff {
    static int[] Crop(int[] p, int width, int w, int h) {
        if (width == w && p.Length == w * h) return p;
        var c = new int[w * h];
        for (int y = 0; y < h; y++) Array.Copy(p, y * width, c, y * w, w);
        return c;
    }
    static int[] Read(Bitmap b) {
        var d = b.LockBits(new Rectangle(0, 0, b.Width, b.Height), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        var p = new int[b.Width * b.Height]; Marshal.Copy(d.Scan0, p, 0, p.Length); b.UnlockBits(d); return p;
    }
    // The share of pixels that differ, in percent; writes a picture with them in red over a faded A.
    // When the window changed size (the maintainer's choice, 2026-12-16, after vvvv's editor went
    // from 1075 to 1303 px wide and turned 27 unchanged pictures red), the part both pictures share
    // is compared, less the strip where the window's right and bottom edges moved: the frame and
    // the title bar's buttons (they start 131 px from the right edge) sit at a different place.
    public static double Compare(string a, string b, int threshold, string diffOut, out bool resized) {
        using var A = new Bitmap(a); using var B = new Bitmap(b);
        resized = A.Width != B.Width || A.Height != B.Height;
        int w = Math.Min(A.Width, B.Width) - (A.Width != B.Width ? 140 : 0);
        int h = Math.Min(A.Height, B.Height) - (A.Height != B.Height ? 20 : 0);
        if (w <= 0 || h <= 0) return 100;
        int[] pa = Crop(Read(A), A.Width, w, h), pb = Crop(Read(B), B.Width, w, h);
        var outp = new int[pa.Length]; int n = 0;
        for (int i = 0; i < pa.Length; i++) {
            int x = pa[i], y = pb[i];
            int d = Math.Abs(((x >> 16) & 255) - ((y >> 16) & 255)) + Math.Abs(((x >> 8) & 255) - ((y >> 8) & 255)) + Math.Abs((x & 255) - (y & 255));
            if (d > threshold) { n++; outp[i] = unchecked((int)0xFFFF0000); }
            else { int g = (((x >> 16) & 255) + ((x >> 8) & 255) + (x & 255)) / 6 + 128; outp[i] = unchecked((int)0xFF000000) | (g << 16) | (g << 8) | g; }
        }
        if (n > 0 && diffOut != null) {
            using var D = new Bitmap(w, h, PixelFormat.Format32bppArgb);
            var dd = D.LockBits(new Rectangle(0, 0, D.Width, D.Height), ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
            Marshal.Copy(outp, 0, dd.Scan0, outp.Length); D.UnlockBits(dd); D.Save(diffOut, ImageFormat.Png);
        }
        return 100.0 * n / pa.Length;
    }
}
"@
}

$runDir = Join-Path ([IO.Path]::GetTempPath()) "vl-nettopologysuite-pictures-$PID"
$failDir = Join-Path $RepoRoot 'test\VL.NetTopologySuite.PatchTests\Pictures-failed'
New-Item -ItemType Directory -Force $runDir, $pictures | Out-Null
if (-not $Update -and (Test-Path $failDir)) { Remove-Item $failDir -Recurse -Force }

$patches = @(Get-ChildItem $help -Filter *.vl | Where-Object { $_.BaseName -like "*$Name*" } | Sort-Object Name)
$failures = 0; $taken = 0
try {
    foreach ($patch in $patches) {
        if ($skip.ContainsKey($patch.BaseName)) { Write-Host ("  skip  {0}: {1}" -f $patch.BaseName, $skip[$patch.BaseName]) -ForegroundColor Yellow; continue }
        $shotDir = Join-Path $runDir ($patch.BaseName -replace '[^\w]+', '_')
        $lines = & $Shooter -Repo $RepoRoot -Path $patch.FullName -Out $shotDir -Wait $Wait -LogPattern '^$' -PidFile (Join-Path ([IO.Path]::GetTempPath()) 'vl-nettopologysuite-vvvv.pid') 2>&1 | ForEach-Object { "$_" }
        $code = $LASTEXITCODE
        $errors = @($lines | Where-Object { $_ -match '^\s+! ' })
        if ($code -ne 0 -or $errors) {
            $failures++
            Write-Host ("  FAIL  {0}: Shoot-Patch exit {1}" -f $patch.BaseName, $code) -ForegroundColor Red
            $lines | Where-Object { $_ -match '!|STILL|MOUSE|error' } | ForEach-Object { Write-Host "          $_" -ForegroundColor Red }
            if ($code -ge 2) { Write-Host 'stopping: a vvvv was left running' -ForegroundColor Red; break }
            continue
        }
        $titles = @{}; $seen = @()
        foreach ($l in $lines) {
            if ($l -notmatch "^window '(.*)' \d+x\d+ -> (.+)$") { continue }
            $raw = $Matches[1]; $shot = $Matches[2]
            $title = if ($raw) { $raw -replace '[^\w ]+', '' } else { 'editor' }
            # Two renderers both titled Skia: numbered in the order Shoot-Patch lists them.
            $same = @($lines | Where-Object { $_ -match "^window '$([regex]::Escape($raw))' " }).Count
            $titles[$title] = 1 + $(if ($titles.ContainsKey($title)) { $titles[$title] } else { 0 })
            if ($same -gt 1) { $title = "$title $($titles[$title])" }
            $label = "{0} - {1}" -f $patch.BaseName, $title
            $reference = Join-Path $pictures "$label.png"; $seen += "$label.png"
            $taken++
            if ($Update) {
                Copy-Item $shot $reference -Force
                Write-Host ("  saved {0}" -f $label) -ForegroundColor DarkGray
                continue
            }
            if (-not (Test-Path $reference)) { $failures++; Write-Host ("  FAIL  {0}: no reference picture (run with -Update, then look at it)" -f $label) -ForegroundColor Red; continue }
            New-Item -ItemType Directory -Force $failDir | Out-Null
            $diff = Join-Path $failDir "$label - difference.png"
            $resized = $false
            $share = [HelpPictureDiff]::Compare($reference, $shot, $Threshold, $diff, [ref]$resized)
            $sizeNote = if ($resized) { ', window resized: the shared part compared' } else { '' }
            $allowed = if ($tolerances.ContainsKey($label)) { $tolerances[$label][0] } else { $Tolerance }
            if ($share -gt $allowed) {
                $failures++
                Copy-Item $shot (Join-Path $failDir "$label - now.png") -Force
                $why = '{0:N4}% of the pixels differ (allowed {1}%){2}' -f $share, $allowed, $sizeNote
                Write-Host ("  FAIL  {0}: {1}" -f $label, $why) -ForegroundColor Red
            } else {
                if (Test-Path $diff) { Remove-Item $diff }
                Write-Host ("  ok    {0} ({1:N2}%{2})" -f $label, $share, $sizeNote) -ForegroundColor DarkGray
            }
        }
        # A window in the reference that did not open this time (a slow start, or a renderer gone).
        if (-not $Update) {
            foreach ($r in Get-ChildItem $pictures -Filter "$($patch.BaseName) - *.png" | Where-Object { $seen -notcontains $_.Name }) {
                $failures++; Write-Host ("  FAIL  {0}: this window did not open" -f $r.BaseName) -ForegroundColor Red
            }
        }
    }
} finally {
    Remove-Item $runDir -Recurse -Force -ErrorAction SilentlyContinue
    if ((Test-Path $failDir) -and -not (Get-ChildItem $failDir)) { Remove-Item $failDir }
}

Write-Host ''
if ($Update) { Write-Host "UPDATED - $taken picture(s) from $($patches.Count) patch(es) in $pictures. Look at them before committing."; exit 0 }
if ($failures) { Write-Host "FAIL - $failures problem(s); pictures in $failDir" -ForegroundColor Red; exit 1 }
Write-Host "PASS - $taken picture(s) from $($patches.Count) patch(es) match their reference." -ForegroundColor Green
exit 0
