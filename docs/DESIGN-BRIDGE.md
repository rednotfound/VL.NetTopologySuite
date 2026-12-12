# Design: the bridge to VL's own shapes

Step 1 of ROADMAP's "Next, in order" (2026-12-12). No VL package shares a type with NetTopologySuite.
The community's shapes are VL.Skia's `SKPath`, and rings as Float32 `Spread<Spread<Vector2>>`
(LibTess, PolyTools, OpenCV contours). `Outlines` takes our geometry out as rings of `Coordinate`,
but nothing brings their shapes in. This document designs that, against the `vvvv-node-design` skill.

**Status: decided 2026-12-12.** The maintainer took the recommendation on all four questions in
section 4: y flipped with no pin, Tolerance 0 = automatic, and both `FromSKPath (Lines)` and
`Polygon (FromVector2)` built now.

**Built 2026-12-12** on branch `feature/bridge`: the four nodes (`GeometryNodes.Skia.cs`, `SkiaPaths.cs`),
23 `BridgeTests` (negative-tested: without the y flip 3 go red, without `Simplify` 2), the help patch
`HowTo Turn a path into a geometry` (text `Geo` with its holes, an SVG curve as a line, a house drawn by
a Skia Renderer, two `CircleSpread` rings as a polygon with a hole), seen in vvvv 8.0 and photographed.

## 1. What was measured first

| question | answer | source |
|---|---|---|
| What do other packs call this conversion? | `ToSKPath` and `FromSKPath`, with variants in parentheses: `FromSKPath (StraightLinesOnly)`, `(FlattenHoles)`, `(DiscreteShapes)`. Both live in the package's own type category (`PolyTools.Polygon`) | VL.PolyTools 1.4.3 |
| How does VL.Skia build and pass paths? | `Graphics.Skia.Advanced.Paths`: `Create` makes a new path; `AddPoly`, `LineTo` and `Simplify` take `Input` and return `Output`, writing into the same object. A path is a mutable object passed along | VL.Skia 2026.8.0 |
| Static operation or process node? | Static. VL.Skia's own advice: "Usually it's better to put all the path construction nodes into a Cache region, so that the path will be rebuilt only on changes." PolyTools' `ToSKPath` and `FromSKPath` are operations too. Because the same path object can be rewritten in place, a node cannot cache by reference | VL.Skia help, `Explanation Caching paths` |
| Where do users get paths from? | `GetTextPath` (text outlines), `FromSVGPathData` (an SVG's `<path d=...>`, as in the help `HowTo Sample the paths of an SVG`), `GetFIllPath` (a stroke turned into an area), the `Add…` nodes, PolyTools' `ToSKPath` | VL.Skia 2026.8.0 |
| Which way is y? | Down, in every VL.Skia space. Our rule (ARCHITECTURE, "The coordinates follow the map"): y is north, and the HDE viewers negate y on the way to Skia | HELP-PATCH-STYLE, ARCHITECTURE |
| Can we resolve the fill rule the way Skia does? | Yes. `SKPath.Simplify()` (PathOps) turns any path into non-overlapping contours that cover the same area under its own `FillType` (`Winding`, `EvenOdd`, `Inverse…`). After that, nesting depth decides it: even depth is an outer ring, odd depth is a hole | SkiaSharp 2.88.9: `Simplify`, `RawIterator.Next`, `ConicWeight`, `SKPathFillType` |
| A new dependency? | No. The main assembly already compiles against `VL.Core.Skia` (GeometryEditor, `GeometryFill`), and vvvv ships Skia. The tests already build `SKPath`s (`GeometryFillTests`) | csproj files |

## 2. The nodes

All four are in `NetTopologySuite.Geometry`, beside `Coordinate (FromVector2)`. PolyTools also keeps its
conversions in its own type's category, and that is where a user looks for a geometry.

### `FromSKPath`: the area Skia would fill

| pin | type | default | |
|---|---|---|---|
| Path | `SKPath` | none: an empty geometry | the main input |
| Tolerance | `Float64` | `0` = automatic: 1/1000 of the path's larger side | how far a curve may be from the straight segments that replace it, in path units |
| Factory | `GeometryFactory` | the shared default, SRID 0 | as on every creation node |
| **Geometry** (out) | `Geometry` | | a `Polygon`, a `MultiPolygon`, or empty |

1. Skia's `Simplify` resolves the path under its own fill rule. An inverse fill type is read as its plain
   counterpart.
2. Curves are flattened to the Tolerance: quads, conics and cubics are subdivided until they are within
   Tolerance.
3. Each contour becomes a ring. Even nesting depth makes a shell, odd depth a hole. An open contour is
   closed, as Skia closes it when filling.
4. y is negated (section 4, D1). Counts stop at `Defaults.MaxVertices`.

If `Simplify` fails, the contours are taken as they are, nested by even-odd, and repaired with
`MakeValid`'s fixer. It never throws and never returns null.

### `FromSKPath (Lines)`: each contour as a line

The same three inputs; out: `Geometry`, a `LineString` or `MultiLineString`. There is no fill rule and
no `Simplify`. A closed contour becomes a closed line. This is for line art, a glyph's outline to walk
along, or Densify.

### `ToSKPath`: a geometry for Skia to draw

| pin | type | |
|---|---|---|
| Geometry | `Geometry` | |
| **Path** (out) | `SKPath` | a new path; `FillType` `EvenOdd`, so holes stay open whatever their ring direction |

- Every ring is a closed contour.
- Every line is an open contour.
- Points are left out: a point has no area to fill and no length to stroke.
- y is negated.

The Float32 cost is the one that made us drop `ToVector2` on 2026-11-08 (about a metre on lon/lat).
Here it is accepted, because a path's job is to be drawn. The tooltip says so.

A mixed collection: Skia's Fill also closes the open line contours. The tooltip says "Fill for areas,
Stroke for lines".

### `Polygon (FromVector2)`: rings of points to an area

| pin | type | |
|---|---|---|
| Rings | `Spread<Spread<Vector2>>` | outer rings and holes, in any order and either direction |
| Factory | `GeometryFactory` | |
| **Geometry** (out) | `Geometry` | a `Polygon` for one outer ring, a `MultiPolygon` for several |

Holes are found by nesting, the same even-odd rule as above (GEOS and PostGIS's `BuildArea` do the
same). Rings that are not closed are closed. Rings with fewer than three distinct points are skipped.

This is the shape OpenCV's `FindContours` gives, LibTess takes, and a hand-drawn outline comes in. It
shares its nesting code with `FromSKPath`. The general `BuildArea` over any line work (ROADMAP's
second group) can reuse it later.

## 3. Using them together, and the help patch

- **Text:** `GetTextPath` → `FromSKPath` → `Buffer` / `RandomPoints` inside the letters / `Union` →
  `ToSKPath` → `DrawPath`.
- **SVG:** `FromSVGPathData` per `<path>` → `FromSKPath`.
- **PolyTools:** its `ToSKPath` → our `FromSKPath`, and our `ToSKPath` → its `FromSKPath`. Their booleans,
  offsets and tessellation into Stride meshes then work on our data with no code from either side.

The path-building nodes go in a Cache region, as VL.Skia's own help teaches.

Help patch: `HowTo Turn a path into a geometry`, one cell per node in the layout of HELP-PATCH-STYLE.
- Main example: a word, buffered, with points scattered in its letters.
- A cell with OpenCV-like rings for `Polygon (FromVector2)`.

## 4. Decisions for the maintainer

| | question | recommendation | the other way |
|---|---|---|---|
| D1 | Do the bridge nodes flip y? | **Yes, both ways, with no pin.** SKPath is screen space by definition, and this is the one place a screen meets our data, as in the HDE viewers. Text then reads upright in a Geometry IOBox, and a map drawn through `ToSKPath` has north up | Pass the numbers unchanged: the text stands on its head in our viewer, and the user adds `Scale` (Y = -1) |
| D2 | Tolerance's default | **0 = automatic, 1/1000 of the path's size**: works the same for a 0.2-unit word in the Normalized space and a 500-pixel SVG | A fixed number in path units, which suits only one of those scales |
| D3 | `FromSKPath (Lines)` now? | **Yes.** It is the same flattening, and line art and outlines to walk along are common | Later, when asked |
| D4 | `Polygon (FromVector2)` now? | **Yes.** OpenCV contours and LibTess rings are the community's other shape | Only through Skia: `AddPoly` in a ForEach, then `FromSKPath` |

## 5. Tests before the GUI

- **A square with a hole:** both ring directions, under `Winding` and under `EvenOdd`. Two overlapping
  circles: `Winding` gives their union, `EvenOdd` cuts the overlap.
- **Text:** `GetTextPath("B")` gives one polygon with two holes, and "i" gives two polygons. Hold the
  font fixed, or assert on counts only.
- **Curves:** a circle's area is within what Tolerance allows. Automatic Tolerance follows the scale.
- **Round trip and y:**
  - `ToSKPath` → `FromSKPath` gives back the geometry within Float32.
  - North stays north: a point at larger y sits at smaller Skia y.
- **Edge cases:**
  - Empty or null input, a path with only a move, and an open contour in area mode.
  - Too many vertices stop at `MaxVertices`.
  - A failed `Simplify` takes the fallback.
- **The node rules:**
  - `PinSensitivityTests`: each input changes the output.
  - `NodeDocsTests`: tooltips within limits.
  - `MutationTests`: no coordinate is shared, a new `SKPath` per call.
- **In vvvv:** compile the help patch with `vvvvc` and read the C#, run `Test-Patches`, take a help picture,
  open it in vvvv once, and look.
