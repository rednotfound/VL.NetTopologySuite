# Design: spatial queries - Nearest and prepared geometry

Step 2 of ROADMAP's "Next, in order" (2026-12-12). The community survey found nobody in VL offers
a nearest-neighbour search or a fast "which of these many points are in this area". This document
designs both against the `vvvv-node-design` skill. Status: **decided and built 2026-12-12.** The maintainer took the recommendation on all four
questions in section 4. Built on branch `feature/spatial-queries`: `Nearest`, Query's `Predicate`,
the five predicate nodes preparing a repeated area (`Prepared.cs`), 21 `SpatialQueryTests`
(negative-tested: without preparing, 100,000 points took 2,005 ms against an 800 ms budget; without
the sort, three Nearest tests fail). Help: `HowTo Find the nearest geometry` is new; `HowTo Query
many geometries fast` sets Predicate to Intersects. Seen in vvvv 8.0 and photographed.

## 1. What was measured first

A console probe against NetTopologySuite 2.6.0, Release, net10.0 (scratch, not committed). The area
is a buffered wiggly line with 622 vertices; the points are random over its bounding box.

| | measured |
|---|---|
| `area.Contains(point)`, 100,000 points | **2,299 ms** - a frozen patch |
| the same through `PreparedGeometryFactory.Prepare(area)` | **97 ms**, the same 55,198 inside (24 x) |
| preparing, plus its first call | **0.19 ms** |
| 100 points, plain / prepared including the prepare | 1.47 ms / 0.25 ms |
| `Intersects` with 10,000 small polygons, plain / prepared | 289 ms / 39 ms |
| the prepared geometry from 8 threads at once | the same answer as one thread |
| `STRtree.NearestNeighbour(env, item, GeometryItemDistance, k)` | exists; exact distance, not the boxes' (a near short line beats a long line whose box contains the point) |
| its order | **farthest first** (`0.68, 0.50, 0.46, 0.23, 0.12`): must be reversed |
| k larger than the tree | returns what there is, no nulls |
| an empty tree | returns null |
| the search geometry itself in the tree | returned, at distance 0 |
| 1 nearest of 100,000 / 5 nearest | 3.3 ms (first call, JIT) / 0.8 ms |

**What this changes in the ROADMAP's plan.** The ROADMAP planned prepared geometry "as a process node,
on SpatialIndex's template", because a prepared geometry was assumed costly to build. It is not:
0.19 ms. So it needs no node that holds it across frames. What costs is calling the plain predicate
many times on the same area, and that is fixed where the calls happen.

## 2. How others do it

| library | nearest | prepared |
|---|---|---|
| JTS / NTS | `STRtree.nearestNeighbour(item, dist, k)` | `PreparedGeometryFactory`, explicit |
| PostGIS | `ORDER BY geom <-> x LIMIT k` | **implicit**: a predicate called again with the same first geometry prepares it and keeps it (`PrepGeomCache`) |
| Shapely 2 | `STRtree.query_nearest(g, max_distance, exclusive, all_matches)` | `shapely.prepare(g)`, and `STRtree.query(g, predicate=...)` index + exact test in one call |
| GeoPandas | `sjoin_nearest(max_distance, distance_col)` | `sjoin(predicate=...)` prepares inside |
| Turf.js | `nearestPoint` (one) | `pointsWithinPolygon` |
| VL packages | none | none |

## 3. The proposal

### 3.1 `Nearest` (new, `NetTopologySuite.Index`, static)

```
Nearest (Index, Search Geometry, Count = 1, Max Distance = 0)  ->  Nearest, Distances
```

- On `SpatialIndex`'s index, as `Query`. **Exact distances, nearest first**, unlike `Query`'s
  candidates: this one answers the question.
- `Count`: how many, as PostGIS's `LIMIT k` and JTS's `k`. Fewer come back when the index holds fewer.
- `Max Distance`: 0 = no limit (Shapely, GeoPandas). In the coordinates' units, said in the tooltip.
- `Distances`: one per result, the same order. Pairs with `Nearest` as Shapely's `return_distance`.
- No index, no search geometry, an empty one: empty outputs, never an error.
- Static: 1 ms a call. Its output is a new spread each frame; content, not identity, as `Query`.

### 3.2 The predicates prepare their A themselves (existing nodes, no new node)

`Intersects`, `Contains`, `Within`, `Covers` and `CoveredBy` keep their pins (NTS 2.6 prepares only
Intersects, Contains and Covers; its prepared Touches, Crosses and Overlaps hand the question back to
the plain geometry, so those three stay plain). Inside, when the **same A object** comes a second time, it is prepared and kept, weakly
(`ConditionalWeakTable`, gone with the geometry) - PostGIS's rule. A ForEach testing 100,000 points
against one area becomes 24 times faster with no change in the patch, VL.Overworld's six `Contains`
included. One call per frame pays nothing extra (the second-call rule).

Safe because this package's geometries do not change after they are made (every node copies), the
answer is identical (a test compares plain and prepared on every predicate), and the prepared
geometry answered the same from 8 threads.

`Within` and `CoveredBy` prepare B, the side that repeats in "is this point within that area".

### 3.3 `Query` takes an optional predicate (existing node)

```
Query (Index, Search Geometry, Predicate = None)  ->  Result, Candidate Count
```

Shapely's `STRtree.query(g, predicate)`: `None` keeps today's candidates, so every saved patch reads
the same; `Intersects`, `Contains`, `Within`, `Covers`, `CoveredBy`, `Touches`, `Crosses`, `Overlaps`
finish the job with the prepared search geometry. The "index narrows, predicate decides" pattern
of the help patch becomes one node. An enum pin, as VL's own choice pins.

## 4. Decisions for the maintainer

- **D1, the prepared plan.** 3.2 implicit (recommended: no new concept, every patch faster), or the
  ROADMAP's process node `PreparedGeometry` with `(Prepared)` versions of the predicates (explicit,
  eight more nodes, the user must know to use it).
- **D2, `Query`'s predicate (3.3).** Add it now (recommended), or keep Query as candidates only.
- **D3, `Nearest`'s Max Distance.** Keep it as a pin (recommended: "nearest shop within 500 m" is
  the common question), or drop it to three inputs.
- **D4, the search geometry found in the index.** Return it, at distance 0 (recommended: JTS and
  PostGIS do; the patch skips it with Count + 1), or leave out geometries equal to it
  (Shapely's `exclusive`), which is right for "nearest OTHER shop" and surprising otherwise.

## 5. Tests and help

- `NearestTests`: order nearest first, Count beyond the index, Max Distance, empty, null, self at 0,
  exact distance over box distance (the long line).
- `PreparedTests`: every predicate plain vs prepared on random sets, identical; the second-call rule;
  a timing test that 100,000 points through `Contains` in a loop stay under a budget.
- Pin coverage and sensitivity for the new pins.
- Help: `HowTo Query many geometries fast` gains a `Nearest` cell and the predicate on `Query`.
