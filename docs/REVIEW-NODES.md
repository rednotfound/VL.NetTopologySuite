# Node review against the vvvv-node-design skill (2026-12-12)

Every node of the package, read from the built assembly (`test\...\NodeScan.cs`, the same scan
VL.Mapsui uses) and held against the skill's rules: one job, no hidden effects (1a); static or
process node (2); category and name (3); pins, order, units, types (4); defaults (5); outputs and
change detection (6); tooltips (7). Done right after the move to vvvv 8.0, before new nodes.

84 public nodes in six categories plus four hidden viewer nodes (`NetTopologySuite.Viewer`).

## What already holds

| Rule | State |
|---|---|
| 1a One job, no hidden effects | Holds. No node changes anything but its output. `GeometryEditor` writes its own `WKT` pin, which is its job and visible. `SetSRID` labels and moves nothing. The two services (`ICrsCatalog`, `IBasemap`) are offered by VL.PROJ / VL.Mapsui and only read here. What another library reads from our output: Mapsui reads a geometry's SRID, which is the geometry's own label, documented on `SetSRID`. |
| 2 Static or process | Holds. Only `SpatialIndex`, `Network`, `GeometryEditor` (and the hidden viewer nodes) hold state; all are process nodes, built in Create (checked by `Compile-HelpPatches`). No node fetches, opens a file or a device. |
| 3 Category, name | Holds. Full library name, six domain topics, `FromWKT`/`ToWKT`, `FromWKB (Hex)`, `Rectangle (Join Points)`, `Union (Spread)`. One exception below (`Nearest Points`). |
| 4 Enabled, Trigger | Nothing here fetches or acts on an edge, so no node needs either. |
| 4 Angles | In cycles everywhere: `Rotate`, `RegularPolygon`, `Arc`, `Sector`. |
| 4 Positions | `Coordinate` (double) for every position in map units, `RectangleAnchor` an enum, `Vector2` only where it comes from the screen (`Coordinate (FromVector2)`). |
| 4 Same name in and out | None. |
| 4 Output names | Fluent nodes output `Output`, the rest `Result` (checked by every help patch compile). |
| 5 Defaults | Every node does the obvious thing unconnected: empty in, empty out; `Buffer` 0, `Simplify` 0, `Densify` 0 change nothing, because no non-zero distance is right in both degrees and metres. |
| 6 Never throws, never null | Held by `ReviewRegressionTests` since the 2026-11-14 review. |
| 7 Tooltips | `NodeDocsTests` green. |

## Findings

### A. Kept links, done in this round

| # | Node | Finding | Change |
|---|---|---|---|
| A1 | `FromWKT`, `FromWKB`, `FromWKB (Hex)` | Section 6: a failure is `Success` + `Error Message`, the last two outputs. They had `Success` alone, so a patch could not say *why* text did not parse. | Add `Error Message`: empty on success and on empty input; else the reader's one-line reason. |
| A2 | `Coordinates`, `Geometries`, `Outlines`, `Query` | Outputs were `IReadOnlyList<T>`. An IOBox on them printed `System.Collections.Generic.List'1[...]` instead of the items (ROADMAP, 2026-11-07, "a small, separate change, noted here rather than slipped in"). VL's own output type is `Spread<T>`; tonfilm's rule: outputs as concrete as possible. | Return `Spread<T>`. A `Spread<T>` links wherever the list did (it is an `IReadOnlyList<T>`); the help compile proves it. |
| A3 | `Circle`, `Ellipse`, `Arc`, `Sector` | Section 1: five or six inputs; `Resolution` is a choice almost nobody makes. | `Resolution` becomes an optional pin (`PinVisibility.Optional`), as VL.Mapsui's `Map` limits. A saved patch that shows the pin keeps it. |
| A4 | `FeatureNodes` category summary | Said "turns a table into attributes": `Attributes (Join)` was removed on 2026-11-07. | Tooltip corrected. |
| A5 | the whole assembly | The rules lived only in the skill. VL.Mapsui drifted a week after writing them. | `NodeShapeTests`: Enabled/Trigger last, Success+Error Message as the last pair, no input and output of one name, angle pins say "cycles", the node count pinned. `PinCoverageTests`: every input pin has a case. |

### B. Would drop links or change behaviour: decided by the maintainer 2026-12-12, all four as recommended

| # | Node | Finding | Recommendation |
|---|---|---|---|
| B1 | `Nearest Points` | The only node name with a space where the words are not a version: every other is one PascalCase word (`IsWithinDistance`, `MinimumBoundingCircle`, `GeometryType`). The NodeBrowser finds it either way. | Rename to `NearestPoints`. Breaks the node in saved patches: 2 help patches here, VL.Overworld's Tutorial 1.4. |
| B2 | `ShortestPath` `From`, `To` | Take a `Point`; the family's rule (2026-12-12) is that a position is one `Coordinate`, and `Rotate`/`Scale` `Center` here already take one. | Retype to `Coordinate`. Breaks those two links in saved patches: 2 help patches here, 3 in VL.Overworld (Tutorial 6.1, two Prompts). Or keep, written as a decision: a Point is what a pick or a geometry gives. |
| B3 | `SpatialIndex`, `Network` | Section 6: identity is the change signal, and every static node upstream hands out new objects each frame, so an index fed straight from `FromWKT` rebuilds every frame. The help puts a `Cache` region in between. ROADMAP already has the candidate: reference check first, then `EqualsExact` before rebuilding. | Do it: no link changes, and the `Cache` region becomes a speed choice instead of a requirement. It changes the documented contract and its tests. |
| B4 | `Rotate`, `RegularPolygon`, `Arc`, `Sector` direction | Counter-clockwise, as NTS, PostGIS `ST_Rotate` and Shapely turn geometry in y-north coordinates. VL.Mapsui's `SymbolStyle (Image)` turns a symbol clockwise (a heading). The same number turns a symbol and its geometry opposite ways. | Keep counter-clockwise for geometry and write the difference down; a symbol's heading and a geometry's rotation are different things. |

What was done, 2026-12-12:

- **B1**: `NearestPoints`. The two help patches here renamed by script; VL.Overworld moves when it takes `0.0.11-alpha` (Tutorial 1.4: replace the node).
- **B2**: `From`/`To` are `Coordinate`; a Coordinate with NaN in X or Y counts as none. `HowTo Find the shortest path` links them straight from the `Coordinate` nodes (the `Point` nodes stay, they draw the two ends). VL.Overworld (Tutorial 6.1, Prompt Grow a town, Prompt Which door) relinks From/To from the Coordinate when it moves to `0.0.11-alpha`: the links drop silently.
- **B3**: `InputSets.SameGeometries`: the same object, or the same type, SRID and every ordinate (X, Y, Z, M - not `EqualsExact`, which compares X and Y only). Equal content keeps the index or network and the objects it was built with, so `Query` hands out the same candidates. Measured in a test: comparing 100,000 points costs less than building their index. The `Cache` region in the two help patches stays, as a saving on `FromWKT`.
- **B4**: kept; `Rotate`'s tooltip and the code comment name the difference from VL.Mapsui's symbol heading.

### C. Looked at, no change

- `Translate`/`Scale` take `X`, `Y` doubles rather than one `Vector2`: they are offsets and factors in map units, where float loses metres on projected coordinates; the skill's one-`Position` rule is about pointer positions.
- `GetAttribute` and `ShortestPath` have `Success`/`Found` without `Error Message`: a missing attribute or an unreachable node is an answer, not a failure (CoreLib's `TryGetValue` has `Success` alone).
- `GeometryType` outputs a string, not an enum: an output, and NTS's own names, compared in a patch with `=`.
- `Feature`'s `Attributes` input is `ImmutableDictionary`: VL's own `Dictionary`.

## Order of work

1. A1-A5 with tests - **done 2026-12-12**: 677 tests (182 input pins each with a case, negative-tested: three pins broken in `src`, exactly three red); 23 help patches compiled with 8.0's `vvvvc`, the generated C# read for every `Spread` output (each still feeds what it fed). Still to see: the drawn IOBoxes (the HDE document reads `Outlines`) in vvvv.
2. B1-B4 - **done 2026-12-12**, above.
