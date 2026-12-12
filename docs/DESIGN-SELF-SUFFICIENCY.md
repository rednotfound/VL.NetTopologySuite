# Step 4: self-sufficiency — Triangulate, Delaunay, Transform (Matrix), SetCoordinates, OffsetCurve

Status: **proposal** (2026-12-12). ROADMAP "Position and direction", step 4. The rule: wrap a node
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
