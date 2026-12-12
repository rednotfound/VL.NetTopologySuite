<#
.SYNOPSIS
    Builds VL.NetTopologySuite and stages it under dist\.

.DESCRIPTION
    A package is a .vl at the repo root with a .nuspec of the same name beside it. They are
    discovered rather than listed, so adding a second one needs no edit here. Ported from
    vvvv-gis, which is built the same way.

        dist\VL.NetTopologySuite\
          VL.NetTopologySuite.vl           <- entry point (nodes appear in the NodeBrowser)
          VL.NetTopologySuite.nuspec       <- required for vvvv to recognise a source package
          lib\net10.0\*.dll|.xml
          help\**

    That is the same shape a published package has once installed under
    %LOCALAPPDATA%\vvvv\gamma\nugets\<id>.<version>\, so "works locally but not once
    published" cannot happen.

    dist\ is the package *repository*; each folder inside it is a package. Point vvvv at the
    repository, not at a package:

        vvvv.exe --package-repositories D:\2026_Projects\vl-nettopologysuite\dist

    Which DLLs get staged is driven by the .vl's <PlatformDependency> entries, so dist\ always
    contains exactly what the document declares.

    The entry point being a real package rather than a ProjectDependency is also what lets VL
    build nodes whose signatures mention NetTopologySuite types: VL learns a foreign library's
    types from the <NugetDependency> lines in the .vl, and without them such a node is silently
    never created. That is why this script exists before the interesting nodes do.

    That failure is total for this package rather than partial. Every node here takes or returns
    an NTS type, so an unresolvable NetTopologySuite means the package contributes nothing at all
    - and vvvvc still exits 0 with nothing red anywhere.
#>
param(
    [string]$Configuration = 'Release'
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$RepoRoot = $PSScriptRoot
$Dist     = Join-Path $RepoRoot 'dist'
$Deps     = Join-Path $RepoRoot 'deps'   # upstream packages, kept apart from ours - see step 3

$Packages = @(
    Get-ChildItem $RepoRoot -Filter '*.vl' -File |
        Where-Object { Test-Path (Join-Path $RepoRoot "$($_.BaseName).nuspec") } |
        Sort-Object BaseName |
        ForEach-Object {
            [pscustomobject]@{
                Name   = $_.BaseName
                VlFile = $_.FullName
                Nuspec = Join-Path $RepoRoot "$($_.BaseName).nuspec"
                PkgDir = Join-Path $Dist $_.BaseName
            }
        }
)
if ($Packages.Count -eq 0) { throw "No package found: expected a .vl with a matching .nuspec at $RepoRoot" }

# A running vvvv holds the staged assemblies open, so restaging fails with a confusing "used by
# another process". Say so plainly. It also would not pick up the change: vvvv keeps whatever it
# loaded at startup.
$running = @(Get-Process 'vvvv' -ErrorAction SilentlyContinue)
if ($running) {
    throw @"
vvvv is running (PID $($running.Id -join ', ')) and is holding the staged assemblies open.

Close vvvv, then run .\build.ps1 again. Remember that in vvvv, having it open means having
the patch running - there is no idle state.
"@
}

Write-Host "== 1/5 build ==" -ForegroundColor Cyan
foreach ($proj in Get-ChildItem (Join-Path $RepoRoot 'src') -Filter '*.csproj' -Recurse) {
    dotnet build $proj.FullName -c $Configuration -v minimal
    if ($LASTEXITCODE -ne 0) { throw "dotnet build failed for $($proj.Name) ($LASTEXITCODE)" }
}
if ($LASTEXITCODE -ne 0) { throw "dotnet build failed ($LASTEXITCODE)" }

# EDITS MADE IN dist\ ARE NOT LOST SILENTLY. Until 2026-09-25 dist\<Package>\help was a COPY of
# help\<Package>, and vvvv - launched with --package-repositories dist - opens that copy whenever a
# help patch is reached from inside it: F1 on a node, the Help Browser. A layout arranged by hand
# after pressing F1 was therefore saved into dist\ and wiped by the next build (it happened to
# vl-mapsui's HowTo Show a map that morning; vvvv's RecentDocuments.txt showed the dist path). help
# is a junction now (see below), which makes the two one file. This check covers a dist\ staged by
# the old copying build: refuse, and name the files, if any staged help file is newer than its repo
# counterpart and differs.
foreach ($pkg in $Packages) {
    $stagedHelp = Join-Path $pkg.PkgDir 'help'
    $repoHelp   = Join-Path $RepoRoot "help\$($pkg.Name)"
    if (-not (Test-Path $stagedHelp)) { continue }
    if ((Get-Item $stagedHelp -Force).Attributes -band [IO.FileAttributes]::ReparsePoint) { continue }
    $unsaved = @(Get-ChildItem $stagedHelp -File -Recurse | Where-Object {
        $src = Join-Path $repoHelp $_.FullName.Substring($stagedHelp.Length).TrimStart('\')
        if (-not (Test-Path $src)) { return $true }
        ($_.LastWriteTime -gt (Get-Item $src).LastWriteTime) -and
            ((Get-FileHash $_.FullName).Hash -ne (Get-FileHash $src).Hash)
    })
    if ($unsaved.Count -gt 0) {
        throw @"
These help files were edited in dist\ (opened through F1 or the Help Browser) and are newer than
the repository's copy. Building would delete them:

$(($unsaved | ForEach-Object { '  ' + $_.FullName }) -join "`n")

Copy the ones you want to keep into help\$($pkg.Name)\, then run .\build.ps1 again.
"@
    }
}

Write-Host "`n== 2/5 stage dist\ ==" -ForegroundColor Cyan
# dist\<Package>\help is a junction INTO the repository. Remove every junction first, on its own
# and non-recursively, so the recursive delete below can never reach through one into help\ -
# measured safe without this in PowerShell 7.6 and 5.1 by vl-mapsui (2026-09-25), kept anyway: the
# cost is two lines and the failure would be the repository's help patches.
if (Test-Path $Dist) {
    Get-ChildItem $Dist -Recurse -Force -Attributes ReparsePoint -ErrorAction SilentlyContinue |
        ForEach-Object { [IO.Directory]::Delete($_.FullName, $false) }
    Remove-Item $Dist -Recurse -Force
}

# A version number is immutable as far as every cache is concerned, and this repository rebuilds
# 0.0.1-alpha over and over. Two caches then keep serving yesterday's assembly while dist\ holds
# today's, and nothing says so: on 2026-08-14 a vvvvc compile failed with "type TileCacheNode does
# not exist" against a dll that plainly contained it. pack.ps1 evicts the NuGet one; nobody evicted
# vvvv's, and vvvv's is the one that matters for opening a patch straight after a build.
foreach ($pkg in $Packages) {
    $meta = ([xml](Get-Content $pkg.Nuspec -Raw)).package.metadata
    $stale = @(
        Join-Path $env:USERPROFILE ".nuget\packages\$($meta.id.ToLowerInvariant())\$($meta.version)"
        Join-Path (Split-Path (& (Join-Path $RepoRoot 'tools\Find-Vvvv.ps1')) -Parent) "package-cache\$($meta.id).$($meta.version)"
        # The editor-only companion compiles to its own folder, and vvvv recompiles it only when
        # the .HDE.vl itself changes - not when the dll it calls does. On 2026-11-08 a companion
        # compiled while a node it used was unresolvable stayed cached that way after the dll was
        # fixed, and drew the old, broken picture with nothing in the log.
        Join-Path (Split-Path (& (Join-Path $RepoRoot 'tools\Find-Vvvv.ps1')) -Parent) "package-cache\$($meta.id)_HDE_Plugin.$($meta.version)"
    )
    foreach ($dir in $stale) {
        # Named targets only, and each must look like the package it claims to be.
        if ((Test-Path $dir) -and (Split-Path $dir -Leaf) -match [regex]::Escape($meta.version)) {
            Remove-Item $dir -Recurse -Force
            Write-Host "   evicted stale $($meta.id) $($meta.version) from $(Split-Path $dir -Parent)"
        }
    }
}

# vvvv rewrites a help patch's dependency to the exact version it resolved, and that version
# would then be demanded forever. Normalise the repo copy, not the staged one: each nuspec packs
# help\ straight out of the repo, so a fix applied on the way into dist\ would be invisible in
# the published package.
& (Join-Path $RepoRoot 'tools\Normalize-HelpPatches.ps1')

foreach ($pkg in $Packages) {
    Write-Host "`n   $($pkg.Name)" -ForegroundColor White
    New-Item -ItemType Directory -Force -Path $pkg.PkgDir | Out-Null

    Copy-Item $pkg.VlFile -Destination $pkg.PkgDir
    # A <Package>.HDE.vl beside the package document is the editor-only companion (tooltip
    # viewers, 2026-11-07); vvvv picks it up from the package folder without the user referencing
    # it. Staged when present.
    $hde = [IO.Path]::ChangeExtension($pkg.VlFile, '.HDE.vl')
    if (Test-Path $hde) { Copy-Item $hde -Destination $pkg.PkgDir; Write-Host "      $(Split-Path $hde -Leaf)  (editor-only viewers)" }
    Copy-Item $pkg.Nuspec -Destination $pkg.PkgDir

    [xml]$vl = Get-Content $pkg.VlFile -Raw
    $forwards = @($vl.Document.PlatformDependency | Where-Object { $_.Location -like './lib/*' })
    if ($forwards.Count -eq 0) { throw "$($pkg.Name).vl declares no ./lib/... PlatformDependency" }

    foreach ($fwd in $forwards) {
        $rel       = $fwd.Location -replace '^\./', ''
        $asmName   = [IO.Path]::GetFileNameWithoutExtension($rel)
        $targetDir = Join-Path $pkg.PkgDir (Split-Path $rel -Parent)
        $sourceDir = Join-Path $RepoRoot "src\$asmName\bin\$Configuration\net10.0"

        if (-not (Test-Path $sourceDir)) { throw "Build output not found: $sourceDir" }
        New-Item -ItemType Directory -Force -Path $targetDir | Out-Null

        # Only our own assembly. NetTopologySuite is declared as a NugetDependency in the .vl and
        # resolved by vvvv, which is what every community package that wraps a third-party library
        # does - forwarding someone else's assembly would make us responsible for how their API
        # looks as nodes. CopyLocalLockFileAssemblies puts it in bin\ for the test host's benefit,
        # which is why this copies by name instead of copying the folder.
        foreach ($ext in 'dll', 'xml') {
            $src = Join-Path $sourceDir "$asmName.$ext"
            if (Test-Path $src) { Copy-Item $src -Destination $targetDir }
            elseif ($ext -eq 'dll') { throw "Missing $src" }
        }
        Write-Host "      forwards $asmName"
    }

    # Help patches live in help\<PackageName>\ and are staged as help\, which is where vvvv
    # looks. The nuspec decides whether a package ships any; this only has to agree with it.
    [xml]$nuspec = Get-Content $pkg.Nuspec -Raw
    $shipsHelp = @($nuspec.package.files.file | Where-Object { $_.src -like 'help\*' }).Count -gt 0
    $helpSrc = Join-Path $RepoRoot "help\$($pkg.Name)"
    # A JUNCTION, not a copy (2026-09-25, carried from vl-mapsui): vvvv opens dist\...\help\ for F1
    # and the Help Browser, and a copy there made every edit reached that way land in a file the
    # next build deleted. With a junction there is one file whichever way it is opened, git sees
    # the edit, and a patch edited in the GUI needs no rebuild to be what F1 shows. The package
    # itself is unaffected: pack.ps1 packs help\ straight out of the repository via the nuspec.
    if ($shipsHelp -and (Test-Path $helpSrc) -and (Get-ChildItem $helpSrc -File -Recurse -ErrorAction SilentlyContinue)) {
        $helpDst = Join-Path $pkg.PkgDir 'help'
        try {
            New-Item -ItemType Junction -Path $helpDst -Target $helpSrc -ErrorAction Stop | Out-Null
            Write-Host "      help\ -> junction to help\$($pkg.Name)  (edits from F1 land in the repository)"
        }
        catch {
            Copy-Item $helpSrc -Destination $helpDst -Recurse
            Write-Host "      help\ COPIED from help\$($pkg.Name) - junction failed: $($_.Exception.Message)" -ForegroundColor Yellow
            Write-Host "      edits made after F1 will land in dist\ and the next build refuses until they are copied back" -ForegroundColor Yellow
        }
    }
}

Write-Host "`n== 3/5 upstream packages ==" -ForegroundColor Cyan
#
# The upstream libraries have to sit in the package repository as packages, not merely be
# restorable as assemblies. Without that, VL cannot resolve their types, and the failure is the
# quiet kind: a node whose signature mentions NetTopologySuite.Geometries.Geometry is built but
# none of its links attach, so it vanishes from the compiled program with nothing red anywhere.
# Here that means all of them, since every node in this package names an NTS type.
#
# A real install gets this for free - NuGet pulls VL.NetTopologySuite's dependencies into
# %LOCALAPPDATA%\vvvv\gamma\nugets\ alongside it, which is why Rhino3dm, AssimpNet, OpenCvSharp
# and BruTile are all sitting there from other packages. This reproduces that locally so dist\
# matches what a user would actually have.
#
# Discovered from each .vl rather than listed: anything not starting with VL. is an upstream
# library, since the VL.* ones ship inside vvvv.
$NuGetExe = & (Join-Path $RepoRoot 'tools\Find-Vvvv.ps1') -NuGet
foreach ($pkg in $Packages) {
    [xml]$vl = Get-Content $pkg.VlFile -Raw
    foreach ($dep in @($vl.Document.NugetDependency | Where-Object { $_.Location -notlike 'VL.*' })) {
        $folder = Join-Path $Deps "$($dep.Location).$($dep.Version)"
        if (Test-Path $folder) { Write-Host "      $($dep.Location) $($dep.Version) (already there)"; continue }

        # Transitive dependencies come too, because a real install gets them. NetTopologySuite 2.6
        # brings none of consequence today, but leaving them out is the kind of omission that
        # surfaces as a FileNotFoundException from inside a frame, long after everything static has
        # passed - which is what it did in the sibling repository this script came from.
        #
        # This also pulls copies of things vvvv already ships, such as SkiaSharp. That is what a
        # real install does as well, and vvvv says so in its log: "wasn't picked up because it's
        # provided by vvvv itself".
        & $NuGetExe install $dep.Location -Version $dep.Version -OutputDirectory $Deps `
            -Source 'https://api.nuget.org/v3/index.json' -NonInteractive | Out-Null
        if (-not (Test-Path $folder)) { throw "Could not install $($dep.Location) $($dep.Version) into $Deps" }
        Write-Host "      $($dep.Location) $($dep.Version)"
    }
}

Write-Host "`n== 4/5 staged ==" -ForegroundColor Cyan
foreach ($pkg in $Packages) {
    Get-ChildItem $pkg.PkgDir -Recurse -File |
        ForEach-Object { "   " + $_.FullName.Replace("$Dist\", '') + "  [$($_.Length) B]" }
}

Write-Host "`n== 5/5 done ==" -ForegroundColor Green

Write-Host @"

Next:
  .\tools\Test-VLPackage.ps1            static checks, no vvvv needed
  vvvv.exe <patch> --package-repositories $Dist
"@ -ForegroundColor Yellow
