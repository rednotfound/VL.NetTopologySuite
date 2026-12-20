# Releasing VL.NetTopologySuite

The steps to a first release on nuget.org, what each one proves, and the decisions that are still
the maintainer's. Written 2026-09-25, when the node surface had been unchanged since 2026-08-28,
every help patch had been reviewed by hand, and the fake install passed for the first time.

**Nothing here is done automatically, and nothing is pushed without the maintainer saying so.**
A push to nuget.org cannot be undone — a version can be unlisted, never deleted — so the order below
is: prove locally, then push by hand, then automate for the *second* release.

Order across the sibling repositories (from vl-overworld's plan): **VL.NetTopologySuite first**,
then VL.NetTopologySuite.GeoJSON (formerly VL.GeoJSON, renamed 2026-10-18; it needs this
package's 0.0.3-alpha for `GetAttribute`) and VL.Mapsui, then VL.Overworld. This package gates the
chain.

---

## Where it stands (2026-09-25)

| step | proves | state |
|---|---|---|
| `dotnet test` | the arithmetic | ✅ 126 tests |
| `tools\Test-VLPackage.ps1` | the package can contribute nodes at all (`ImportAsIs`, the `.vl` at the root, the nuspec files list) | ✅ |
| `tools\Test-VLPatch.ps1` | every `.vl` well formed, `Help.xml` complete, every node F1-flagged | ✅ 16 documents |
| `pack.ps1` + `tools\Compile-HelpPatches.ps1` | every node in every help patch resolves against the **packed** nupkg, read from the generated C# | ✅ 15 patches |
| **`tools\Test-Install.ps1`** | `nuget install` from `dist\feed` brings NetTopologySuite and NetTopologySuite.Features along, and every help patch **inside the installed package** compiles with that install as the only package repository | ✅ first pass 2026-09-25 |
| the vvvv GUI | every category on a screen, every help patch computing what its notes say, F1 on all 39 nodes | ✅ 2026-08-14 … 2026-09-25 |
| the maintainer's own review in vvvv | the patches read right to someone who reads vvvv help daily | ✅ 2026-09-24/25, eleven patches adjusted by hand and committed |
| publish to nuget.org | a stranger's vvvv can install it | ✅ **2026-09-26, `0.0.1-alpha`**, browser upload by the maintainer (way A), validated and indexed within the hour |
| install from nuget.org into a fresh folder | nuget.org behaves like the local feed | ✅ 2026-09-26: `nuget install VL.NetTopologySuite -Version 0.0.1-alpha -PreRelease` from nuget.org alone brought NetTopologySuite 2.6.0 and NetTopologySuite.Features 2.1.0; all 15 shipped help patches compiled with that folder as the only package repository; `HowTo Find the shortest path` opened from it in vvvv and drew the town and the path |
| tag `v0.0.1-alpha` on GitHub | the source that matches the package is findable | ✅ 2026-09-26, pushed with main |
| `Test-Install.ps1 -FromNuGetOrg -Version 0.0.1-alpha` | the same, repeatably, with no local feed and no cache: the installed nupkg carries nuget.org's `.signature.p7s` | ✅ 2026-09-26, 3 packages, 15 of 15 compile; the two guards (non-empty folder, missing `-Version`) negative-tested |
| listed at vvvv.org/packs | the `VL` tag did its job | ✅ 2026-09-26, both VL.NetTopologySuite and VL.Mapsui appear |
| GitHub release on the tag | release notes readable without opening the nuspec | ✅ 2026-10-19, the maintainer, in the browser: all four tags (`v0.0.1-alpha` … `v0.0.4-alpha`), each a pre-release, `v0.0.4-alpha` marked latest |
| the README's install path, walked by the maintainer in vvvv | the one check no script can make: a person follows the README's "Getting started" (and the guide's "Install and your first geometry") against the published package | ⬜ the maintainer (VL.Mapsui's was walked 2026-09-26: "可以用") |
| working version bumped to `0.0.2-alpha` | a local repack can never be mistaken for the published package | ✅ 2026-09-26 |

**The GitHub release** (repository → Releases → Draft a new release → choose tag `v0.0.1-alpha` →
title `VL.NetTopologySuite 0.0.1-alpha` → tick **Set as a pre-release** → Publish). Body:

```markdown
The first release, a prerelease. **EARLY — not ready for real work yet:** the node
surface may still change between prereleases.

- 39 nodes in six categories — NetTopologySuite.Geometry, NetTopologySuite.Feature, NetTopologySuite.Operation, NetTopologySuite.IO, NetTopologySuite.Index, NetTopologySuite.Network
- 126 tests, 15 help patches, and F1 on every node opens one
- Geometry from coordinates, inspection and validation, buffer / overlay / predicates / distance,
  WKT in and out, a spatial index, and a shortest path over a street network
- Coordinates are copied on the way in and out, so a geometry cannot be moved behind your back
- Wraps NetTopologySuite 2.6.0; verified in vvvv gamma 7.4

Install in vvvv (Quad menu → Manage Nugets → Commandline):

    nuget install VL.NetTopologySuite -pre

NuGet: https://www.nuget.org/packages/VL.NetTopologySuite/0.0.1-alpha
```

Optional, and the same for VL.Mapsui: the GitHub repository has no **description** or **topics**
yet (Settings, or the gear beside *About*). A description such as *NetTopologySuite geometry nodes
for vvvv gamma* and topics `vvvv`, `vl`, `nettopologysuite`, `geometry`, `gis` are what GitHub
search and the vvvv community find a repository by.

**nuget.org, checked 2026-09-25:** the four family IDs (`VL.NetTopologySuite`, `VL.GeoJSON`,
`VL.Mapsui`, `VL.Overworld`) do not exist there yet, so no ID is taken and the first push creates
the package under the pushing account. `VL.GIS` exists with six versions (`0.0.1` … `0.2.0-alpha`),
**all unlisted** — they no longer appear in search or in the maintainer's public profile, but each
is still installable by exact version. That account is the one this package will be published
from, and its existing API key may be scoped to `VL.GIS` only — see step 1 below.

**The gate ran green in full on 2026-09-25 after the release notes were written**, as its own step
before the commit: build, 126 tests, `Test-VLPackage`, `Test-VLPatch`, pack, `Compile-HelpPatches`
(15 patches), `Test-Install` (3 packages, 15 installed patches compile).

`Test-Install.ps1` is the strongest evidence available short of publishing. It is carried from
vl-geojson (which carried it from vl-mapsui) and was not negative-tested here; its "does not even
install" path was exercised there. It does **not** prove nuget.org behaves like a local feed, and
it does not prove the patches *run* — only the GUI round does.

---

## Versioning — a prerelease, in step with the family

Decided by the maintainer on 2026-09-25:

- **Every release is a prerelease until further notice.** The version always carries a
  `-suffix`; nuget.org then hides it from a default search and a user installs it with
  `nuget install VL.NetTopologySuite -pre`. There is no "正式版" planned yet, and nothing here
  should read as if there were.
- **The version is managed together with VL.Mapsui's, and the four family packages stay in step
  — at least to begin with.** All four (`VL.NetTopologySuite`, `VL.GeoJSON`, `VL.Mapsui`,
  `VL.Overworld`) are at **`0.0.1-alpha`** on 2026-09-25, and VL.Mapsui's nuspec declares its
  dependency on `VL.NetTopologySuite 0.0.1-alpha`. So the first release is **`0.0.1-alpha`**, the
  same suffix as the siblings (not `-pre`, not `-preview`), and the number the nuspec already
  holds. The earlier idea of `0.1.0-alpha` is withdrawn.
- **Right after publishing, the working version becomes `0.0.2-alpha`** (the rule vl-mapsui wrote
  down): the dev loop repacks the same version all day, and NuGet uses any cached copy whose
  version matches without looking at the feed — once a real `0.0.1-alpha` exists in someone's
  cache, a local one with that number is indistinguishable from it. Whoever bumps VL.Mapsui bumps
  this one the same day, and VL.Mapsui's dependency line follows.
- **One place holds the version:** `<version>` in `VL.NetTopologySuite.nuspec`. There is no
  publish workflow overriding it. The help patches pin `Version="0.0.0"`
  (`tools\Normalize-HelpPatches.ps1`) and never change.

## Decisions — settled and open

Settled by the maintainer on 2026-09-25:

- **The description keeps its first line, `EARLY - not ready for real work yet.`** It is true, and
  a prerelease page should say so.
- **`<readme>docs\README.md</readme>` is in the nuspec.** `nuget pack` accepts it (it refuses when
  the file is not in `<files>`; `README.md` was already packed to `docs\`), `Test-VLPackage` passes,
  and the packed nuspec carries the element — checked in the nupkg.
- **The public home.** The nuspec `projectUrl` and `repository`, and the git remote, all say
  `github.com/rednotfound/VL.NetTopologySuite`, and the repository is public (checked 2026-09-25,
  as are the other three and vvvv-gis). `<authors>` and `<owners>` read
  `VL.NetTopologySuite Contributors`.

Open: **who pushes, and how.** The maintainer wants to learn the process step by step before
choosing; the three ways nuget.org offers in 2026 are laid out below. Whichever it is, **the
maintainer performs the irreversible step**: a session prepares, validates and commits, then hands
over and stops.

## The three ways to publish in 2026, and which to learn first

Checked against the official documentation on 2026-09-26. The nuget.org account page now labels
**API Keys "Not Recommended"**, and the reason is a policy change announced on the .NET Blog on
2026-08-03 (*Strengthening NuGet Supply Chain Security: Reducing API Key Lifetime*):

- "Starting August 17, 2026, new API keys will be limited to 30 days. A 365-day duration will no
  longer be available for new API keys."
- "All existing API keys created before that date will expire on November 1, 2026." So the key
  that published VL.GIS, whatever its expiry says, stops working on that date.
- For CI: migrate to **Trusted Publishing** (OIDC, launched September 2025).
- For manual publishing: "Package publishing through the NuGet.org web interface remains available
  for manual scenarios."

### A. Upload in the browser — no key at all (recommended for `0.0.1-alpha`)

1. Sign in at https://www.nuget.org and select **Upload** in the top menu.
2. Browse to `dist\feed\VL.NetTopologySuite.0.0.1-alpha.nupkg`, open it.
3. nuget.org reads the package and shows a **Verify** section with every field from the nuspec —
   id, version, description, tags, dependencies, licence — and, because the nuspec names a
   `<readme>`, a **Preview** button that renders `docs\README.md` exactly as the package page will.
   If the ID were already taken this is where it would say so (it is not; checked 2026-09-25).
4. Anything wrong: change the nuspec, repack, upload again — nothing has been published yet.
5. **Submit.** This is the irreversible step. Validation and indexing "usually take less than
   15 minutes"; until then the package sits under *Manage packages → Unlisted Packages* with a
   "not yet published" notice, then an email confirms it.

What it teaches: every field a stranger will see, checked by eye before the one click that cannot
be undone, with no secret created and nothing stored anywhere. What it costs: a browser step per
release, so it does not scale — which is fine for the first one.

### B. A 30-day API key from the command line — the old way, still working

*Account → API Keys → Create*: name `vl-family`, expiry at most 30 days now, scope **Push new
packages and package versions**, glob pattern `VL.*`. Copy once. Then, with the key in an
environment variable for the one shell session and never on a command line that reaches a history:

```powershell
$env:NUGET_KEY = Read-Host -AsSecureString "nuget.org API key" | ConvertFrom-SecureString -AsPlainText
$nuget = .\tools\Find-Vvvv.ps1 -NuGet
& $nuget push .\dist\feed\VL.NetTopologySuite.0.0.1-alpha.nupkg -Source https://api.nuget.org/v3/index.json -ApiKey $env:NUGET_KEY
```

It works, and a repeat push of an existing version is refused (409), so it is safe to retry. But
a key now lives 30 days, so every release month needs a fresh one — the exact chore Trusted
Publishing removes. Use this only if the browser upload is unavailable for some reason.

### C. Trusted Publishing from GitHub Actions — no stored secret (the shape from `0.0.2-alpha`)

The workflow asks GitHub for a short-lived OIDC token that says "this is repository
`rednotfound/VL.NetTopologySuite`, workflow `publish.yml`"; nuget.org checks it against a policy
the maintainer registered and hands back a **temporary API key valid for one hour**, used once.
Nothing is stored in GitHub secrets except, optionally, the nuget.org username.

1. On nuget.org: username → **Trusted Publishing** → add a policy. *Repository Owner*
   `rednotfound`, *Repository* `VL.NetTopologySuite`, *Workflow File* `publish.yml` (file name only),
   *Environment* empty, scope **Push new packages and package versions**, glob `VL.*`, owner: you.
   For a public repository the policy is active at once; a private one is "temporarily active" for
   seven days until the first successful publish locks it to the repository's IDs.
2. In the repository, `.github\workflows\publish.yml`, triggered by a pushed tag `v*`, with the two
   lines the docs insist on:
   ```yaml
   jobs:
     publish:
       runs-on: windows-latest
       permissions:
         contents: read
         id-token: write            # lets GitHub issue the OIDC token
       steps:
         - uses: actions/checkout@v4
         - uses: actions/setup-dotnet@v4
           with: { dotnet-version: 8.0.x }
         # build src\, then pack with the nuspec (nuget.exe or dotnet pack) into dist\feed
         - name: NuGet login (OIDC -> temporary API key)
           uses: NuGet/login@v1
           id: login
           with:
             user: ${{ secrets.NUGET_USER }}   # the nuget.org USERNAME, not the email
         - name: push
           run: dotnet nuget push dist\feed\*.nupkg --api-key ${{ steps.login.outputs.NUGET_API_KEY }} --source https://api.nuget.org/v3/index.json
   ```
3. `git push origin v0.0.2-alpha` is then the irreversible step.

What it costs, and why it is not the first release: a GitHub runner has no vvvv, so `vvvvc`,
`Compile-HelpPatches` and `Test-Install` cannot run there — the workflow packs and pushes, and the
gate stays a local step that must be green *before* the tag. The runner also packs with a
different NuGet than vvvv's, so the first run should be compared against a local `pack.ps1` output
(same file list, same nuspec inside). Written once, the same file serves VL.Mapsui, VL.GeoJSON and
VL.Overworld with one policy each on nuget.org.

**Recommendation:** **A** for `0.0.1-alpha`, on this package and then VL.Mapsui — the maintainer
sees every field before the click, and no key is created that expires on 2026-11-01 anyway. Then
**C** for `0.0.2-alpha` across the family. **B** only as a fallback. Whatever key published VL.GIS
can be deleted now; it dies on 2026-11-01 regardless.

---

## The steps, in order

Every step is separate, and a validator never runs in the same command as a commit or a push.

```powershell
# 0. vvvv closed. The tree clean except for what this release changes.
git status

# 1. The version stays 0.0.1-alpha (see Versioning). Only the <releaseNotes> change: they still
#    say "First package. Not published." Same file, one commit.

# 2. Everything green, from a clean build:
.\build.ps1
dotnet test test\VL.NetTopologySuite.Tests\VL.NetTopologySuite.Tests.csproj
.\tools\Test-VLPackage.ps1
.\tools\Test-VLPatch.ps1
.\pack.ps1 -NoBuild
.\tools\Compile-HelpPatches.ps1
.\tools\Test-Install.ps1                # the fake install; reads the version from the nuspec

# 3. One GUI round on the packed package, as a user would see it:
#    open the Help Browser, find VL.NetTopologySuite, open the Explanation, press F1 on a node.
.\tools\Open-HelpPatch.ps1 "Explanation"

# 4. Commit the release notes by name, tag, push the source.
git add VL.NetTopologySuite.nuspec
git commit -m "release: 0.0.1-alpha"
git tag v0.0.1-alpha
git push origin main --tags

# 5. The maintainer publishes the package: nuget.org -> Upload -> dist\feed\VL.NetTopologySuite.0.0.1-alpha.nupkg
#    -> Verify (Preview the readme) -> Submit. This is the irreversible step. (Way A below; B and C
#    are the command-line and the GitHub Actions alternatives.)

# 6. Wait for validation and indexing (usually under 15 minutes), then in a vvvv that has never seen the package:
#    vvvv's command line:   nuget install VL.NetTopologySuite -pre
#    Help Browser -> VL.NetTopologySuite -> the fifteen patches; F1 on a node.

# 7. A GitHub release on the tag, with the nuspec's release notes as its body. The maintainer, in the
#    browser, at the same sitting as the upload: Releases -> Draft a new release -> choose the EXISTING
#    tag -> title "VL.NetTopologySuite <version>" -> body = that version's paragraph from the nuspec ->
#    tick "Set as a pre-release" (every version while alpha) and "Set as the latest release" -> Publish.
#    The README links the Releases page (until 2026-11-14 its update section, now in docs/GUIDE.md, did), so a tag without a release is a dead
#    link for them. The first four were done together on 2026-10-19 after the README said that.

# 8. The same day: bump the working version to 0.0.2-alpha in the nuspec (see Versioning), so a
#    local repack can never be mistaken for the published package.
```

**Automation comes second.** A GitHub Actions workflow that packs on a tag and pushes with a
repository secret is the right shape for the *second* release, once the first has shown the
package page, the dependency resolution and the help browser all behave. vl-geojson has no such
workflow yet either; when one is written it should override the nuspec version from the tag.

---

## What the release does not change

- **The help patches pin `0.0.0`**, like every pack that ships with vvvv. They keep working across
  versions; `Normalize-HelpPatches.ps1` restores the pin after any GUI session.
- **The two `NugetDependency` lines in `VL.NetTopologySuite.vl`** (NetTopologySuite 2.6.0,
  NetTopologySuite.Features 2.1.0) and the two `<dependency>` lines in the nuspec must keep
  matching. The install test checks that both dependencies arrive.
- **The `VL` tag** in the nuspec is what lists the package at https://vvvv.org/packs.

---

## `0.0.2-alpha` — ready on 2026-10-17, and the sooner the better

What it carries: the top category renamed from `NTS` to `NetTopologySuite` (the one change a user
notices), one type per source file, `Test-Install -FromNuGetOrg`, the README install section. The
whole gate ran green on 2026-10-17 after the rename, and the NodeBrowser showed the
`NetTopologySuite` folder for that search term.

**Why soon:** every day `0.0.1-alpha` is the latest, a new user searches for the package's name
and finds nothing, and every patch they save writes `NTS.*` category hints that will read as stale
afterwards. Nothing in `0.0.2-alpha` is half done, and a prerelease is allowed to move. The rename
breaks no patch that references our nodes by name with the category as a `LastCategoryFullName`
hint - **but it does break a node with a hard `<CategoryReference Name="NTS">`**, which `vvvvc`
enforces; VL.Overworld's Tutorial 1.1 failed that way on 2026-10-18 and was repointed. Found after
the release notes said "keep working"; recorded here rather than rewritten there.

**How:** way A again (browser upload) - it is known to work and takes ten minutes; Trusted
Publishing (way C) is worth setting up for the family, but as its own task, not as a gate in
front of this release. The steps are the same list as for the first release: rewrite the
`0.0.2-alpha` line of `<releaseNotes>` (it still says "In development"), run the gate, tag
`v0.0.2-alpha`, push, upload, install back with `-FromNuGetOrg -Version 0.0.2-alpha`, bump the
tree to `0.0.3-alpha` the same day. VL.Mapsui's dependency `VL.NetTopologySuite 0.0.1-alpha` is
a floor, so it needs no change.

## `0.0.3-alpha` — 2026-10-18

`GetAttribute` and the family dependency direction. Released the same day it was ready because
VL.NetTopologySuite.GeoJSON's nuspec names this version as its floor and could not publish before
it. Browser upload again; validated within minutes; `Test-Install -FromNuGetOrg -Version 0.0.3-alpha`
green. The nupkg was repacked after the release notes were written - a pack made before the last
nuspec edit carries the old notes, so **pack after the notes, then verify the notes inside the
nupkg, then tag**. Working version `0.0.4-alpha`.

## `0.0.4-alpha` — 2026-10-18, evening

The tooltip rewrite alone (no node changed). Released before tier 1 at the maintainer's own
suggestion - "主要我们经验确实不足" - because one change per release and a fourth walk through the
process were both worth more than saving a version number. Gate green at `a9ca72d`; notes written
first, then packed, then the nupkg opened and its nuspec and XML checked (`GetAttribute`'s hover is
the short one) before the tag. Browser upload; the email came within minutes.

**The install-back failed once, and it was not the package.** The first
`Test-Install -FromNuGetOrg -Version 0.0.4-alpha` run reported 14 of 15 patches, `HowTo Create a
polygon` failing in the *export* step with `Stride.Core.targets(108,5): error : Failed to run
assembly processor` - that is Stride's post-build tool, which runs after the C# was generated and
every node had resolved. The same bytes had compiled 15 of 15 from the local feed minutes earlier,
and a second run from nuget.org passed 15 of 15 with the signature check. So: an export-step error
that names Stride is a rerun first, and a package problem only if it repeats. Working version
`0.0.5-alpha`; tier 1 lands there.

## `0.0.5-alpha` — 2026-11-08

Tier 1 (15 nodes), `Outlines`, and the HDE companion that draws a Geometry in the editor; 56
nodes. The maintainer went through all 16 help patches in the GUI first; `Normalize-HelpPatches`
set the dependency back to `0.0.0`, and `Test-VLPatch` found three problems, two of them the
checker's own (a `SlotId` counted as an `Id`; the maintainer's sample WKT strings beside an input
read as dangling, now a warning for String constants only) and one real (High help flags carried
along when a node is copied into another patch). Gate green at `b8daac6`, the nupkg opened and its
16 patches compared with the tree before the tag. Browser upload; install-back from nuget.org green
on the first run. One thing the release could not fix: the README packed into it still said tier 1
was "not yet on nuget.org", so the package page reads stale until `0.0.6-alpha` - update the
README's status line *before* packing, next time. Working version `0.0.6-alpha`.

## `0.0.6-alpha` — 2026-11-08, evening

The VL-shaped rethink: seven shape nodes by position and size (`Rectangle`, `Rectangle (Join
Points)`, `Circle`, `Ellipse`, `RegularPolygon`, `Arc`, `Sector`), `Coordinate (FromVector2)`, and
**BREAKING** `Read WKT` / `Write WKT` renamed `FromWKT` / `ToWKT` with no alias; 64 nodes. The drawn
IOBox keeps its view while you edit, over a dot grid with a size label, and both viewers now use
the community's `LayerWidget` + `TransformSRT` pattern (VL.Skia's own help example) instead of the
editor's `LayerViewer`. `ToVector2` was built and dropped before release (the one lossy node).

The maintainer asked for an overall review before the tag was pushed: is anything serious, too
special, badly named or misplaced? It found no blocker; it moved `ViewFrame`'s arithmetic into its
own file (one type per file), corrected tool comments that still said VL.GIS, and moved
`PointViewer` off `LayerViewer` and its invisible frame (a point IOBox was on a checkerboard beside
geometry IOBoxes on the tooltip background). `ViewFrame` stays in the runtime library for now
(ROADMAP); the shapes keep three names rather than VL.Skia's one `Segment`. The README status line
was updated before packing this time, and the Explanation front door lists the eight new nodes.
Gate green at `ea31941` from a clean build, local tag moved there before it was pushed. Browser
upload; `Test-Install -FromNuGetOrg -Version 0.0.6-alpha` green: signed, dependencies along, all 17
patches compile from the install. Working version `0.0.7-alpha`.

**What it breaks downstream:** every patch with `Read WKT` / `Write WKT` - VL.Mapsui's help (9
patches) and VL.Overworld's tutorials (6, plus one uncommitted). Their nuspecs ask for a *minimum*
version, so a user who installs `0.0.6-alpha` gets red nodes there until they follow. Plan agreed
the same evening: VL.NetTopologySuite.GeoJSON renames `Read GeoJSON` / `Write GeoJSON` to
`FromGeoJSON` / `ToGeoJSON` in the same round, then VL.Mapsui and VL.Overworld change both names
once and release, in the family's order.

## `0.0.7-alpha` — 2026-11-14

`GeometryEditor` (a geometry drawn by hand in an editor window) and `SetSRID`; 66 nodes, 335 tests,
20 help patches. `ICrsCatalog` lets VL.PROJ name any EPSG code in the window and the IOBox. The
pre-release review found two things: the Explanation front door did not list the two new nodes,
and the README packed into the nupkg still described `0.0.6-alpha` (56 nodes, 16 patches, no
editor); both fixed in `41cbd11` before packing. Gate green from a clean build, the nupkg opened
and its 20 patches compared with the tree. The working branch was fast-forwarded into `main`
locally and tagged; the maintainer pushed `main` and the tag and uploaded in the browser.
`Test-Install -FromNuGetOrg -Version 0.0.7-alpha` green on the first run once the package was
indexed (signed, dependencies along, 20 of 20 patches compile). Working version `0.0.8-alpha`.

**GitHub releases, backfilled the same day.** The maintainer noticed the releases page stopped at
`0.0.4-alpha`. `gh` is installed and logged in on this machine now, so step 7 above can be done
from a session after the maintainer's push: `gh release create <tag> --verify-tag --prerelease`,
body = the version's paragraph from the nuspec, the install line and the nuget.org link. Made that
day: `v0.0.5-alpha`, `v0.0.6-alpha`, `v0.0.7-alpha` here (the last one latest), and in the
siblings `VL.NetTopologySuite.GeoJSON` `v0.0.1-alpha` / `v0.0.2-alpha` (its remote had no tags at
all) and `VL.Mapsui` `v0.0.2-alpha`, each tag on the commit whose nuspec matched the one downloaded
from nuget.org.

## `0.0.8-alpha` — 2026-11-14, night

Tier 2: 18 new nodes, 84 in all (the operations a geometry library is expected to have, WKB, and
`Vertices`), merged as PRs #6-#9, and a whole-package review before packing (two read-only
reviews, one of the nodes and one of the help against the core and community packs). The review's
node findings were fixed in `d2717ba` (no node throws, returns null or runs unbounded;
`ReviewRegressionTests`), its help findings in `c2952f6` and `b584288` (23 patches, nine noun
topics, all 84 nodes on the Explanation). **Behaviour change worth the release notes:** a node
whose input is missing now gives an empty geometry instead of null, and `Distance` NaN instead of
0 when a side is empty. Gate green from a clean build: 461 tests, `Test-VLPackage`,
`Test-VLPatch`, `pack -NoBuild`, 23 of 23 patches compiled against the nupkg, `Test-Install`; the
nupkg opened and its 23 patches compared with the tree (the four merged-away patches absent), its
README and release notes the new ones. GUI: every new or changed patch seen and arranged by the
maintainer the same evening on the same build. Merged as PR #10, tagged `v0.0.8-alpha` on the merge
(the maintainer pushed the tag), uploaded in the browser by the maintainer. nuget.org served the
flat container before the registration index: `nuget install` said "not found" for some minutes
after the email, then `Test-Install -FromNuGetOrg -Version 0.0.8-alpha` was green (signed,
dependencies along, 23 of 23 patches compile). GitHub release made with `gh`. Working version
`0.0.9-alpha`. The README packed into 0.0.8 is the long one; the short vvvv-library README (PR #11)
ships with 0.0.9.

## `0.0.9-alpha` — 2026-11-15

No node changed. Two things since `0.0.8-alpha`: the package page (the short vvvv-library README
of PR #11, authors and owners `red` and the LICENSE inside the package in PR #13, a one-sentence
description in PR #14), and the editor's FeatureViewer (PR #15): a feature inside a collection is
drawn short, so an IOBox of a Spread of Feature draws its items instead of `Spread<Feature>` `[89]`.
The cause was the editor's, measured with nine probes in vvvv 8.0 preview and written in CLAUDE.md:
a collection's rows are drawn only when the whole view fits the IOBox.

Gate green from a clean build on branch `release/0.0.9-alpha`: 469 tests, `Test-VLPackage`,
`Test-VLPatch`, `pack -NoBuild`, 23 of 23 patches compiled against the nupkg, `Test-Install`; the
nupkg opened: 23 help patches, the HDE companion, `docs/LICENSE`, and its nuspec read back
(version, authors `red`, the new release notes). GUI: the viewer change was seen the same day in
vvvv 8.0 preview on this source, with hand-built features and with 783 OpenStreetMap features.
**Not done before packing:** the Help Browser and F1 round on the packed package (step 3), and
nothing was tried in vvvv 7.4. The first draft of the release notes said the third-party notices
are inside the package; opening the nupkg showed only the LICENSE is, and the notes were corrected
before the commit.

Merged as PR #16, tagged `v0.0.9-alpha` on the merge and the tag pushed (this time by Claude, on the
maintainer's word), uploaded in the browser by the maintainer. Minutes after the email,
`Test-Install -FromNuGetOrg -Version 0.0.9-alpha` was green at the first try (signed, dependencies
along, every shipped help patch compiles). GitHub release made with `gh`. Working version
`0.0.10-alpha`.

## `0.0.10-alpha` — 2026-11-18

No node changed. The GeometryEditor window draws a basemap offered by VL.Mapsui (PR #17, built
2026-11-16). Released because the maintainer, installing from nuget.org to record a video, did not
find the basemap: it had only ever been seen from local builds. Gate green on `main`: 479 tests,
`Test-VLPackage`, `Test-VLPatch` (84 of 84 on F1), `pack -NoBuild`, 23 of 23 patches compiled,
`Test-Install`. **No GUI round on the packed package**; the basemap was last seen in vvvv 7.4 on
2026-11-16. Uploaded in the browser by the maintainer, the first of four that evening
(VL.NetTopologySuite.GeoJSON 0.0.3-alpha, VL.PROJ 0.0.2-alpha, then VL.Mapsui 0.0.5-alpha, which
requires this). `Test-Install -FromNuGetOrg -Version 0.0.10-alpha` failed once minutes after the
listing and passed twice after (signed, 23 of 23); the first output was not kept. Working version
`0.0.11-alpha`.

## `0.0.11-alpha` — 2026-12-20

The first version for vvvv gamma 8.0 (net10.0); it no longer loads in 7.x. 27 new nodes (111), the
node review with its two link-breaking changes (B1 `NearestPoints`, B2 `ShortestPath` From/To
`Coordinate`), `RobustnessTests` and the two answers it changed (`MinimumBoundingCircle`,
`ConcaveHull`), and every help patch rewritten with one introduction. The release notes in the
nuspec name all of it.

**The number.** Asked whether this should be `0.1.0`, the maintainer chose `0.0.11-alpha`
(2026-12-20). The case for `0.1.0-alpha` was the breaking changes and VL.Globe's precedent; a bare
`0.1.0` was advised against (a stable version ahead of the family, two checks still open). The
family's numbers have not been in step since VL.Mapsui `0.0.5-alpha`; every package still carries
`-alpha`.

Gate green from a clean build on branch `release/0.0.11-alpha`: 995 tests, `Test-VLPackage`,
`Test-VLPatch` (111 of 111 on F1), `pack -NoBuild`, 32 of 32 patches compiled against the nupkg,
`Test-Install` from `dist\feed`, `Test-Patches` (65 + 3 negatives). The nupkg opened: version,
the new notes, two dependencies, 32 help patches with the world example's `Assets`, nothing local.
`Test-VLPackage` failed 18 patches saved by vvvv 8 (no `Version` on the dependency, as
Normalize already accepts); the check was fixed and negative-tested (a pinned version and a
missing dependency still fail). **The reference pictures were gone**: untracking them in PR #26
deleted the local copies on the next pull. Retaken with `-Update` (35 from 32 patches, no help
patch changed since the afternoon's full comparison) and looked at (the world map named at every
country's centre, the shortest path, the triangles); one patch compared again: 0.00 %. **Not done
by hand:** F1 on the new nodes, the world example under a real mouse.

Merged as PR #29 (`d8fd2d4`), tagged `v0.0.11-alpha`, uploaded in the browser by the maintainer
the same evening. `Test-Install -FromNuGetOrg -Version 0.0.11-alpha` green at the first try
(signed, dependencies from nuget.org, every shipped help patch compiles). GitHub release made with
`gh`. Working version `0.0.12-alpha`.

## Updating a vvvv that already has the previous version

`nuget install VL.NetTopologySuite -pre` again, in vvvv's command line; the nugets folder then
holds both versions and vvvv uses the newest. **Within 30 minutes of a publish this can silently
do nothing** (measured 2026-10-17): NuGet caches each package's version list in
`%LOCALAPPDATA%\NuGet\v3-cache` for 30 minutes, and a list fetched before the publish says the
old version is the latest, so the install reports it as already present and the Dependencies menu
keeps showing the old number. Either wait out the 30 minutes, pass `-version <new>`, or delete
that folder's `list_vl.nettopologysuite_index.dat` - it is only a cache.

## After the first release

**How the first one went (2026-09-26).** Browser upload, way A: the Verify page showed every nuspec
field and the README preview; Submit; the package page said "not been published yet ... validation
and indexing may take up to an hour"; the registration and flat-container endpoints answered 404
for about ten minutes, then the confirmation email arrived and both answered 200. Nothing needed a
retry. The install-back check above ran within the hour.

- Tell the sibling repositories: VL.Mapsui's nuspec already declares `VL.NetTopologySuite
  0.0.1-alpha`, and from 2026-09-26 that resolves from nuget.org; VL.Overworld's documents still
  reach this package through `--package-repositories` and can now declare it like any other
  package.
- The ROADMAP's open design question — reference-then-value rebuild detection in `SpatialIndex` and
  `Network` — changes a documented contract and is better decided *before* a release that people
  build on, or explicitly deferred to `0.2`.
- `VL.GIS 0.2.0-alpha` overlaps this package by roughly 40 nodes. What becomes of it is a separate
  decision, after this package is stable and proven — see the ROADMAP's last section.
