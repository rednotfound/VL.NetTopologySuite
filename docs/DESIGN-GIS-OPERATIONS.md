# Design: what only a GIS does - Polygonize, LineMerge, Split, the inscribed circle, Voronoi

Step 3 of ROADMAP's "Next, in order" (2026-12-12). The community survey
(docs/ROADMAP.md, "Position and direction") found no VL package that turns lines into areas, joins
line pieces, cuts a shape with a line, finds a label point or draws Thiessen polygons. This document
measures NTS 2.6 first, compares the reference libraries, and proposes nodes against the
`vvvv-node-design` skill. Status: **decided 2026-12-12**: D1 `Split (Geometry)` (the maintainer's choice, against the recommendation `Cut`: the name the GIS world uses), D2 Polygonize nodes its input, D3 Voronoi cells in the order of the points, D4 two HowTos and country labels in the world example. **Built the same day**, section 6.

## 1. What was measured first

A console probe against NetTopologySuite 2.6.0 (`scratchpad/probe-gis`, not kept), 2026-12-12:

| | |
|---|---|
| `Polygonizer` on four crossing lines (a `#` street grid), not split at the crossings | **0 polygons**. Polygonize needs lines that end where they meet |
| the same after `Union` of the lines (Union nodes them at every crossing) | 1 polygon (the middle block), 8 dangles |
| four segments of a closed block | 1 polygon |
| `LineMerger` on 5 pieces, one reversed, a fork at (3 1) | 3 lines: the run up to the fork joined (the reversed piece turned round), and each branch alone |
| `LineSequencer` on the 4 pieces without the fork | one ordered MultiLineString; it can also say "not sequenceable" |
| a square cut by a line through it | Boundary ∪ line → Polygonize → keep the parts inside the square: 2 parts, area 8 and 8. NTS has no Split class; this is how JTS users and GEOS's split do it |
| a line cut at a point by `Difference` with a tiny buffer | 2 parts with a gap: `(0 0, 3.999999999 0)`, `(4.000000001 0, 10 0)`. Wrong; a point cut must be exact (linear referencing: `LengthIndexedLine`, as our `Substring`) |
| a line cut by a crossing line | `Union` nodes both; keeping the first line's pieces is exact |
| a C-shaped polygon | centroid (4.08, 5) is **outside**; InteriorPoint (1, 5) is inside but on the thin back; `MaximumInscribedCircle` centre (1.17, 8.83), radius 1.17: the roomiest spot |
| `MaximumInscribedCircle` on the 177 countries, tolerance 1/1000 of each one's size | **349 ms** for all, about 2 ms each |
| `LargestEmptyCircle` among 5 points | the biggest circle touching none of them: centre (8.21, 5.00), radius 5.30 |
| `VoronoiDiagramBuilder` on 7 points, no clip | 7 cells, reaching far beyond the points (to -9.6 .. 19.6) |
| the same with `ClipEnvelope` = a town's box | 7 cells inside the box. A clip is a rectangle only; a polygon clip is an Intersection after |
| cell order | **not the order of the points**: cell holding point i was [1,4,0,5,2,3,6]. Each cell's `UserData` is its point's coordinate, so the order can be restored |
| Voronoi of the 7342 cities | 122 ms |

## 2. How others name and shape them

From each library's reference documentation (Shapely 2.1, PostGIS 3.5, QGIS 3.40 processing):

| | Shapely | PostGIS | QGIS |
|---|---|---|---|
| lines to areas | `polygonize`, `polygonize_full` (also cut edges, dangles, invalid rings) | `ST_Polygonize`, `ST_BuildArea` | Polygonize (nodes the lines first) |
| join pieces | `line_merge(directed=False)` | `ST_LineMerge(directed)` | Merge lines |
| cut | `shapely.ops.split(geom, splitter)` | `ST_Split(input, blade)` | Split with lines |
| label point | `maximum_inscribed_circle` (2.1), `polylabel` | `ST_MaximumInscribedCircle` (centre, nearest, radius) | Pole of inaccessibility |
| empty space | `largest_empty_circle` | `ST_LargestEmptyCircle` | - |
| Thiessen | `voronoi_polygons(extend_to, only_edges, ordered)` | `ST_VoronoiPolygons(extend_to)` | Voronoi polygons (buffer region %) |

## 3. Proposal

All static nodes in `NetTopologySuite.Operation`, empty in → empty out, nothing thrown, counts
bounded by `Defaults.MaxVertices`, units in the tooltips. None holds state: a large input belongs in
a Cache region, said in the tooltip, as `FromWKT` does (direction B, docs/DESIGN-SPATIAL-QUERIES.md).

```
Polygonize (Lines)                       -> Polygons (Spread<Geometry>), Leftovers (Geometry)
LineMerge  (Pieces)                      -> Lines (Spread<Geometry>)
Split (Geometry) (Geometry, Blade)       -> Parts (Spread<Geometry>)
MaximumInscribedCircle (Geometry, Tolerance) -> Circle, Center, Radius
Voronoi    (Points, Area)                -> Cells (Spread<Geometry>), in the order of the points
```

- **Polygonize** takes a Spread of lines (or a collection) and **nodes them first** (D2), so a street
  grid drawn as long crossing lines gives its blocks. `Leftovers`: dangles and cut edges, so a user
  can see why a block did not close.
- **LineMerge** joins pieces that meet end to end, stopping at forks, as all three libraries do.
- **Split (Geometry)** (D1): a polygon by a line (the parts inside), a line by a point (exact, by
  linear referencing) or by a line (noded). Anything else gives the input back whole, one part.
- **MaximumInscribedCircle** mirrors our `MinimumBoundingCircle` (Circle, Center, Radius). Tolerance
  0 means 1/1000 of the shape's size. Its centre is the label point.
- **Voronoi** clips to `Area` when one is given (an Intersection, so any polygon), else to the
  points' box; cells come back **in the order of the points** (D3), so `Indices`-style GetSlice
  works with the user's own names, as in the world example.

Not now: `LargestEmptyCircle` (easy to add later, one call), `LineSequencer`, Voronoi edges only.

## 4. Decisions for the maintainer

- **D1, the name of the cutting node.** `Cut` (recommended: in VL `Split` means taking a container
  apart, and this package already has the Feature `Split`), or `Split (Geometry)` as PostGIS and
  Shapely call it.
- **D2, Polygonize nodes its input.** Yes (recommended: QGIS does; without it crossing lines give
  nothing, silently), or raw as Shapely and PostGIS.
- **D3, Voronoi cell order.** The order of the points (recommended: lines up with the user's data),
  or NTS's own order.
- **D4, the help.** One HowTo per pair (lines: Polygonize + LineMerge + Cut; points: Voronoi +
  MaximumInscribedCircle), and the world example gains country labels at the inscribed centres
  (recommended), or HowTos only.

## 5. Tests and help

- Every node: empty and null in, the probe's cases above as facts, the order of Voronoi cells,
  Polygonize of crossing lines, Cut of a line at a point exact to the coordinate.
- Pin coverage and sensitivity for the new pins; node shape counts.
- Help per D4, F1 flags, pictures, seen in vvvv.

## 6. Built (2026-12-12)

- `OperationNodes.Lines.cs` (Polygonize, LineMerge, Split (Geometry)) and `OperationNodes.Areas.cs`
  (MaximumInscribedCircle, Voronoi). 98 nodes scanned, 204 input pins, 780 tests.
- `GisOperationTests`: the measurements of section 1 as facts, plus empty, null, SRID and a 1e-300
  tolerance. Negative-tested: without the noding in Polygonize or the reorder in Voronoi, 8 of its
  23 tests go red.
- Two changes from the proposal, both found while building:
  - LineMerge's input is `Pieces`. `Lines` in and `Lines` out is what the editor wires wrongly, and
    `NodeShapeTests` missed it because it read only the `out` parameters. It now reads the returned
    pin too, and went red on exactly this node first.
  - Split (Geometry) gives a line's pieces in the line's own order and direction. The union that
    nodes them gives neither.
- Help:
  - `HowTo Turn lines into areas`: a street grid into nine blocks with its dead ends, five pieces
    into three lines, a field with a pond cut by a river.
  - `HowTo Divide an area among points`: twelve random stations in a town, and a lake whose bulge
    is the one roomiest spot. A plain C had a whole strip of equal circles, and NTS picked a corner.
  - The world example names every country at its inscribed centre. The text is half the radius
    tall and hidden under 1.5 degrees. 177 circles take about 350 ms once, in their own Cache.
  - All three were seen in vvvv 8.0, and their pictures were recorded.
- `HelpPatchGen`'s ForEach did not write extra control points. vvvvc then dropped their links
  without an error: the labels read `[text]`. The ForEach now writes them as splicers. A value the
  whole loop shares is linked straight in, without a control point (`SkiaPaint is no
  Sequence<SkiaPaint>` otherwise).

## 7. Review against the vvvv-node-design skill (2026-12-12, after the merge)

Done after PR #21, when the maintainer asked whether it had been. The design followed the skill,
but the review procedure itself (pins in one table, section 1a's questions, a split into
link-keeping and link-breaking changes) had not been run.

| Node | Inputs | Outputs | Finding |
|---|---|---|---|
| Polygonize | Lines (spread) | Polygons (spread), Leftovers (one geometry) | Kept. Leftovers is a diagnostic to look at, so one drawable collection (as Shapely's polygonize_full) |
| LineMerge | Pieces (spread) | Lines (spread) | Fixed before the merge: was Lines -> Lines |
| Split (Geometry) | Geometry, Blade | Parts (spread) | The Gray Book keeps Split for taking a container apart; the maintainer chose the GIS name (D1), and the version tells it from Feature's Split |
| MaximumInscribedCircle | Geometry, Tolerance | Result, Center, Radius | Mirrors MinimumBoundingCircle. **Changed: Tolerance is an Optional pin**, as Circle's Resolution (keeps links; NodeShapeTests holds it) |
| Voronoi | Points (one geometry), Area | Cells (spread) | Points is a Geometry like ConcaveHull's and MinimumBoundingCircle's, so RandomPoints and FromWKT link straight in |

- **One job, no hidden effects (1a):** all five are pure functions. None holds state, none caches,
  none changes anything outside its outputs.
- **Static, not process:** none holds a resource. MaximumInscribedCircle (~2 ms per country) and
  Voronoi (122 ms for 7342 points) are heavy, so their tooltips send many of them to a Cache
  (direction B, as FromWKT).
- **Inputs:** at most two. The main input is first, and every default does the obvious thing
  (Tolerance 0 = a thousandth of the size, no Area = the points' box).
- **Failure:** an empty result, never an exception, null or a long frame. These are operations, so
  they have no Success / Error Message.
- **Tooltips:** NodeDocsTests is green. Units are stated on Tolerance and Radius.
- **Found by the new RobustnessTests,** which feeds every geometry pin of every static node fifteen
  awkward geometries:
  - Voronoi threw on huge coordinates.
  - Four older nodes threw as well:
    - Crosses, on a mixed collection. It now uses RelateNG, as Relate does.
    - NearestPoints, on a NaN point.
    - ConcaveHull, on NaN or huge coordinates.
    - MinimumBoundingCircle, on **points all at one place**, a real case. It now gives that
      centre and radius 0.
  - All are fixed. The test was red before the fixes and green after: 87 cases.
- **Verified in the host after the merge:**
  - 57 patch tests and all 31 pictures.
  - Install from the packed feed.
- **Not tried by hand:** F1 on the five nodes in the GUI, and the world map under a real mouse.
