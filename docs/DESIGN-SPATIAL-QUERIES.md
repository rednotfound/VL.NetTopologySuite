# Design: spatial queries - Nearest and prepared geometry

Step 2 of ROADMAP's "Next, in order" (2026-12-12). The community survey found nobody in VL offers
a nearest-neighbour search or a fast "which of these many points are in this area". This document
designs both against the `vvvv-node-design` skill.

**Status: decided and built 2026-12-12.** D2-D4 as recommended. **D1 went the other way after a
survey (section 3.2): direction B.** The predicate nodes stay plain NTS calls; many points against
one area is `SpatialIndex` + `Query` with a `Predicate`, which prepares the area once per call.
Built on branch `feature/spatial-queries`: `Nearest`, Query's `Predicate` (`Prepared.cs`), 20
`SpatialQueryTests` (negative-tested: Query without preparing took 2,372 ms for 100,000 points
against an 800 ms budget; without the sort, three Nearest tests fail). Help: `HowTo Find the nearest
geometry` is new; `HowTo Query many geometries fast` sets Predicate to Intersects. Seen in vvvv 8.0.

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

### 3.2 The predicate nodes: direction A built, direction B chosen

**A, built first and taken out.** `Intersects`, `Contains`, `Within`, `Covers` and `CoveredBy`
prepared an area asked about a second time and kept it weakly (`ConditionalWeakTable`), PostGIS's
`PrepGeomCache` rule. A ForEach of `Contains` over 100,000 points went from 2.3 s to 0.1 s with
no change in the patch, and the answers matched NTS's on every predicate.

**B, chosen by the maintainer the same day.** The predicate nodes stay plain NTS calls with no
hidden state. Many points against one area goes outside the loop: `SpatialIndex` over the points,
then `Query` with `Predicate` = `Contains`, which prepares the area once per call (3.3) and skips
the far points. The tooltips of `Intersects`, `Contains`, `Within` and `Covers` say so.

What decided it, surveyed in vvvv 8.0's packs and the Gray Book:

| source | what it says or does |
|---|---|
| 43 VL assemblies (vvvv 8.0 packs and community) | `ConditionalWeakTable` only for infrastructure (types, app hosts, bitmaps); **no package keeps a hidden cache of user data** |
| VL.CoreLib's `IsMatch`, `Replace`, `Split`, `Matches` | the prepare step (`Regex (Create)`) in a **Cache region inside a process node**: state per node instance. 43 such process definitions in CoreLib and Skia |
| VL.Skia, `Explanation Caching paths` | "put all the path construction nodes into a Cache region": the user caches, explicitly |
| CoreLib's `Regex` type | the explicit handle: `Create` once, link to many `IsMatch (Regex)`; `SpatialIndex` is the same shape |
| Gray Book, design guidelines | a section "Caching outputs - When to do it and when not" **with no text** |
| Gray Book, writing nodes | a static method is replaceable "without any side-effects"; a process node is "one instance per node" |
| Elias (vvvv), forum 2021 | "always much better to place the cache around a loop and not inside (if possible)"; change checks are reference equality for complex objects |
| tonfilm, gregsn (vvvv), forum 2024 | no automatic cache for C# process nodes; per-input fragments or hand-written change checks |

A process node with an inner Cache, CoreLib's shape, would not have helped either: inside a ForEach
each slice gets its own instance, so 100,000 slices would each prepare the same area. The usual
answer is the one in the table: take the work out of the loop.

### 3.3 `Query` takes an optional predicate (existing node)

```
Query (Index, Search Geometry, Predicate = None)  ->  Result, Candidate Count
```

Shapely's `STRtree.query(g, predicate)`: `None` keeps today's candidates, so every saved patch reads
the same; `Intersects`, `Contains`, `Within`, `Covers`, `CoveredBy`, `Touches`, `Crosses`, `Overlaps`
finish the job with the prepared search geometry. The "index narrows, predicate decides" pattern
of the help patch becomes one node. An enum pin, as VL's own choice pins.

## 4. Decisions for the maintainer

- **D1, the prepared plan.** Decided: **B** (3.2). First chosen: A, implicit in the predicate
  nodes; reversed after the survey, the maintainer wanting the community's way.- **D2, `Query`'s predicate (3.3).** Add it now (recommended), or keep Query as candidates only.
- **D3, `Nearest`'s Max Distance.** Keep it as a pin (recommended: "nearest shop within 500 m" is
  the common question), or drop it to three inputs.
- **D4, the search geometry found in the index.** Return it, at distance 0 (recommended: JTS and
  PostGIS do; the patch skips it with Count + 1), or leave out geometries equal to it
  (Shapely's `exclusive`), which is right for "nearest OTHER shop" and surprising otherwise.

## 4a. Indices, added after the first real-data patch (2026-12-12)

`Example Ask a world map what is under the mouse` (Natural Earth's 177 countries and 7342 cities)
found the country under the mouse and the nearest cities, and then had no way to name them: Query
and Nearest gave geometries, and the names sat in a separate spread. Shapely's `STRtree.query` and
`query_nearest` answer with indices for exactly this reason. So both nodes gained an `Indices`
output: where each find sat in the spread given to SpatialIndex (nulls and empties counted). In a
patch, `GetSlice` in a ForEach turns them into the user's own data, a name or a record.

An added output keeps every saved link. The index pin stays `STRtree<Geometry>`: SpatialIndex
builds an `IndexedTree`, a subclass that keeps each geometry's position by reference; a tree built
some other way gives -1. Tests: positions with nulls, one-for-one with every predicate, the same
object given twice, a foreign tree (negative-tested: reversing the indices turns a test red), and
`WorldHelpDataTests` holds the patch's data in step (names line up, Tokyo is in Japan).

## 5. Tests and help

- `NearestTests`: order nearest first, Count beyond the index, Max Distance, empty, null, self at 0,
  exact distance over box distance (the long line).
- Query with a Predicate: the same answers as the plain predicate on every predicate and 400 mixed
  geometries; 100,000 points in one area through `SpatialIndex` + `Query` under 800 ms; `Prepared`
  holds no static field (no hidden cache).- Pin coverage and sensitivity for the new pins.
- Help: `HowTo Find the nearest geometry` (new); `HowTo Query many geometries fast` gains the predicate on `Query`.
