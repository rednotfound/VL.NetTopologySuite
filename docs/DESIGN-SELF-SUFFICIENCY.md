# Step 4: self-sufficiency — Triangulate, Delaunay, Transform (Matrix), SetCoordinates, OffsetCurve

Status: **built** (2026-12-12), section 5. ROADMAP "Position and direction", step 4. The rule: wrap a node
another package already has when a map workflow would otherwise leave `Geometry`
(ROADMAP "When to wrap something another package already has").

## 1. Who has these already

| | VL.PolyTools (LibTess) | VL.OpenCV | VL.Triangle | VL.Skia | NTS 2.6 |
|---|---|---|---|---|---|
| fill a polygon with triangles | yes, Float32, to a Stride mesh | - | yes | - | `PolygonTriangulator`, `ConstrainedDelaunayTriangulator` |
| Delaunay of points | - | yes, Float32 | yes | - | `DelaunayTriangulationBuilder` |
| transform by a matrix | - | - | - | `SKPath` Transform | `AffineTransformation` |
| move each vertex | - | - | - | - | `CoordinateSequence` filter |
| a line shifted sideways | Clipper offset (areas) | - | - | - | `OffsetCurve` |

Every one of them leaves `Geometry` (Float32, no holes or SRID). VL.Globe fills areas with
`PolygonTriangulator` itself (`VectorBucket.cs`), and `RandomPoints` here does too.

## 2. Measured (NTS 2.6, `ProbeStep4`, Natural Earth data)

- **Triangulating all 177 countries:** `PolygonTriangulator` 57 ms, `ConstrainedDelaunay` 47 ms.
  Both give 9,733 triangles, 0 failures, and an area error of 1e-15. Holes are respected (a square with a hole: 8 triangles,
  area 96). Z is kept. A bowtie throws `InvalidOperationException`, so repair first, as
  `RandomPoints` does. The constrained Delaunay gives better-shaped triangles at the same speed.
- **Delaunay of the 7,342 cities:** 83 ms, 14,668 triangles and 22,009 edges. Duplicate points
  collapse into one. Points all on one line give an empty collection.
- **OffsetCurve:** a positive distance goes to the left of the line's direction. A negative one goes
  to the right, and the outer corner is rounded. A distance of 0 returns the line, and a point
  gives an empty line. **A polygon gives its shell only: the holes are dropped.** The longest
  country boundary (791 points) offsets in 36 ms.
- **VL's `Matrix` is Float32** (Stride's). A UTM northing of 5,700,456.81 is stored as 5,700,457.0,
  which is 0.2 m off. On lon/lat the error is about 1e-5°, roughly 1 m. A 90° turn gave
  x = 9.99999996 instead of 10. `AffineTransformation` itself is double, copies the coordinates and
  keeps Z. A mirror leaves the ring's orientation reversed, but the polygon stays valid.

## 3. Proposal

| Node | Inputs | Outputs | Notes |
|---|---|---|---|
| `Triangulate` | Geometry | Triangles (spread) | constrained Delaunay; repaired first; each polygon of a multi |
| `Delaunay` | Points (geometry) | Triangles (spread), Edges (geometry) | like `Voronoi`'s input |
| `Transform (Matrix)` | Geometry, Transformation (Matrix) | Output | x, y only; Float32 precision stated in the tooltip |
| `SetCoordinates` | Geometry, Coordinates (spread) | Output | same structure, new positions, in `Coordinates`' order |
| `OffsetCurve` | Geometry, Distance | Output | left is positive; a polygon gives its shell |

## 4. Decisions for the maintainer

- **D1 `Transform (Matrix)` and Float32.** Build it and state the precision, or leave it out
  (`Translate` / `Rotate` / `Scale` are double).
- **D2 `SetCoordinates` with a different count.** Either fewer coordinates move only the first
  vertices and extra ones are ignored, or any mismatch returns the geometry unchanged.
- **D3 `Delaunay`'s Edges.** Keep the extra output, or give triangles only.
- **D4 Help patches.** One patch for both triangulations and one for moving vertices, or one patch
  for all five nodes.

Decided the same day:
- **D1:** build it and state the precision in the tooltip.
- **D3:** keep Edges.
- **D4:** two HowTos.
- **D2:** the maintainer asked how VL handles it ("我记得vl社区也有专门的对应方式才对，没有的话说明我们的节点设计有问题").
  - The Gray Book, "Loops": "In case of a ForEach loop the number of its iterations is then
    determined by the lowest of the slice-counts of all incoming spreads". CoreLib's Zip does the same.
  - So the shortest wins. A geometry cannot shrink, so the vertices beyond the given coordinates stay
    where they were. The node matches the convention.
  - In the usual patch the counts are equal anyway: Coordinates, then a ForEach, then SetCoordinates.

## 5. Built (2026-12-12)

- Nodes:
  - `OperationNodes.Triangles.cs`: Triangulate and Delaunay.
  - `OperationNodes.Affine.cs`: Transform (Matrix).
  - `GeometryNodes.Inspection.cs`: SetCoordinates, beside Coordinates.
  - `OperationNodes.Lines.cs`: OffsetCurve.
- Tests:
  - `SelfSufficiencyTests` has 20 tests.
  - Ring closure is negative-tested: switching it off turns its test red.
  - `RobustnessTests` covered the new nodes on day one and found one more throw: a polygon with no
    area made the triangulator throw `OverflowException`. Such a polygon is now skipped, after the
    repair, because a bowtie's two halves cancel to area 0 before it.
- Help:
  - `HowTo Fill an area with triangles` shows a park with a pond, and a Delaunay mesh of random
    points with its edges.
  - `HowTo Move the vertices of a geometry` has three cells:
    - a house turned a quarter by `TransformSRT` → `Transform (Matrix)`;
    - a line bent by a ForEach (y + x·x·0.05) → `SetCoordinates`;
    - a road and its two kerbs, at ±1.
  - Each was seen in vvvv. The third cell was seen through a scratch copy scrolled up.
  - The Explanation has a new section, "meshes and moving vertices".

### Review against the vvvv-node-design skill

| Node | Inputs | Outputs | Finding |
|---|---|---|---|
| Triangulate | Geometry | Triangles (spread) | Like Voronoi's Cells. Lines and points give nothing, said in the tooltip |
| Delaunay | Points (geometry) | Triangles (spread), Edges (geometry) | Points is a Geometry, like Voronoi's and ConcaveHull's |
| Transform (Matrix) | Geometry, Transformation | Output | The VL `Matrix` pin name, as Skia's Transform layer. Unconnected = identity |
| SetCoordinates | Geometry, Coordinates (spread) | Output | Coordinates' counterpart, in the same category. The ForEach rule on counts |
| OffsetCurve | Geometry, Distance | Output | Buffer's shape. Left is positive (NTS, Shapely's offset_curve) |

- **One job, no hidden effects:** all five are pure. None holds state or touches anything else.
- **Static:** none holds a resource. The heaviest is the Delaunay of 7,342 points, at 83 ms.
  Hundreds of points fit in a frame; thousands go in a Cache region, as for Voronoi.
- **Never throws, never null, never slow:** `RobustnessTests` holds it for every geometry pin. The
  vertex counts stop at `Defaults.MaxVertices`.
- **Copying:** all five copy:
  - `AffineTransformation` copies.
  - `SetCoordinates` copies the input, then reads the values out of the given coordinates.
  - The triangulators and `OffsetCurve` build new geometries.
- **Names:**
  - `SetCoordinates` follows VL's Set prefix for a value with one field changed, as `SetSRID`.
  - `Transform (Matrix)` is a version, because the node takes VL's matrix rather than six numbers.
  - The editor hides the version, so the help note names it in full.
- No link-breaking change is pending.
