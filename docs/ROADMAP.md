# Roadmap

What is here, what is next, what is deliberately absent, and what will never arrive.

The rule throughout: **an item moves from "later" to "next" when something actually needs it**, not
because NetTopologySuite has the method. Most entries below are one `public static` method and a doc
comment; the work is deciding whether they earn a node, not writing them.

---

## Where it stands — end of 2026-12-12 (read this first in a new session)

- **Published:** `0.0.10-alpha` on nuget.org (2026-11-18).
- **Working version:** `0.0.11-alpha` on `main` at `af0b3f8`. It is unpublished, and the maintainer
  publishes.
  - It targets vvvv gamma 8.0 (net10.0); the family no longer releases for 7.x.
  - 103 public nodes, 30 help patches, 900 tests.
- **Waiting in `0.0.11-alpha`**, in merge order:
  1. vvvv 8.0.
  2. The node review (docs/REVIEW-NODES.md). It has **two link-breaking changes**: B1
     `Nearest Points` was renamed `NearestPoints`, and B2 `ShortestPath` From/To now take a
     `Coordinate`. VL.Overworld's Tutorial 1.4 must replace that node when it moves to `0.0.11`.
  3. The bridge: SKPath and Vector2 rings (PR #19).
  4. Spatial queries: `Nearest`, Query's `Predicate`, `Indices`, and the world example (PR #20).
  5. What only a GIS does (PR #21).
  6. `RobustnessTests` and its five fixes (PR #22). Two of them change behaviour on bad input:
     `MinimumBoundingCircle` on coincident points now gives radius 0, and `ConcaveHull` on NaN now
     gives an empty polygon.
  7. Self-sufficiency (PR #23).
  
  The release notes should name the two link-breaking changes. The process is in docs/RELEASE.md
  and the `vvvv-package-release` skill.
- **Not yet verified by hand:**
  - F1 in the GUI on the nodes added since the bridge.
  - The world example under a real mouse: the country names, and the hover.
  - The full picture suite was last run complete after PR #22. After that, only the changed
    pictures were recorded.
- **Next:** step 5 below, now a small batch of nodes (decided 2026-12-16: wrap, do not teach the raw
  path). Then
  release `0.0.11-alpha` when the maintainer chooses. Not yet built from step 3:
  `LargestEmptyCircle` and `LineSequencer`.
- **Each step has a design doc**, with the measurements, the maintainer's decisions and the node
  review:
  - DESIGN-BRIDGE
  - DESIGN-SPATIAL-QUERIES
  - DESIGN-GIS-OPERATIONS
  - DESIGN-SELF-SUFFICIENCY
- **How a step is done here:**
  1. Measure NTS in a throwaway xunit probe.
  2. Write the design doc and ask the maintainer the open decisions.
  3. Build the nodes and their tests. `RobustnessTests` covers new nodes by itself.
  4. Write the help with a scratchpad script over `tools/HelpPatchGen.ps1`.
  5. Run vvvvc and read the C#, then run Test-Patches.
  6. Take the pictures with `-Update` and look at them, then run Test-Install.
  7. Review against the vvvv-node-design skill.
  8. Commit by file name, and push only when asked.

## Position and direction — measured 2026-12-12

The maintainer asked how much of NetTopologySuite (the nuget package, 2.6.0) the 84 nodes cover,
then added two questions: what is worth a node at all, when VL can call NTS directly; and which of
these algorithms the community already has in other packages. This section is the answer and the
order that follows from it. It supersedes the tier 3 list further down.

### What this package is

**NetTopologySuite for vvvv: the geometry engine GIS software is built on, in VL's shape.** What it
gives a patch that VL's raw .NET nodes over NTS, and the other VL geometry packages, do not:

- **Double precision.** Map coordinates need it: Float32 is about a metre coarse on them (measured
  2026-11-08). Every other VL geometry package works in Float32 `Vector2` or `SKPath`.
- **Shapes as GIS data.** Holes, multi-part shapes and validity are explicit; an SRID says what the
  numbers are in; WKT and WKB here, GeoJSON in the sibling package.
- **Values that behave.** Coordinates are copied in and out, and no node throws, returns null or runs
  unbounded (the review of 2026-11-14). Raw NTS gives none of this.
- **A family around it.** VL.Mapsui draws it, VL.PROJ reprojects it, VL.Globe puts it on a globe.

**What it is not:** a general 2D toolkit for screen-space shapes. VL.Skia's paths and VL.PolyTools
already serve that, and well.

**The name still fits, and this is the condition.** In this community `VL.<Library>` is a way into
that library (VL.OpenCV, VL.Mapsui), and the name obliges the library's real capabilities (the
maintainer's rule, 2026-10-18). It holds while every node either calls NTS or is the glue that brings
VL's own data into NTS and back out. It would stop holding if the package grew algorithms of its own
until it became a general geometry kit; `ShortestPath` is the one such algorithm so far, and its scope
is written down in `NETWORK-SCOPE-PROPOSAL.md`. An earlier NTS wrapper, VL.Geo (mathrioshka,
0.0.10, 2021, 5,613 downloads), is unmaintained and uses another name.

### Coverage, four ways (84 nodes, measured before steps 1-4)

| denominator | covered | share | 2026-10-18 |
|---|---|---|---|
| NTS `Geometry` class, 65 public members | 42 | 65% | 31% of 64 |
| the same without 12 machinery members (`GetHashCode`, `Apply`, `Factory`, `UserData`, `GeometryChanged` …) | 42 + `Disjoint` by design | **81%** of 53 | |
| 24 user-facing capability areas | 18 touched, 14 complete | **67%** weighted (complete 1, partial ½) | 10 touched, 4 complete |
| the whole NTS assembly | 151 members referenced in our IL, 16 of 66 namespaces | ~5%, meaningless: half is machinery | |
| Shapely 2.2's public functions, 169, minus numpy helpers, plotting, enums, M and duplicates = 132 | 73 full, 11 partial | **55%** full, 64% with partial | |
| the same 132 minus what raw NTS serves well (15) and what we never want (10) = **107 worth a node** | 73 full, 11 partial | **68%** full, 79% with partial | |

Still missing from `Geometry`: `EqualsExact`, `EqualsTopologically`, `EqualsNormalized`, `Normalize`,
`Normalized`, `Dimension`, `BoundaryDimension`, `HasDimension`, `IsRectangle`, `PrecisionModel`.
Areas with nothing yet: GML/KML, precision, polygonize/line merge/dissolve, triangulation, coverage,
prepared geometry. Partial: inspection, buffer (no cap/join styles), spatial index (STRtree only),
shape generators.

How the 48 missing Shapely functions sort, and why:

| group | n | functions | why |
|---|---|---|---|
| raw NTS is awkward, and wanted | 9 | Voronoi, Delaunay, constrained Delaunay, offset curve, polygonize, split, affine matrix, set coordinates, prepare | builder classes (`new`, `SetSites`/`Add`, `Get…`), no NTS one-call, or state needed |
| raw NTS is awkward, wanted less | 14 | force 2D/3D, set precision, build area, node, max inscribed circle, minimum width, oriented envelope, orient, remove repeated points, snap, line merge, Hausdorff, Fréchet | the same, without a user yet |
| **raw NTS is fine** | 15 | coordinate dimension, dimensions, segments, normalize (`Normalized` is pure; `Normalize()` writes in place), minimum clearance (+ line), contains properly and relate pattern (`Relate(g, "T**FF*FF*")`), equals, equals exact, has Z, is CCW, is closed, is ring, skew | one pure member call; a help patch teaches the way in |
| never | 10 | coverage union ×2, disjoint-subset union ×2, `transform` with a function, polygonize_full's diagnostics, shared paths, equals identical, get precision | performance variants of `Union (Spread)`, or not VL-shaped |

### What the community already has (survey 2026-12-12)

Measured over the packages installed here, nuget.org's 335 `VL.*` ids, the vvvv forum and vvvv
beta 42. Forum counts are rough (Discourse search stems and matches anywhere) and only relative.

| need | already in | reach |
|---|---|---|
| polygon booleans, offset, cut by a line, tessellation into Stride meshes, contains point, winding | **VL.PolyTools** 1.4.3 (Clipper, LibTessDotNet, geometry3Sharp; its own Polygon record of `Spread<Vector2>` + holes) | 30,316 downloads; the busiest gamma geometry thread (2,478 views) |
| `SKPath` booleans (`Op`), stroke to outline (`GetFillPath`), contains, transform | VL.Skia, shipped with vvvv | everyone |
| Voronoi, Delaunay, convex hull, Douglas-Peucker, minimum circle and rectangle | VL.OpenCV, VL.Triangle, VL.2D.Voronoi (last 2022), VL.2D.Simplify, VL.SmallestCircle | 1,500-4,000 downloads each; Delaunay/Voronoi had ~50 threads each in beta, single digits in gamma |
| **spatial index, nearest neighbour at scale, many points in one area** | **nobody** (beta had QuadTree, NearestNeighbour) | asked repeatedly: "Are there any Spatial Data Structures suited for VL?" (2021, 1,325 views) |
| **concave hull, polygonize, line merge, largest inscribed circle, random points in a polygon, Hausdorff, snapping** | **nobody** (we have concave hull and random points) | |

**No package shares a type with NTS.** The community's shapes are Float32 `Spread<Vector2>`, rings as
`Spread<Spread<Vector2>>`, and `SKPath`. `Outlines` takes our geometry out to them; nothing brings
theirs in.

### When to wrap something another package already has

The maintainer's rule: a user should be able to finish the job inside this one package, so a node
that exists elsewhere is still wrapped when **any** of these holds. `ConvexHull`, `Simplify` and
`MinimumBoundingCircle` already passed it (OpenCV and VL.2D.Simplify have them too).

1. **It is one step of a map workflow**, and without it the user would leave `Geometry` for Float32
   `Vector2`, losing SRID, holes and precision, and come back.
2. **The other package's version loses what we keep**: double precision, holes, multi-part, validity.
3. **NTS already has it**, so the node is one call plus the copy.
4. **Our own family needs it**: VL.Globe, VL.Mapsui, the VL.Overworld course.

Not wrapped: `SKPath` booleans and Clipper's offset styles. Once the bridge below exists, a user brings
the shape in and uses our `Union` / `Buffer`.

### Next, in order

1. **The bridge.** Built 2026-12-12 (`FromSKPath`, `FromSKPath (Lines)`, `ToSKPath`,
   `Polygon (FromVector2)`; docs/DESIGN-BRIDGE.md).
   - Rings in: `Spread<Spread<Vector2>>` → `Polygon` / `MultiPolygon` with holes. Rings out is
     `Outlines`, which exists.
   - `SKPath` ↔ `Geometry`. No new dependency: the main assembly already compiles against
     `VL.Core.Skia`, and vvvv ships Skia. `GeometryFill` already makes a path from a geometry
     internally.
   - The hard half is `SKPath` → `Geometry`: flatten curves with a tolerance, find holes by the
     fill rule, flip y. It opens text outlines and SVG to every node here.
2. **Spatial queries**, the request nobody answers. Built 2026-12-12: `Nearest`, and Query's
   `Predicate`, which prepares the search area once per call, and `Indices` on both to name what was found (docs/DESIGN-SPATIAL-QUERIES.md). Example on real data: Natural Earth's world, under the mouse. Measured
   first: a prepared geometry costs 0.19 ms, so it needed no process node.
   - `Nearest` on `SpatialIndex`: STRtree has `NearestNeighbour`.
   - A prepared geometry as a process node for many points in one area, on `SpatialIndex`'s
     template.
3. **What only a GIS does.** Built 2026-12-12: `Polygonize`, `LineMerge`, `Split (Geometry)`,
   `MaximumInscribedCircle`, `Voronoi` (docs/DESIGN-GIS-OPERATIONS.md, measured on NTS first).
   Help: `HowTo Turn lines into areas`, `HowTo Divide an area among points`, and the world example
   names every country at its inscribed centre. Not yet: `LargestEmptyCircle`, `LineSequencer`.
   - `Polygonize`, `LineMerge` and `Split` for line networks (OSM streets, `Network`).
   - The largest inscribed circle, for label placement.
   - `Voronoi` clipped to a boundary (Thiessen polygons).
4. **Self-sufficiency** (the four rules above). Built 2026-12-12: `Triangulate`, `Delaunay`,
   `Transform (Matrix)`, `SetCoordinates`, `OffsetCurve` (docs/DESIGN-SELF-SUFFICIENCY.md). Help:
   `HowTo Fill an area with triangles` and `HowTo Move the vertices of a geometry`.
   - `Triangulate`: `PolygonTriangulator` is already used inside `RandomPoints`, and VL.Globe fills
     areas.
   - `Delaunay`, `Transform (Matrix)` (VL's `Matrix`, not six doubles), `SetCoordinates` (move
     each vertex: noise, animation), `OffsetCurve`.
5. **The "raw NTS is fine" members, wrapped** (the maintainer, 2026-12-16, replacing the planned
   help patch `HowTo Use NetTopologySuite's own nodes`). The raw path costs the user more than one
   member call: the document must reference the NetTopologySuite nuget itself, the raw category
   `NetTopologySuite.Geometries` is one letter from ours, and a raw node gives none of this package's
   guarantees (no throw, no null, copied coordinates, a tooltip, F1). The maintainer: we test them
   anyway, so the quality is ours. The useful ones become nodes: `Relate` with a pattern,
   `EqualsTopologically`, `EqualsExact`, `IsCCW` (and perhaps an orient), `IsClosed`, `IsRing`,
   `Normalize`, `MinimumClearance`, perhaps `HasZ` / `Dimension`; the low-level rest (coordinate
   dimension, segments) stays out until a user asks. Design in docs/DESIGN-GEOMETRY-MEMBERS.md.
   **Nodes built 2026-12-16** on `feature/geometry-members`: 12 nodes (115 in all), 994 tests;
   the maintainer chose `Equals`, a Success / Error Message pair for a bad pattern, Infinity for no
   clearance, and `Orient`. Help written the same day: two new HowTos, and cells added to Test how
   geometries relate, Inspect a geometry and Work with Z. The Explanation patch does not list them yet.

Each item is designed against the `vvvv-node-design` skill before any code. Its tests and help patch
follow the usual ladder.

---

## History: 0.0.7-alpha on nuget.org (2026-11-14), 0.0.8-alpha in the tree

**2026-11-12: the editor redesigned, and CRS steps 1 and 2.** All merged (PRs #3, #4 and #5,
and VL.PROJ's #2):
- **The redesign, after the maintainer moved a whole shape while adding a point.** Select first,
  then "+" handles; a Move mode; an action bar that says why an action is disabled; undo and redo;
  a status bar. A survey of 15 editors set the rules.
- **Box selection.** A left drag on empty space draws a box; panning moved to the right and middle
  button.
- **SetSRID**, and an SRID pin on GeometryEditor.
  - Lon/lat is drawn at its true proportions, in the window and in the Geometry IOBox.
  - CrsHints is a short EPSG table.
  - ICrsCatalog lets VL.PROJ name any code.
- **New help patches:** HowTo Say which CRS a geometry is in and HowTo Draw in longitude and latitude.
- **Next:**
  - Done 2026-11-14: the editor follow-ups (Rectangle and Circle drags, the hole check, Space+drag,
    the wrapping toolbar, one-shot Point) and the release of 0.0.7-alpha.
  - VL.PROJ 0.0.1-alpha, its first release, now that 0.0.7-alpha is on nuget.org.
  - Then tier 2.
  - The basemap in the window: built 2026-11-16 (IBasemap, registered by VL.Mapsui).

**2026-11-11: `GeometryEditor`, a geometry drawn by hand in a window of the editor.** The
maintainer asked first what a package may do to the editor itself. The answer was measured, and
it is in ARCHITECTURE, "GeometryEditor":
- A package may add a window, read the selection, and write into the document, all through
  public API.
- It may not make an IOBox editable for its own type, because those classes are internal.

The result:
- The node `GeometryEditor`: a WKT pin in, the geometry out.
- An `Application` in the HDE document: a "Geometry Editor" window on Ctrl+Shift+W. Its toolbar
  draws points, lines, polygons and holes. Several shapes make a MULTI geometry or a collection.
  It has Snap to grid.
- The window writes the drawing back into the node's pin with `SetPinValue`, so it is saved with
  the patch.

The maintainer saw the whole chain work in the GUI, including the saved `.vl`. Also: 72 new
tests, `HowTo Draw a geometry`, VL.Core 2025.7.4, and `VL.Core.Skia` as a compile-time reference.

**Next, by the maintainer's word the same day: coordinate systems** (done: VL.PROJ, 2026-11-11/12). The editor's grid is plain
numbers. It does not know a degree from a metre, and real data comes in a CRS. NetTopologySuite
carries only an SRID label (see "The factory, and why SRID is 0"). Reprojection was decided long
ago to live outside this package: see Never, "CRS transformation", and the focused `VL.ProjNet`
named there. Two steps:
1. Research the CRS landscape first: geographic vs projected, EPSG, datums, and the .NET libraries
   (ProjNet, the PROJ bindings).
2. A sibling repository for the transformation. Then the editor learns units, a lon/lat aspect,
   and perhaps a basemap through VL.Mapsui.

Small follow-ups for the editor. Done 2026-11-14 except the first, which needs the maintainer's hand:
- Confirm Ctrl+Z on a stroke, and box selection, in the GUI.
- The drawn shapes as tools: Rectangle R and Circle C, each a drag.
- Holes are checked when drawn: inside the shell, not over another hole.
- Panning on a touchpad: Space + left drag.
- Point places one point and returns to Select. A narrow window wraps the toolbar, and the key letters stay.

## Before that: 0.0.5-alpha on nuget.org, 0.0.6-alpha in the tree

**2026-11-08: `0.0.5-alpha` released** - browser upload by the maintainer, installed back from
nuget.org alone (signed, 16 of 16 patches compiled from that install). After the
maintainer's GUI pass over all 16 patches; the gate green from the feed and from an install. The
same day the maintainer rethought how nodes should be shaped: **VL's organisation, the map's
coordinates** - shapes by Position/Size/Anchor as in VL.Skia, `Vector2` in, `FromWKT` / `ToWKT`
instead of `Read WKT` / `Write WKT`. It comes before tier 2, in `0.0.6-alpha`; see "Before tier 2"
below and ARCHITECTURE, "Nodes in VL's shape, coordinates in the map's". All three pieces landed the
same day. **Then the drawn IOBox stopped hiding edits**: it kept re-fitting, so a wider rectangle
looked lower; the view is now sticky, with a dot grid and a size label (ARCHITECTURE, "The view:
sticky, with a grid and a size label"), seen working in vvvv.

**2026-11-07: tier 1 landed in the tree for `0.0.5-alpha`** - the 15 one-line `Geometry` nodes
listed under "What the name obliges", 150 tests, every node in a help patch with a High flag (five
patches extended below their existing layouts, `HowTo Wrap points in a hull` new for `ConvexHull`),
all six seen in the GUI computing the values their notes name. `Geometry` coverage 20 → 35 of 64
(55%); predicates 8 named of 9 plus `Relate`; overlays 4 of 4. Not published yet; tier 2 is next.

**2026-11-07, later: a Geometry draws itself in the editor.** `VL.NetTopologySuite.HDE.vl` registers
`GeometryViewer` and `PointViewer` with vvvv's viewer registry (the mechanism behind VL.Fuse's drawn
IOBoxes, measured in the install; ARCHITECTURE "Drawing without a renderer"), so a tooltip on a
Geometry pin or an IOBox of one shows it the way a GIS would: filled polygons with holes cut out,
stroked lines, point markers, a map pin for a lone point; a Feature shows its geometry with the
attribute table under it. `Outlines` (node 56, three outputs) came out of it. Seen in a probe:
polygon with hole, multipolygon, line, point, multipoint, mixed collection, lon/lat polygon, a
feature with two attributes. **Then every help patch got a column of drawn IOBoxes** (the
maintainer: now that the editor can draw, the patches should show what they talk about): the
overlays side by side, A and B in one picture for the predicates and the distance, the gap as a
line, the town and the path, the feature with its table, a three-item gallery on the front door. One thing the captures showed that the drawn boxes cannot fix: a readout of `Geometries`' or
`Outlines`' output prints `System.Collections.Generic.List`1[...]`, because an `IReadOnlyList` is
not a VL `Spread` to the editor's viewers, while `Query`'s result lists its items. Returning
`Spread<T>` from those nodes (VL.Core's own type) would give them the same list view - a small,
separate change, noted here rather than slipped in.

**2026-11-07, evening: attributes as a table, and every row shown.** The maintainer asked whether
the Dictionary was the right model for a feature's attributes and for a table-like way to enter
them ("添加起来很麻烦啊，不能像表格一样添加"). Surveyed and decided (ARCHITECTURE, "Attributes as a
table"): the model stays, `Attributes (Join)` reads two Spread IOBoxes as a table with CSV-style
type inference, `Attributes (Split)` is the inverse - nodes 57 and 58, nine tests, both in
`HowTo Attach attributes` with High flags and on the front door. Then the second complaint, "even
with four pairs the IOBox shows three": the editor's `DictionaryViewer` stops at the setting
`TooltipNumberOfItemsOfCollection` (default 3). `FeatureViewer` now lists every row itself, each
value cell through the editor's `AdaptiveViewer`. An `AttributesViewer` for a bare
`Dictionary<String, Object>` was registered and seen working - a package may register a viewer for
a CoreLib generic type, machine-wide - and the maintainer had it taken out the same evening: the
editor's grid (typed cells, a checkbox for a boolean) is the better viewer, and the first cut's
text-only cells were a step back. `Attributes (Split)` hands values out typed for the same reason.
Seen in the GUI on the Attach-attributes patch. **Both nodes removed the same night** - see the next
paragraph; the every-row Feature viewer stays, now a ForEach over the dictionary itself.

**2026-11-07, night: a feature is a container, not a data model - the day's feature work undone.**
The schema direction was built on branch `record-bridge` (the record IS the feature, through
`IVLObject` reflection; then `Geometry Field` choosing among several geometries; two help patches,
23 tests, all seen in vvvv), and then the maintainer, after reading NTS's own `Features` library
(a transport object: one geometry, a bag of labels, no schema, no stated rationale), decided to go
back to the start: data is the user's own record with as many geometries as the thing has;
a Feature is made at the door for one layer, by an operation the user writes on their record;
`Attributes (Join)` guessed types (`"true"` became `true`), `Attributes (Split)` was reachable by
patching - both removed from `main`; the branch stays unmerged as the record. ARCHITECTURE, "A
feature is a container, not a data model". `main` is back to `Feature`, `Split`, `GetAttribute`,
56 nodes, 151 tests. What moves on: the tutorial in VL.Overworld owes a chapter on keeping a
dataset as a record with its own `ToFeature` (one per layer, the maintainer's "数据怎么制作是数据怎么
制作的问题"); NTS's `Features` is at 2.2.0 while this package pins 2.1.0 - look at the diff before
`0.0.5-alpha`, a dependency bump is its own commit.

**2026-10-18, evening: `0.0.4-alpha` released** - the tooltip rewrite alone, one change per release,
and a fourth walk through the process at the maintainer's suggestion, for practice. Browser upload
by the maintainer; install-back from nuget.org alone green (the first run lost one patch to a
one-off Stride assembly-processor error in the export step, which did not reproduce - see
RELEASE.md). The tree is at `0.0.5-alpha`, which is where tier 1 of the coverage plan lands.

## Before that: 0.0.3-alpha on nuget.org, 0.0.4-alpha in the tree

**2026-10-18: `0.0.3-alpha` released** - `GetAttribute`, and the version VL.NetTopologySuite.GeoJSON
depends on, so that package can now publish its first. Browser upload by the maintainer, installed
back from nuget.org alone. The tree moved to `0.0.4-alpha`.

**2026-10-18, in the tree for `0.0.4-alpha`: tooltips.** Every public `///` rewritten to what a hover
can carry (one-line summary, a sentence or two of remarks, a line per pin); the rationale moved to
`//` comments. `NodeDocsTests` holds it — 104 findings before, none after; 134 tests. CLAUDE.md,
"Node documentation is a tooltip". `0.0.3-alpha` on nuget.org shows the old essays; `0.0.4-alpha` shows the short ones.

## Before that: 0.0.2-alpha on nuget.org, 0.0.3-alpha in the tree

**2026-10-17: `0.0.2-alpha` released** the same day the category rename was made - browser upload by
the maintainer, nuget.org validated it in about ten minutes, installed back from nuget.org alone.
The nodes are under `NetTopologySuite.*` for every new install; the tree is at `0.0.3-alpha`.

**2026-10-18, in the tree for `0.0.3-alpha`: `GetAttribute`**, the 40th node, in
`NetTopologySuite.Feature` — moved from VL.GeoJSON's `GetProperty` when that package became
VL.NetTopologySuite.GeoJSON and took a dependency on this one (ARCHITECTURE, "What the decision
costs"). 133 tests, negative-tested (drop the `Exists` guard and the missing-name test goes red);
High F1 flag in `HowTo Attach attributes to a geometry`. **VL.NetTopologySuite.GeoJSON cannot be
published before a VL.NetTopologySuite carrying this node is.**

## The day before: 0.0.1-alpha on nuget.org, 0.0.2-alpha in the tree

39 public nodes across `NetTopologySuite.Geometry`, `NetTopologySuite.Feature`, `NetTopologySuite.Operation`, `NetTopologySuite.IO`, `NetTopologySuite.Index` and
`NetTopologySuite.Network`. 126 tests. Fifteen help patches - the `Explanation` front door and fourteen `HowTo`s, ten of them written 2026-09-24 with `tools\HelpPatchGen.ps1` and every one seen in the GUI.

**2026-09-26: released.** `0.0.1-alpha` was published by the maintainer through nuget.org's browser
upload, installed back from nuget.org alone with both dependencies, its fifteen help patches
compiled from that install and `HowTo Find the shortest path` run in vvvv from it. The working
version is `0.0.2-alpha`. The paragraph below is the state the day before, kept as the record.

**2026-09-25: ready to release, and not released.** The node surface has not moved since
2026-08-28. The maintainer reviewed every help patch by hand in vvvv (2026-09-24/25, eleven adjusted
and committed), every node opens its patch on F1, and `tools\Test-Install.ps1` passed for the first
time: the packed package installs from `dist\feed` with both dependencies and every shipped help
patch compiles from the installed copy. The version is **`0.0.1-alpha`, a prerelease, in step
with VL.Mapsui and the rest of the family** (the maintainer's decision, 2026-09-25 — the earlier
`0.1.0-alpha` idea is withdrawn). What remains is in [RELEASE.md](RELEASE.md): three decisions that
are the maintainer's (who pushes, the description's first line, `<readme>`), then the maintainer
pushes.

**2026-08-28: the network was PROMOTED to `NetTopologySuite.Network`** — `Network` (was `BuildNetwork`) and
`ShortestPath`, with one new pin, `Max Snap Distance` — by the Network Package Scope Proposal
([NETWORK-SCOPE-PROPOSAL.md](NETWORK-SCOPE-PROPOSAL.md)), the review the paragraph below demanded.
`Nearest Node` stays unbuilt: both consumers managed without it, and it is the first candidate when
one cannot. The history, kept because the reasoning still governs what may be added:

**2026-08-23: an EXPERIMENTAL network — `BuildNetwork` and `ShortestPath` — under
`NetTopologySuite.Experimental.Network`, and deliberately not under `NetTopologySuite.Network`.** Built for VL.Overworld's
Tutorial 13 (*close does not mean reachable*). The distinction from `NetTopologySuite.Index` is the reason for the
category name: NTS owns STRtree, so `SpatialIndex` exposes NetTopologySuite; NTS ships **no**
shortest-path capability (its `PlanarGraph` is a framework for algorithm authors), so this is an
algorithm of ours, and an algorithm of ours in a package named after a library is a scope question
that a chapter alone does not settle. **Promotion to a permanent public surface waits for evidence**:
the chapter working, the abstraction that emerged from it, and at least two further genuine consumers
wanting the same model — then a separate Network Package Scope Proposal (location, identity, types,
surface, non-scope, relationship to NTS, whether our algorithms belong in this package at all).

Its scope is one sentence, and is asserted by the tests: *an undirected spatial network built from
EXPLICITLY connected LineStrings in a local Cartesian space, with geometric length as cost and
Dijkstra as the path algorithm.* Connectivity is exact shared endpoints — no tolerance, no automatic
noding, a crossing is not a junction, an interior vertex is shape not a node. From/To are Points
snapped to the nearest node with the snap distances exposed. **A maximum snap distance was the first
thing a consumer wanted (VL.Overworld `Prompt Grow a town`, 2026-08-28: with unbounded snapping a connected
network can never answer `Found = false`, so the chapter seeded two components instead) — and the scope
proposal added it the same day: `Max Snap Distance`, default infinity, refusal still reported.** `Found = false` is a first-class
result. The path keeps each edge's original geometry. Same rebuild contract as `SpatialIndex`
(shared `InputSets`): closing a bridge is a new collection and one honest rebuild.

**Explicitly out of scope, and this is not a promise of a routing library:** one-way edges, turn
restrictions or penalties, speeds, travel time, custom costs, road classes; A*, heuristics,
k-shortest paths, isochrones, contraction hierarchies; nearest-point-on-edge snapping, edge
splitting, tolerance snapping, map matching; automatic noding, topology repair, fuzzy endpoints; OSM
import and OSM semantics (`layer`, `level`, access); Z-aware connectivity; a generic graph framework
or mutable graph API; geodesic weights or CRS transformation.

**Seen in the GUI the same evening** through Tutorial 13: 200 m straight against 800 m by the streets,
`Found` False and the path gone when the bridge closes, `Networks Built` 1 → 2 → 3, snap distance 0
on a corner. The four pieces of evidence the scope review asked for — the chapter, the abstraction
that emerged, the API that now looks useful, two plausible consumers — are in
[NETWORK-SCOPE-EVIDENCE.md](NETWORK-SCOPE-EVIDENCE.md). It is evidence, not a decision.

**2026-08-23: `NetTopologySuite.Index` arrived — and with it the package's first `[ProcessNode]`.** `SpatialIndex`
builds an `STRtree` over a spread of geometries, once, and `Query` asks it for the geometries whose
*bounds* intersect a search geometry's bounds. Two nodes, by decision: STRtree only (Quadtree's
incremental-insert lifecycle is a different model and waits for a use case), no `Envelope` on any
pin (the search geometry's own extent is used), no nearest-neighbour / node-capacity / remove until
a chapter needs one. The output is named **Candidates**, not Results, because that is what
`STRtree.Query` returns — NTS documents it as *"items whose bounds intersect the given envelope"* —
and the course chapter it exists for teaches exactly that gap.

The lifecycle contract, decided before a line was written and pinned by 16 tests: **rebuild when
the set of geometry references changes** (count, or any position holding a different object) —
never when only the spread wrapper is new, and never by structural comparison. Mutating an indexed
geometry in place is unsupported and undetectable, and unreachable through this package's own nodes
(they copy on the way in). `Build()` is called explicitly, so `Indexes Built` means what it says.
Reasoning in [ARCHITECTURE.md](ARCHITECTURE.md#spatialindex--query--the-first-process-node).
**Resolves under `vvvvc`** (probe compiled from VL.Overworld's harness, 2026-08-23): the generated C#
constructs `new SpatialIndexNode()` once, in `Create`, and calls only `Update` per frame — which is
the whole point of a process node, now visible in the output; and a `Spread<Point>` fed the
`IEnumerable<Geometry?>` input without a conversion node, so covariance holds across the VL import.
**Seen in the GUI the same evening**, through VL.Overworld's Tutorial 11 — 100,000 points, a mouse-driven
query polygon, `Indexes Built` **holding at 1** while the mouse moved (the lifecycle contract, observed
live), `Candidates` ≥ `Accepted`, and the indexed and brute-force `Accepted` counts equal. Category
`NetTopologySuite.Index` appears with both nodes. 8 fps with the brute-force loop alongside; the drawing of 100k
points is not the cost.

**2026-08-22: `Nearest Points` arrived**, by exactly the rule at the top of this file: the course's
distance chapter needed to *draw* the shortest line between two geometries, not merely number it.
`DistanceOp.NearestPoints`, coordinates copied on the way out, empty-or-missing in → nothing out.
Seen in the GUI 2026-09-24 in `HowTo Measure distance`.

**2026-08-22: `NetTopologySuite.Feature` arrived** — `Feature` and `Split`, moved from VL.Mapsui with their
tests, plus the `NetTopologySuite.Features 2.1.0` dependency. The reasoning and the field-wide
evidence are in [ARCHITECTURE.md](ARCHITECTURE.md#where-a-feature-lives). Seen in the GUI on
2026-08-23 through VL.Overworld's Tutorial 08, and on 2026-09-24 in `HowTo Attach attributes to a
geometry`.

**The two MVP paths are implemented and covered by tests:**

```text
Coordinates → LinearRing → Polygon → Buffer → Geometry     ✅ tested
WKT → Read WKT → Geometry                                  ✅ tested
```

Both produce a native `NetTopologySuite.Geometries.Geometry`, asserted as such.

### Verified in the GUI — 2026-08-14, vvvv gamma 7.4

The blocking gap is closed. `NTS` appears in the NodeBrowser with exactly three sub-categories
(**Geometry**, **IO**, **Operation**), all four help patches open with no unresolved node, and they
compute correct values — `POINT (139.7671 35.6812)`, a unit square of area 1.00 with an empty
validity reason, and a 0.25 buffer taking area 1.00 → 2.20 and intersecting back to 1.00.

Also settled, each of which had been listed as unknown:

- `[Name(...)]` on a **method** *is* honoured, and `[Pin(Name = ...)]` on a **parameter** is too.
- Fluent operations *do* get an `Output` pin; non-fluent get `Result`.
- **`LastCategoryFullName` in a `.vl` is only a hint** — negative-tested by setting it to
  `NTS.Wrong`, after which every node still resolved. A compile therefore proves a node exists and
  says nothing about its category. That distinction is now recorded in
  the verification ladder (docs/GUIDE.md).

One bug it caught: `Segments` had a `Float64` IOBox against an `int` pin, which `vvvvc` rejects with
`Float64 is no Integer32!`. Fixed.

---

## What the name obliges — coverage, measured 2026-10-18

> **Re-measured 2026-12-12** with 84 nodes, in four ways and against the community's packages:
> see "Position and direction" at the top. The tables below are the 2026-10-18 state, with the
> area table updated as tiers 1 and 2 landed.

The maintainer asked how much of NetTopologySuite the 39 nodes cover, because a package that takes
the library's name owes its users the library's real capabilities. Measured by reflection over
NetTopologySuite 2.6.0 (`deps\NetTopologySuite.2.6.0`):

| denominator | size | ours | share |
|---|---|---|---|
| public types / public methods, whole assembly | 538 / 2,318 in 66 namespaces | ~30 members called | ~1% — and meaningless: more than half is machinery (`GeometriesGraph` 182 methods, `Mathematics` 106, `Noding` 77, `EdgeGraph`, `Planargraph`, `RTools_NTS`) no patch would ever touch |
| the `Geometry` class — the surface a user meets first | 40 methods + 24 properties = 64 | 20 (Buffer, Contains, Difference, Distance, Intersection, Intersects, Union, Within, GetGeometryN, ToText; Area, Centroid, Coordinates, EnvelopeInternal, GeometryType, IsEmpty, IsValid, Length, NumGeometries, SRID) | **31%** |
| user-facing capability areas (the namespaces a patch author would look for, grouped) | 24 | 10 touched, 4 complete | **42% touched** |

The 24 areas and their state:

| area | state |
|---|---|
| geometry creation (Point … GeometryCollection) | ✅ complete |
| geometry inspection | ◐ most, since tier 1 (2026-11-07): `Envelope`, `InteriorPoint`, `Boundary`, `IsSimple`, `NumPoints` |
| predicates (`Operation.Predicate` / `Relate`) | ✅ 8 named of 9 plus `Relate`, since tier 1; `Disjoint` deliberately absent |
| overlay (`Operation.Overlay` / `OverlayNG`) | ✅ 4 of 4, since tier 1 |
| distance, nearest points | ✅ |
| buffer | ◐ the basic form; no end-cap / join parameters |
| validity (`Operation.Valid`) | ✅ verdict, reason, location; `MakeValid` repairs (2026-11-14) |
| WKT (`IO`) | ✅ |
| spatial index (`Index.*`) | ◐ STRtree of four |
| features (separate package) | ✅ |
| convex / concave hull, minimum bounding circle (`Algorithm`, `Algorithm.Hull`, `Algorithm.Construct`) | ✅ `ConvexHull` (tier 1), `ConcaveHull`, `MinimumBoundingCircle` (2026-11-14) |
| affine transformation (`Geometries.Utilities`) | ✅ 2026-11-14 (`Translate`, `Rotate`, `Scale`) |
| simplification (`Simplify`) | ✅ 2026-11-14 (`Simplify`, topology-preserving or Douglas-Peucker) |
| WKB (`IO`) | ✅ 2026-11-14 (`FromWKB`, `ToWKB`, `(Hex)` versions) |
| GML / KML (`IO.GML2`, `IO.KML`) | ❌ |
| linear referencing (`LinearReferencing`) | ✅ 2026-11-14 (`Interpolate`, `Substring`, `Locate`) |
| union of many (`Operation.Union`) | ✅ 2026-11-14 (`Union (Spread)`) |
| precision (`Precision`) | ❌ |
| polygonize / line merge / dissolve | ❌ |
| triangulation (`Triangulate.*`) | ✅ Triangulate, Delaunay (2026-12-12) |
| densify (`Densify`) | ✅ 2026-11-14 (`Densify`) |
| coverage (`Coverage`) | ❌ |
| shape generators (`Shape.*`) | ◐ the shape nodes (0.0.6), `RandomPoints` with a seed (2026-11-14) |
| prepared geometry (`Geometries.Prepared`) | ❌ |

**What the name means in this community:** `VL.OpenCV`, `VL.Skia`, `VL.Mapsui` are each a way *into*
their library, not the whole of it, and ARCHITECTURE's "what stays raw" still holds — the node
browser is not an API dump. But a user who installs a geometry package carries a mental list of what
a geometry library does, and that list comes from Shapely and PostGIS, not from NTS's namespace
tree. Against that list the gaps are basic, not marginal: six predicates, the fourth overlay, union
of many, convex hull, simplify, WKB, translate/rotate/scale, a point at a fraction along a line,
repairing an invalid geometry. So the plan below is ordered by *what a geometry user expects*, not by
NTS's directory.

### Tier 1 — the rest of `Geometry`'s own surface, one line each (15 nodes) — **done 2026-11-07**

`Touches`, `Crosses`, `Overlaps`, `Covers`, `CoveredBy`, `SymmetricDifference`, `ConvexHull`,
`Envelope` (as a geometry), `InteriorPoint`, `IsSimple`, `IsWithinDistance`, `Reverse`, `Relate`
(the DE-9IM string), `Boundary`, `NumPoints`. Takes the `Geometry` share from 31% to about 55%.
`Disjoint` stays out: it is `Intersects` + `Not`, and the rule in "Adding a node" holds.

### Before tier 2: nodes in VL's shape, coordinates in the map's — decided 2026-11-08, for `0.0.6-alpha`

The maintainer's rethink, written up with its measurements in
[ARCHITECTURE](ARCHITECTURE.md#nodes-in-vls-shape-coordinates-in-the-maps): the nodes so far ask
the user to think in NTS's terms (four coordinates for a box, `Read WKT` for "a geometry from
WKT"). The organisation is learned from VL.Skia; the coordinates stay the map's (y north). This
comes before tier 2, because every tier-2 node would otherwise be designed the old way. Three
pieces, one commit each:

| | | breaks anything? |
|---|---|---|
| **Shapes** | `Rectangle` (Position, Size, Anchor), `Rectangle (Join Points)`, `Circle`, `Ellipse`, `RegularPolygon`, `Arc`, `Sector`, over NTS's `GeometricShapeFactory`. `Anchor` is VL's `RectangleAnchor`, read on a map: `TopLeft` = north-west. Angles in cycles. A help patch `HowTo Make a shape`, drawn | no, new nodes. **Done 2026-11-08**: 29 tests (the TopLeft one negative-tested), every node High-flagged, all seven seen drawn in vvvv |
| **`Vector2`** | `Coordinate (FromVector2)`, not `Vector2` pins on every node: Float32 is a metre coarse on map coordinates (measured), and the maintainer chose `Coordinate` everywhere. **Done 2026-11-08**, in `HowTo Create a point`; `ToVector2` built and dropped the same day (the one lossy node, and `Outlines` already feeds Skia) | no, new nodes |
| **WKT names** | **Done 2026-11-08.** `Read WKT` → `FromWKT`, `Write WKT` → `ToWKT`, no alias; a patch still naming `Read WKT` fails with `Not found: Read WKT` (negative-tested), and the 16 patches here changed in the same commit, layout untouched. Every patch that uses them changes in the same commit: 16 help patches here, then VL.Overworld and VL.Mapsui's help in their repositories; VL.NetTopologySuite.GeoJSON follows with `FromGeoJSON` / `ToGeoJSON` | **yes**, said in the release notes |

Later in the same spirit: `Star` (`SineStarFactory`), `RoundRectangle`, square and hexagon grids.
Tier 2 is then designed by the test at the end of that ARCHITECTURE section (what does the user
want, from what; how does VL describe it; north is up).

### Tier 2 — the common operations that live in their own namespaces (~14 nodes)

`Union (Spread)` (`UnaryUnionOp` / `CascadedPolygonUnion`), `Simplify` (Douglas-Peucker) and
`Simplify (Topology Preserving)`, `Read WKB` / `Write WKB` (with the hex form PostGIS uses),
`Translate` / `Rotate` / `Scale` (`AffineTransformation` — the most vvvv-shaped thing NTS has),
`Interpolate` / `Project` / `Substring` (`LinearReferencing`: a point at a fraction along a line,
the fraction of the nearest point, a piece of a line — animation along paths), `Densify`,
`MakeValid` (`GeometryFixer`), `MinimumBoundingCircle`, `ConcaveHull`, `RandomPoints` (in a polygon).
Fills 8 of the 14 empty areas.

**First batch done 2026-11-14:** `Simplify` (one node with a Preserve Topology switch, on by
default, as Shapely has it, rather than two), `Union (Spread)`, `Translate`, `Rotate` (cycles,
counter-clockwise), `Scale`; Rotate and Scale work around the bounding box's middle when Center is
unconnected (Shapely's default; PostGIS's (0, 0) swings a map shape far away). Help: `HowTo Simplify
a geometry` (renamed `HowTo Simplify and densify a geometry` when Densify joined it), `HowTo Move, turn and resize a geometry`, and a Union (Spread) cell in `HowTo Combine
two geometries`. **Next batch:** WKB, named **`FromWKB` / `ToWKB`** under the 2026-11-08 naming rule
(not `Read WKB` / `Write WKB` as written above), then linear referencing.

**Second batch done 2026-11-14:** `FromWKB` (takes `IEnumerable<Byte>`, as CoreLib's `FromBytes`
does) and `ToWKB` (outputs a byte array, as `ToBytes`), plus `FromWKB (Hex)` / `ToWKB (Hex)` for the
text PostGIS prints, as CoreLib has `ToBytes (Base64)`. EWKB's SRID is read and wins over the
Factory's; `Include SRID` writes it; `Include Z` as on `ToWKT`. Hex is parsed here, because NTS's
`HexToBytes` drops an odd last digit silently. Help: `HowTo Read and write WKB`.

**Third batch done 2026-11-14:** linear referencing - `Interpolate` (the point at a place),
`Substring` (the piece between two places) and `Locate` (the place of the nearest point; PostGIS's
name, because "Project" means a map projection in a family with VL.PROJ). A place is a fraction
from 0 to 1, as PostGIS and every LFO give it, clamped; the maintainer chose to try fractions
first, and a `Normalized` switch can be added later without breaking a patch. A polygon is walked
round its outline. Help: `HowTo Walk along a line`, three cells driven by LFOs. 

**Fourth batch done 2026-11-14, closing tier 2:** `Densify` (0 changes nothing; at most 100,000
new vertices), `MakeValid` (NTS's `GeometryFixer`, but a valid input comes back unchanged: the
fixer reverses the ring of an already-valid polygon, measured), `ConcaveHull` (Ratio 0.3 by
default, 1 is the convex hull), `MinimumBoundingCircle` (with Center and Radius, the circle as
the Circle node makes it), `RandomPoints` (written here with a Seed, as PostGIS's
`ST_GeneratePoints`: NTS's builder has none, so its points would jump every frame), and
`Vertices` (every vertex once as a MultiPoint, Shapely's `extract_unique_points`), asked for by
the maintainer to make Densify visible. Help: `HowTo Fix an invalid geometry`, `HowTo Scatter
points in an area`, Densify in `HowTo Simplify and densify a geometry` (renamed from `HowTo
Simplify a geometry`), ConcaveHull and MinimumBoundingCircle in `HowTo Wrap points in a hull`;
the maintainer arranged all four. **Next:** tier 3, each when something asks for it.

### Tier 3 — stateful or advanced

> **Reordered 2026-12-12** by "Position and direction" at the top: the bridge to VL's own shapes
> first, then spatial queries, then what only a GIS does. The list below is kept as written.

`PreparedGeometry` (a process node, on `SpatialIndex`'s template), `Quadtree` / `KdTree`,
`Polygonize`, `LineMerge`, `Delaunay` / `Voronoi`, `Coverage`, `GeometryPrecisionReducer`,
3D distance, Hausdorff distance. Each when something asks, as the rule at the top says.

**Never:** the machinery — `Noding`, `GeometriesGraph`, `EdgeGraph`, `Planargraph`, `Mathematics`,
`RTools_NTS.Util`. See "Never" below.

Tiers 1 and 2 are about 30 nodes, most of them one call plus the coordinate copy plus a help patch.
One tier per commit, every node with tests and an F1 flag, and the help patches extended rather than
multiplied where a node joins an existing topic (the predicates belong in `HowTo Test how geometries
relate`, the fourth overlay in `HowTo Combine two geometries`).

---

## Next

In order, and each small. **The coverage tiers above come first from 2026-10-18 on**; the
rows below that they subsume say so.

**Done 2026-08-14: the help-patch layouts.** All four were re-laid-out and each checked in the GUI.
The rule that fixed them: **a Pad's `Comment` renders as a label to the right of the box, so an
IOBox occupies far more width than its `Bounds` says** — every label collision came from ignoring
that. Every Pad now has its own row or ~200px of clear space to its right.

From here **the checked-in `.vl` is the source of truth and must not be regenerated**, because that
would discard the layout. Edit `Bounds` in place, anchored on a match asserted to occur exactly
once, and re-run the overlap check.

| | |
|---|---|
| **Release `0.0.1-alpha` — done 2026-09-26** | Browser upload by the maintainer; installed back from nuget.org, 15 help patches compile from it, one run in vvvv. Working version `0.0.2-alpha`. Next release: Trusted Publishing from GitHub Actions, written once for the family ([RELEASE.md](RELEASE.md)). |
| **`Explanation Overview of available nodes.vl` — done 2026-09-24, seen in the GUI** | One per library, the front door — 57 of vvvv's own packs have one. Help is the teaching surface: VL.Skia ships 4 C# nodes and 98 help patches, and in libraries people learn from help runs 16–24% of node count. Four patches against 32 nodes is 12%, so this is under-served rather than done. |
| **The remaining help patches — done 2026-09-24: ten `HowTo`s, one per node group, every category covered, all seen in the GUI** | `HowTo Create a linestring`, `HowTo Inspect a geometry`, `HowTo Intersect two geometries`, `HowTo Test how geometries relate`. Append each to the right `Topic` in `Help.xml` — **do not number the files.** They were numbered `01 03 04 06` at first, and because only four of the eight existed, every gap read as a broken install. `Help.xml` is the only place ordering lives. |
| **The cross-package example** | `Coordinates → Polygon → Buffer → Geometry → VL.Mapsui Feature → Map`, living **outside** both repositories. A patch needing two packages cannot ship inside one whose dependencies do not guarantee the other. Precedent: `vvvv-gis\examples\Example Map with data on it.vl`. |
| **Rebuild detection in `SpatialIndex` / `Network`: reference, then value** | Measured 2026-09-24 in the shortest-path help patch: `Read WKT` makes new objects every frame, so `Read WKT → Geometries → Network` rebuilt every frame (1819 in thirty seconds) while `Read WKT ×6 → Cons → Network` stayed at 1 only because VL's collection builder keeps `Equals` items and NTS compares geometry by value. The reference-only contract in ARCHITECTURE is therefore already value-equality whenever `Cons` is upstream, and a trap whenever it is not. Candidate: keep the reference check first (free), and when references differ fall back to element-wise `EqualsExact` before rebuilding — always cheaper than the rebuild it avoids, and it makes the help patch's `Cache` region a performance choice instead of a requirement. **Done 2026-12-12** (REVIEW-NODES B3): every ordinate and the SRID, not `EqualsExact`, which ignores Z. |
| **The remaining predicates** — tier 1, **done 2026-11-07** | `Touches`, `Crosses`, `Overlaps`, `Covers`, `CoveredBy`. One line each, left out only to keep the first surface small. `Disjoint` stays out permanently — it is `Intersects` plus `Not`. |
| **`SymmetricDifference`** — tier 1, **done 2026-11-07** | The fourth overlay operation, omitted because it is the least used of the four. |

---

## Later

Ordered by how likely something is to need them. Since 2026-10-18 the coverage tiers above give the
order; these rows keep the reasoning for each item.

**`ViewFrame` out of the runtime library** (the maintainer's pre-release review, 2026-11-08: keep it
for `0.0.6-alpha`, move it later). It is arithmetic for the editor's Geometry IOBox only, yet ships
in `VL.NetTopologySuite.dll` as a node with `Smell(Hidden)` in the hidden category
`NetTopologySuite.Viewer`. The mechanism is VL's own (VL.Core and VL.Skia use smells), the
placement is the unusual part. Options: a small editor-only assembly the HDE document references,
or the logic as patch inside the HDE document (which `vvvvc` cannot compile, so it would lose its 19
tests). Not a node change for users either way.

**Help patch layout, the rest of the list** (2026-11-08, deferred by the maintainer: "剩下的问题都不大，
今后有时间再看"). The rule is in CLAUDE.md: the featured nodes spread evenly, each with its own inputs,
drawing and note around it, no shared helper wired into all. Done: `HowTo Make a shape`, `HowTo Inspect
a geometry`. Candidates found by counting outputs linked to three or more nodes - a count, not a
verdict, so look at each in vvvv first: `Read and write WKT` (`FromWKT` to 6), `Group geometries`
(`GeometryCollection` to 6), `Create a linestring` (`LineString` to 4), `Buffer a geometry`, `Work
with Z`, `Wrap points in a hull`. Open question for the maintainer: whether A and B shared by many
operations (`Test how geometries relate`, `Combine two geometries`, `Measure distance`) is the same
problem or the subject of those patches. Move positions only; the values, wiring and notes are the
maintainer's.

| | |
|---|---|
| **WKB** | **Done 2026-11-14** as `FromWKB` / `ToWKB` and their `(Hex)` versions (tier 2). |
| **`ConvexHull`, `Simplify`** | Douglas-Peucker and topology-preserving simplification. Both common enough to expect; both waiting on a use case that says which tolerance semantics matter. |
| **M ordinates** | `CoordinateM`, `CoordinateZM`, and telling `Write WKT` to emit them. **Measured working** — M survives the default factory intact — so this is a scope decision, not a limitation. XY is stable first, then XYZ, then M. |
| **Validation detail** | `IsValid` already reports a reason and a location. NTS also offers `IsValidOp` with self-touching-ring tolerance, and `GeometryFixer` for repairing invalid geometry. `GeometryFixer` in particular would be useful and needs thought about whether silently repairing geometry is a thing a node should do. |
| **Precision tools** | Fixed-precision models, `GeometryPrecisionReducer`. `GeometryFactory` is already the way in — a `PrecisionModel` built through raw .NET nodes plugs straight into the same pin. A dedicated node waits for someone hitting a robustness problem. |
| **Prepared geometry** | `PreparedGeometryFactory` makes repeated predicates against one fixed geometry much faster, which is exactly the shape of a VL patch testing many points against one polygon every frame. **This one needs `[ProcessNode]`**, not a static method: it holds a prepared index that must be built once and rebuilt only when the geometry changes. Written as a static method it would rebuild the index sixty times a second, which is the same class of mistake as rule 8 in [RULES.md](RULES.md). |
| **Spatial indexing — `Quadtree`** | `STRtree` arrived 2026-08-23 as `NetTopologySuite.Index` (see Now). `Quadtree` deliberately did not: it exists for incremental insertion into a mutable index, which is a different lifecycle from "build once, query many", and no chapter, prompt or user has asked for it. Not to be added because it is on the same NTS page. |
| **Linear referencing** | `LengthIndexedLine` and friends. Useful for animating along a path, which is a plausible vvvv thing to want. |
| **Triangulation** | Delaunay and Voronoi. Attractive for visual work, and the point where "is this geometry or is this rendering?" needs answering — the output is geometry, so probably here. |

---

## Never

Recorded as *never* so it stops being re-proposed. The reasoning is in
[ARCHITECTURE.md](ARCHITECTURE.md#what-this-will-never-contain).

| | |
|---|---|
| **Rendering, styling, layers, maps** | A different question. `VL.Mapsui` answers it, and this package must not know that maps exist. |
| **CRS transformation** | VL.PROJ's job (`D:\2026_Projects\vl-proj`, PROJ through SharpProj, since 2026-11-11; ProjNet was measured 177 m off). No node here will ever imply that setting an SRID reprojects anything — because it does not. |
| **GeoJSON** | Lives in a separate NuGet package, brings a feature model that is not this package's business, and deserves its own focused package. Taking it on is the first step towards becoming a generic geospatial file-format package. |
| **A `Feature` model of our own** | No `VLFeature`, ever. The cross-package need appeared and was answered on 2026-08-22 by wrapping `NetTopologySuite.Features.Feature` — the NTS team's neutral model — as `NetTopologySuite.Feature`. Wrapping theirs is what keeps us from inventing ours. |
| **Generalised GIS abstractions** | `IGISGeometry`, `IGeoObject`, `SpatialEntity`, `GISContext`, `GISDocument`. No current problem requires any of them. |
| **File formats** | Shapefile, GeoPackage, GeoParquet, GeoTIFF, STAC. Each is its own ecosystem and its own package. |
| **Mechanical coverage of NetTopologySuite** | Every class, method, constructor and overload as a node. That turns the node browser into an API dump. The rest of NTS stays reachable through VL's raw .NET nodes, which is a feature rather than a gap. |

---

## Not a roadmap item: what VL.GIS becomes

`VL.GIS 0.2.0-alpha` is on nuget.org and overlaps this package by roughly 40 nodes. Whether it is
later refactored onto this package, deprecated, turned into an umbrella, or left as a legacy
experiment is **a separate decision, to be taken after this package is stable and proven** — not
pre-solved here, and not a dependency in either direction.

This package carries no compatibility aliases and no migration infrastructure by design. See
[ARCHITECTURE.md](ARCHITECTURE.md#vvvv-gis-vlgis--a-reference-not-a-constraint).
