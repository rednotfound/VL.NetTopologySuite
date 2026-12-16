# Design: the Geometry members, wrapped (ROADMAP step 5)

2026-12-16. The plan of 2026-12-12 left fifteen "raw NTS is fine" members to VL's raw .NET nodes and
one help patch, `HowTo Use NetTopologySuite's own nodes`. The maintainer reversed that the same
week: "还是包成我们的库吧，因为我们都还是会测试啊，保证质量".

What the raw path costs a user, beyond one member call:
- the document must reference the NetTopologySuite nuget itself; installing this package is not enough;
- the raw category `NetTopologySuite.Geometries` is one letter from ours;
- none of this package's guarantees: no throw, no null, copied coordinates, a tooltip, F1.

Section 1 measures the third point: the raw calls do throw.

## 1. Measured against NTS 2.6.0 (a throwaway xunit probe, 2026-12-16)

20 awkward geometries for the unary members, 14 pairs for the binary ones, 10 patterns.

### Relate with a pattern

| input | `Geometry.Relate(b, pattern)` | `RelateNG.Relate(a, b, pattern)` |
|---|---|---|
| a GeometryCollection | **throws** `does not support GeometryCollection arguments` | right answer |
| a self-crossing polygon | **throws** `TopologyException: side location conflict` | right answer |
| a NaN ordinate | true | **throws** `An ordinate value is double.NaN` |
| pattern of 8 or 10 characters, `""`, `XYZ` | **throws** `Should be length 9` | **throws** (three different exceptions) |
| pattern `null` | - | **throws** NullReferenceException |
| lower case `t*f**fff*` | false, silently | false, silently |

So the node uses RelateNG (as `Relate` does since the review of 2026-11-14), checks the pattern
itself, upper-cases it, and catches NaN.

### Equality

| A vs B | EqualsTopologically | EqualsExact | EqualsExact(1e-6) | EqualsNormalized |
|---|---|---|---|---|
| a square, its vertices in the other direction | true | false | false | true |
| a square, starting at another vertex | true | false | false | true |
| a square, one extra vertex on an edge | true | false | false | false |
| a square, one vertex 1e-7 off | false | false | **true** | false |
| a line and its reverse | true | false | false | true |
| a line and the same line in two pieces | true | false | false | false |
| `POINT (1 1)` and `MULTIPOINT ((1 1))` | true | false | false | false |
| two empties of different types | false | false | false | false |
| a collection and the geometry it covers | true (no throw) | false | false | false |
| `POINT Z (1 1 1)` and `POINT Z (1 1 2)` | true | **true: Z is ignored** | true | true |

Notes:
- VL's own `=` on two geometries calls `Geometry.Equals(object)`, which is `EqualsExact`. A user who wires
  `=` today gets the exact test without knowing it.
- `EqualsNormalized` is `Normalize` then `EqualsExact`. It is not a node of its own.

### The unary members

| member | what it does on awkward input |
|---|---|
| `Dimension` | an enum: Point 0, Curve 1, Surface 2. `POINT EMPTY` is Point, but `GEOMETRYCOLLECTION EMPTY` is `False` (-1) |
| `CoordinateSequence.HasZ` | **true for `POINT EMPTY` and `LINESTRING EMPTY`**, so it says what the sequence could hold, not what it holds. The node looks at the coordinates' Z |
| `LineString.IsClosed` | on lines only. `MultiLineString.IsClosed` is false when one part is open |
| `LineString.IsRing` | closed and simple. `LINESTRING (0 0, 0 0)` is a ring |
| `Orientation.IsCCW(coords)` | GEOS's and Shapely's test. On a polygon's whole `Coordinates` it reads the shell and holes together; the node takes the shell |
| `Orientation.IsCCWArea` | by signed area. A self-crossing bow tie: IsCCW true, IsCCWArea false |
| `Normalized()` | **copies** (no coordinate is shared, SRID kept). Puts **shells clockwise, holes counter-clockwise**, the opposite of GeoJSON (RFC 7946) |
| `MinimumClearance.GetDistance` | `double.MaxValue` (1.8e308) where there is no clearance (a point, an empty geometry, a two-point line) |
| `MinimumClearance.GetLine` | the two-point line where the clearance is, empty where there is none |

NTS has no one-call orient. `Normalize` forces clockwise shells, which is the wrong way for GeoJSON.

### What the reference libraries say (read 2026-12-16)

- PostGIS `ST_MinimumClearance`: "If no minimum clearance exists for a geometry (e.g. a single point, or
  a MultiPoint whose points are identical), the return value is `Infinity`."
- Shapely `minimum_clearance`: "If no minimum clearance exists for a geometry (for example, a single
  point, or an empty geometry), infinity is returned."
- Shapely `orient_polygons(geometry, *, exterior_cw=False)`, since 2.1.0: "Enforce a ring orientation
  on all polygonal elements in the input geometry." The default puts shells counter-clockwise.
- Shapely `equals`: "If A is within B and B is within A, A and B are considered equal. The ordering
  of points can be different." Its own example, `equals(Polygon(), GeometryCollection())`, is **True**.
  NTS says false for two empties of different types. See D5.

## 2. The nodes proposed

| node | category | inputs | outputs | from |
|---|---|---|---|---|
| `Equals` | Operation | A, B | Result (bool) | `EqualsTopologically` (Shapely `equals`, PostGIS `ST_Equals`) |
| `EqualsExact` | Operation | A, B, Tolerance (0) | Result (bool) | `EqualsExact(b, tolerance)`; the node also compares Z, which NTS ignores |
| `Relate (Pattern)` | Operation | A, B, Pattern | Result (bool) | RelateNG; see D2 for a bad pattern |
| `ContainsProperly` | Operation | A, B | Result (bool) | B inside A without touching its boundary; the ninth predicate |
| `Normalize` | Operation | Input | Output | `Normalized()`, for comparing and removing duplicates |
| `Orient` | Operation | Input, Clockwise (false) | Output | our own: every shell one way, every hole the other (Shapely `orient_polygons`) |
| `IsClosed` | Geometry | Geometry | Result | lines and multilines (every part); false for anything else, as Shapely's `is_closed` |
| `IsRing` | Geometry | Geometry | Result | a line that is closed and simple |
| `IsCCW` | Geometry | Geometry | Result | a ring or closed line, or a polygon's shell; false for everything else |
| `MinimumClearance` | Geometry | Geometry | Result (double), Line | how far a vertex can move before the geometry breaks |
| `HasZ` | Geometry | Geometry | Result | any coordinate with a Z |
| `Dimension` | Geometry | Geometry | Result (int) | 0 points, 1 lines, 2 areas, -1 empty collection |

Out, until a user asks: coordinate dimension and segments.

Help, extending patches that exist rather than adding one per node:
- `HowTo Test how geometries relate`: Equals, EqualsExact, Relate (Pattern), ContainsProperly.
- the inspection patch: IsClosed, IsRing, IsCCW, HasZ, Dimension, MinimumClearance.
- Normalize and Orient: a short patch of their own, or a cell beside Reverse.

## 3. Decisions

**Decided 2026-12-16 by the maintainer: D1 to D4 as recommended.**
- D1: `Equals` and `EqualsExact`.
- D2: a bad pattern gives false, with `Success` / `Error Message`.
- D3: Infinity.
- D4: build `Orient`.

D5 was not asked. It follows the recommendation and is shown to the maintainer with the nodes.

- **D1, the names.** Recommended `Equals` and `EqualsExact`:
  - PostGIS and Shapely both call the topological one `equals`.
  - Our predicates (Covers, Touches ...) use the plain names.
  - The other choice is NTS's `EqualsTopologically`.
- **D2, a bad pattern in Relate (Pattern).** Recommended: false, and a `Success` / `Error Message` pair
  saying `pattern must be 9 characters of T F * 0 1 2`.
  - That is the family's error convention.
  - The other choice is plain false, with the tooltip saying so.
- **D3, MinimumClearance where there is none.** Recommended: Infinity, as Shapely and PostGIS return.
  - It is an answer, not a missing one: nothing can make the geometry invalid.
  - The other choice is NaN, the package's rule for "no answer".
- **D4, Orient.** Recommended: build it.
  - It is the only way in the package to get GeoJSON's winding (shells counter-clockwise).
  - Normalize goes the other way.
- **D5, two empty geometries.** Recommended: `Equals` says true, as Shapely does. Two nothings are
  the same nothing. NTS says false when their types differ.

## 4. Built, and the review (2026-12-16)

Files:
- `OperationNodes.Compare.cs`: Equals, EqualsExact, Relate (Pattern), ContainsProperly, Normalize, Orient.
- `GeometryNodes.Properties.cs`: IsClosed, IsRing, IsCCW, HasZ, Dimension, MinimumClearance.

Tests:
- `GeometryMembersTests`: 59 cases, one per probe finding. Negative-tested: undoing four of the
  guarantees (empties equal, Z compared, lower-case pattern, Infinity) turned five of them red.
- `RobustnessTests`, `NodeDocsTests` and the pin tests found the 12 nodes by themselves.
  115 nodes, 994 tests.

The pin-sensitivity test caught one error of mine. The base pattern and the tooltip example said
`T*F**FFF*` for Within, but that is the Equals pattern. Within is `T*F**F***`.
ContainsProperly uses the pattern `T**FF*FF*`, because RelateNG has no predicate for it in 2.6.

The review against the vvvv-node-design skill:
- Inputs: three at most. Relate (Pattern) has A, B and Pattern, then the main output and
  `Success` / `Error Message` last.
- Fluent outputs: Normalize and Orient take a Geometry and return one, so their pin is `Output`.
- One job, no hidden effects: none of the 12 changes anything but its output.
  - Orient hands the input back unchanged when no ring turns, so object identity holds downstream.
  - Normalize and MinimumClearance's Line are copies, so the input is never shared.
- Link-keeping: all twelve are new, and no existing pin changed.
- One finding, fixed in f1d0a3a: Normalize and Orient named their pin `Input`. Forty-four
  one-geometry nodes call it `Geometry`; `a`/`b`, `line`, `points` and `area` are the only other
  names in the package.
- Not considered a problem:
  - `Dimension` gives -1 for "none", as CoreLib's IndexOf gives -1 for "not found".
  - `IsCCW`, `IsClosed` and `IsRing` give false for a kind they do not apply to, as in Shapely.
- Query's `Predicate` enum now has ContainsProperly (the maintainer, 2026-12-16). It is the
  last value, so every saved patch keeps its choice.
  - Prepared, it is NTS's `PreparedGeometry.ContainsProperly`; unprepared, it is the node's own test.
  - The predicate theory checks the two agree on 400 geometries, 67 of them a match.
  - Negative-tested: forcing the prepared answer to false gives "67 expected, 0 found".

## 5. Help (2026-12-16)

- Two new patches: `HowTo Compare two geometries` (Equals, EqualsExact, Normalize) and
  `HowTo Turn the rings of a polygon` (IsCCW, Orient, IsClosed, IsRing). Each has one introduction and no notes.
- New cells were appended at the bottom of three hand-arranged patches. Nothing there was moved.
  - `HowTo Test how geometries relate`: Relate (Pattern), ContainsProperly.
  - `HowTo Inspect a geometry`: Dimension and MinimumClearance, reading the patch's `geometry`
    slot as its other rows do.
  - `HowTo Work with Z`: HasZ.
- Checks:
  - `vvvvc`: every new call is wired, read in the C#; no `default(`.
  - Test-Patches: 65 pass, 3 negative tests fail as they must.
  - Test-VLPatch: 111 of 111 nodes open a help patch on F1.
  - Pictures taken with `-Update` for the five patches, and looked at. The values are right.
- vvvv hides the version in parentheses on a node's face: `Relate (Pattern)` reads `Relate`. Its
  readout is labelled `Relate (Pattern)` so the two can be told apart.
- Not done:
  - (done in the next commit: the Explanation lists the 12, in two sections with a Low flag each)
  - F1 not pressed by hand;
  - the full picture suite not run, only the five patches.
