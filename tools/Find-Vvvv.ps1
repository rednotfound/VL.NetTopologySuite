<#
.SYNOPSIS
    Locates the newest installed vvvv gamma and returns the path to vvvv.exe or vvvvc.exe.

.DESCRIPTION
    vvvv gamma installs side-by-side: every version gets its own folder under
    C:\Program Files\vvvv\ (vvvv_gamma_7.0-win-x64, vvvv_gamma_7.4-win-x64, ...).
    Picking "the newest" by sorting folder names as strings breaks as soon as a 7.10
    exists ("7.4" sorts above "7.10"), so parse the version out and compare numerically.

    Folder names seen in the wild:
        vvvv_gamma_7.4-win-x64
        vvvv_gamma_7.0-win-x64
        vvvv_gamma_6.5
        vvvv_gamma_5.3-0222-gc9b9f1b9c9
        vvvv_gamma_2021.4.12

    2021.x is the old .NET Framework line and is deliberately excluded -- VL.GIS targets
    net8.0, which needs gamma 6.0 or newer.

.EXAMPLE
    $vvvv = & .\tools\Find-Vvvv.ps1
.EXAMPLE
    $vvvvc = & .\tools\Find-Vvvv.ps1 -Compiler
.EXAMPLE
    $nuget = & .\tools\Find-Vvvv.ps1 -NuGet
#>
[CmdletBinding(DefaultParameterSetName = 'Editor')]
param(
    # Return vvvvc.exe (the commandline compiler) instead of vvvv.exe.
    [Parameter(ParameterSetName = 'Compiler')]
    [switch]$Compiler,

    # Return a NuGet.exe that ships with vvvv, so packing needs no separate install. 8.0 ships none
    # (its install is slim), so this one takes any installed gamma that has it, ignoring the range.
    [Parameter(ParameterSetName = 'NuGet')]
    [switch]$NuGet,

    # Lowest acceptable gamma version. 8.0 (2026-12-08) runs on .NET 10, which this package targets
    # since 2026-12-09; the family stopped releasing for 7.x then (the maintainer).
    [version]$MinimumVersion = '8.0',

    # Highest acceptable gamma version, exclusive. Raise this on purpose, not by installing something.
    [version]$BelowVersion = '9.0',

    [string]$SearchRoot = 'C:\Program Files\vvvv'
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$relativeExe =
    if     ($Compiler) { 'vvvvc.exe' }
    elseif ($NuGet)    { 'tools\NuGet.exe' }
    else               { 'vvvv.exe' }

if (-not (Test-Path $SearchRoot)) {
    throw "vvvv install root not found: $SearchRoot"
}

$candidates = Get-ChildItem $SearchRoot -Directory -ErrorAction SilentlyContinue |
    ForEach-Object {
        # vvvv_gamma_7.4-win-x64 -> 7.4 ; vvvv_gamma_5.3-0222-g... -> 5.3
        if ($_.Name -match '^vvvv_gamma_(\d+)\.(\d+)') {
            $exe = Join-Path $_.FullName $relativeExe
            if (Test-Path $exe) {
                [pscustomobject]@{
                    Version = [version]"$($Matches[1]).$($Matches[2])"
                    Path    = $exe
                    Folder  = $_.Name
                }
            }
        }
    } |
    Where-Object { $NuGet -or ($_.Version -ge $MinimumVersion -and $_.Version -lt $BelowVersion) } |
    # A release folder (vvvv_gamma_8.0-win-x64) before a preview build of the same version
    # (vvvv_gamma_8.0-0328-g2d427d5a66-win-x64), whose packs carry a prerelease suffix.
    Sort-Object @{ Expression = 'Version'; Descending = $true },
                @{ Expression = { $_.Folder -match '^vvvv_gamma_\d+\.\d+-\d+-g' }; Descending = $false }

if (-not $candidates) {
    throw "No vvvv gamma >= $MinimumVersion and < $BelowVersion with $relativeExe found under $SearchRoot"
}

$candidates[0].Path
