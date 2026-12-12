<#
.SYNOPSIS
    Every help patch compiled by vvvv's own compiler and run for one frame by its own runtime, and
    the negative tests that prove those checks can fail. One gate, PASS or FAIL.

.DESCRIPTION
    test\VL.NetTopologySuite.PatchTests uses VL.TestFramework (vvvv's NUnit harness, 2026.8.0), which loads
    the installed vvvv 8.x into the test process. Two runs:

      1. the ordinary tests MUST all pass: each help patch compiles with no error message, its
         nodes resolve, and one frame of its Application runs without an exception;
      2. the Negative tests MUST all fail, each with the message below - an unknown node, a patch
         that throws, and a real help patch with a throw injected (which proves the help patches'
         own entry points run, so step 1's "runs" is not a pass on a patch never started).

    A negative test that passes, or fails for another reason, fails the gate: the checks in step 1
    would then not be able to fail the way they claim to.

    Run .\build.ps1 first: VL.NetTopologySuite is found as a package in dist\, as vvvv finds it.
    Written 2026-12-09 in VL.Mapsui, carried here 2026-12-12 with the move to vvvv 8.0. The xunit suite in test\VL.NetTopologySuite.Tests is separate.

.EXAMPLE
    .\build.ps1 ; .\tools\Test-Patches.ps1
#>
param(
    [string]$Configuration = 'Debug'
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$RepoRoot = Split-Path $PSScriptRoot -Parent
$project  = Join-Path $RepoRoot 'test\VL.NetTopologySuite.PatchTests\VL.NetTopologySuite.PatchTests.csproj'

# What each negative test must fail WITH. A new negative test needs a line here, or the gate fails.
$expected = [ordered]@{
    'Negative_unknown_node'                          = 'Not found: FromWKTThatDoesNotExist'
    'Negative_throws_when_run'                       = 'VL.NetTopologySuite negative test: thrown on purpose'
    'Negative_help_patch_with_a_throw_fails_when_run' = 'VL.NetTopologySuite negative test: help patch ran'
}

if (-not (Test-Path (Join-Path $RepoRoot 'dist\VL.NetTopologySuite\VL.NetTopologySuite.vl'))) {
    Write-Host 'dist\VL.NetTopologySuite is not staged - run .\build.ps1 first' -ForegroundColor Red
    exit 1
}

$results = Join-Path ([IO.Path]::GetTempPath()) "vl-mapsui-patchtests-$PID"
New-Item -ItemType Directory $results -Force | Out-Null
try {
    Write-Host '== build =='
    dotnet build $project -c $Configuration --nologo -v q 2>&1 | Select-String -Pattern ' error ' | ForEach-Object { Write-Host "   $_" -ForegroundColor Red }
    if ($LASTEXITCODE -ne 0) { Write-Host 'FAIL - the test project does not build' -ForegroundColor Red; exit 1 }

    function Invoke-Run([string]$name, [string]$filter) {
        $trx = Join-Path $results "$name.trx"
        dotnet test $project -c $Configuration --no-build --nologo --filter $filter --logger "trx;LogFileName=$trx" 2>&1 | Out-Null
        [xml]$x = Get-Content $trx -Raw
        $ns = New-Object Xml.XmlNamespaceManager($x.NameTable)
        $ns.AddNamespace('t', $x.DocumentElement.NamespaceURI)
        foreach ($r in $x.SelectNodes('//t:UnitTestResult', $ns)) {
            $msg = $r.SelectSingleNode('t:Output/t:ErrorInfo/t:Message', $ns)
            [pscustomobject]@{ Name = $r.testName; Outcome = $r.outcome; Message = if ($msg) { $msg.InnerText } else { '' } }
        }
    }

    $failures = 0

    Write-Host "`n== 1. help patches: compile, then run one frame (must PASS) =="
    $positive = @(Invoke-Run 'positive' 'TestCategory!=Negative')
    foreach ($r in $positive) {
        if ($r.Outcome -eq 'Passed') { Write-Host ("  ok    {0}" -f $r.Name) -ForegroundColor DarkGray }
        else {
            $failures++
            Write-Host ("  FAIL  {0}" -f $r.Name) -ForegroundColor Red
            ($r.Message -split "`n" | Select-Object -First 4) | ForEach-Object { Write-Host "          $($_.Trim())" -ForegroundColor Red }
        }
    }
    if ($positive.Count -eq 0) { $failures++; Write-Host '  FAIL  no test ran' -ForegroundColor Red }

    Write-Host "`n== 2. negative tests (must FAIL, each for its own reason) =="
    $negative = @(Invoke-Run 'negative' 'TestCategory=Negative')
    foreach ($name in $expected.Keys) {
        $r = $negative | Where-Object Name -eq $name
        if (-not $r) { $failures++; Write-Host ("  FAIL  {0} did not run" -f $name) -ForegroundColor Red; continue }
        if ($r.Outcome -eq 'Passed') { $failures++; Write-Host ("  FAIL  {0} PASSED - the check it guards cannot fail" -f $name) -ForegroundColor Red; continue }
        if ($r.Message -notlike "*$($expected[$name])*") {
            $failures++
            Write-Host ("  FAIL  {0} failed for another reason:" -f $name) -ForegroundColor Red
            ($r.Message -split "`n" | Select-Object -First 3) | ForEach-Object { Write-Host "          $($_.Trim())" -ForegroundColor Red }
            continue
        }
        Write-Host ("  ok    {0} failed as it must: {1}" -f $name, $expected[$name]) -ForegroundColor DarkGray
    }
    foreach ($r in $negative | Where-Object { -not $expected.Contains($_.Name) }) {
        $failures++; Write-Host ("  FAIL  {0} has no expected message in Test-Patches.ps1" -f $r.Name) -ForegroundColor Red
    }

    Write-Host ''
    if ($failures) { Write-Host "FAIL - $failures problem(s)" -ForegroundColor Red; exit 1 }
    Write-Host ("PASS - {0} patch test(s) passed, {1} negative test(s) failed as they must." -f $positive.Count, $expected.Count) -ForegroundColor Green
    Write-Host '  One frame proves the patch starts in vvvv''s runtime without an exception. It does not'
    Write-Host '  prove what it draws, nor anything a later frame or a click would do.'
    exit 0
}
finally {
    Remove-Item $results -Recurse -Force -ErrorAction SilentlyContinue
}
