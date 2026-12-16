using System;
using System.Collections;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Globalization;
using System.Linq;
using System.Reflection;
using NetTopologySuite.Features;
using NetTopologySuite.Geometries;
using NetTopologySuite.Index.Strtree;
using NetTopologySuite.IO;
using Stride.Core.Mathematics;
using VL.Core;
using Xunit;

using NtsCoordinate = NetTopologySuite.Geometries.Coordinate;

namespace VL.NetTopologySuite.Tests;

// Every input pin, changed from a base value to another, must change what comes out: the result
// or another output (2026-12-12, carried from VL.Mapsui's PinSensitivityTests with PinCoverageTests).
// A pin read and never applied fails here. It does NOT say the change is the right one - each
// node's own test file does that. Each observation calls the node afresh (a new instance for a
// process node), so one case cannot leak into the next.
//
// How a case is built: every input gets a BASE value (Base below: a per-pin override, else the
// pin's own default, else a value by type), the node runs, its outputs are printed (Print); then
// the one pin gets its ALTERNATIVE (Alt) and the node runs again. The two prints must differ.
public class PinSensitivityTests
{
    // ---- values --------------------------------------------------------------------------------

    static readonly WKTReader Reader = new();
    static Geometry G(string wkt) => Reader.Read(wkt);
    static NtsCoordinate C(double x, double y) => new(x, y);

    static readonly Geometry SquareA = G("POLYGON ((0 0, 4 0, 4 4, 0 4, 0 0))");
    static readonly Geometry SquareB = G("POLYGON ((2 2, 6 2, 6 6, 2 6, 2 2))");
    static readonly Geometry FarSquare = G("POLYGON ((20 20, 24 20, 24 24, 20 24, 20 20))");
    static readonly Geometry BigSquare = G("POLYGON ((-10 -10, 20 -10, 20 20, -10 20, -10 -10))");
    static readonly Geometry Line = G("LINESTRING (0 0, 10 0, 10 10)");
    static readonly Geometry Wavy = G("LINESTRING (0 0, 1 0.1, 2 0, 3 0.1, 4 0, 5 0.1, 6 0)");
    static readonly Geometry Bowtie = G("POLYGON ((0 0, 4 4, 4 0, 0 4, 0 0))");
    static readonly Geometry Crossing = G("LINESTRING (-1 2, 5 2)");
    static readonly Geometry Touching = G("POLYGON ((4 0, 8 0, 8 4, 4 4, 4 0))");
    static readonly Geometry Inside = G("POINT (1 1)");

    static ImmutableDictionary<string, object> Attrs(string name) =>
        ImmutableDictionary<string, object>.Empty.Add("name", name);

    static readonly GeometryFactory Srid4326 = GeometryNodes.GeometryFactory(4326);

    static SkiaSharp.SKPath CirclePath(float r) { var p = new SkiaSharp.SKPath(); p.AddCircle(0, 0, r); return p; }
    static SkiaSharp.SKPath SquarePath(float s) { var p = new SkiaSharp.SKPath(); p.AddRect(new SkiaSharp.SKRect(0, 0, s, s)); return p; }
    static VL.Lib.Collections.Spread<VL.Lib.Collections.Spread<Vector2>> Rings(float x, float y, float s) =>
        VL.Lib.Collections.Spread.Create(VL.Lib.Collections.Spread.Create(new Vector2(x, y), new Vector2(x + s, y), new Vector2(x + s, y + s), new Vector2(x, y + s)));

    static Network Streets(params string[] wkts)
    {
        var node = new NetworkNode();
        return node.Update(wkts.Select(G).ToArray(), out _, out _, out _)!;
    }

    static STRtree<Geometry> Index(params Geometry[] geometries) =>
        new SpatialIndexNode().Update(geometries, out _, out _)!;

    // A per-pin base value, where the pin's default or the type's would not let the alternative show.
    static readonly Dictionary<string, Func<object?>> Base = new()
    {
        ["Feature.geometry"] = () => SquareA,
        ["Feature.attributes"] = () => Attrs("A"),
        ["GetAttribute.feature"] = () => FeatureNodes.Feature(SquareA, Attrs("A")),
        ["Split.feature"] = () => FeatureNodes.Feature(SquareA, Attrs("A")),
        ["GeometryEditor.wkt"] = () => "POINT (1 2)",
        ["Interpolate.line"] = () => Line,
        ["Locate.line"] = () => Line,
        ["Locate.point"] = () => G("POINT (5 0)"),
        ["Substring.line"] = () => Line,
        ["Simplify.geometry"] = () => GeometryNodes.Circle(C(0, 0), 1),
        ["Simplify.tolerance"] = () => 5.0,
        ["Densify.geometry"] = () => Line,
        ["Densify.spacing"] = () => 0.0,
        ["Buffer.geometry"] = () => Line,
        ["Buffer.distance"] = () => 1.0,
        ["ConcaveHull.geometry"] = () => G("MULTIPOINT ((0 0), (10 0), (10 10), (0 10), (5 5), (5 1), (1 5), (9 5), (5 9), (2 2), (8 8))"),
        ["Polygonize.lines"] = () => new[] { G("LINESTRING (0 1, 3 1)"), G("LINESTRING (0 2, 3 2)"), G("LINESTRING (1 0, 1 3)"), G("LINESTRING (2 0, 2 3)") },
        ["LineMerge.pieces"] = () => new[] { G("LINESTRING (0 0, 1 0)"), G("LINESTRING (2 0, 1 0)") },
        ["Split (Geometry).geometry"] = () => SquareA,
        ["Split (Geometry).blade"] = () => Crossing,
        ["MaximumInscribedCircle.geometry"] = () => G("POLYGON ((0 0, 10 0, 10 2, 2 2, 2 8, 10 8, 10 10, 0 10, 0 0))"),
        ["MaximumInscribedCircle.tolerance"] = () => 0.0,
        ["Voronoi.points"] = () => G("MULTIPOINT ((1 1), (4 2), (2 5))"),
        ["Query.index"] = () => Index(SquareA, FarSquare),
        ["Query.searchGeometry"] = () => Inside,
        ["Query.predicate"] = () => SpatialPredicate.None,
        ["Nearest.index"] = () => Index(SquareA, FarSquare),
        ["Nearest.searchGeometry"] = () => G("POINT (10 10)"),
        ["Nearest.count"] = () => 1,
        ["Nearest.maxDistance"] = () => 0.0,
        ["SpatialIndex.geometries"] = () => new[] { SquareA },
        ["Network.lineStrings"] = () => new[] { G("LINESTRING (0 0, 10 0)") },
        ["ShortestPath.network"] = () => Streets("LINESTRING (0 0, 10 0)", "LINESTRING (10 0, 10 10)"),
        ["ShortestPath.from"] = () => GeometryNodes.Coordinate(0, 1),
        ["ShortestPath.to"] = () => GeometryNodes.Coordinate(10, 10),
        ["ShortestPath.maxSnapDistance"] = () => double.PositiveInfinity,
        ["Polygon.shell"] = () => GeometryNodes.LinearRing([C(0, 0), C(10, 0), C(10, 10), C(0, 10)]),
        ["Polygon.holes"] = () => null,
        ["MultiPoint.points"] = () => new[] { GeometryNodes.Point(C(0, 0)) },
        ["MultiLineString.lineStrings"] = () => new[] { (LineString)Line },
        ["MultiPolygon.polygons"] = () => new[] { (Polygon)SquareA },
        ["GeometryCollection.geometries"] = () => new[] { SquareA },
        ["Union (Spread).geometries"] = () => new[] { SquareA },
        ["RandomPoints.area"] = () => SquareA,
        ["IsValid.geometry"] = () => Bowtie,
        ["MakeValid.geometry"] = () => Bowtie,
        ["IsSimple.geometry"] = () => G("LINESTRING (0 0, 4 4, 4 0, 0 4)"),
        ["EqualsExact.b"] = () => G("POLYGON ((0 0, 4 0, 4 4.1, 0 4, 0 0))"),
        ["Relate (Pattern).pattern"] = () => "T*F**F***",
        ["Boundary.geometry"] = () => SquareA,
        ["Rotate.center"] = () => null,
        ["Rotate.rotation"] = () => 0.25,
        ["Scale.center"] = () => null,
        ["Scale.x"] = () => 2.0,
        ["Scale.y"] = () => 2.0,
        ["ToWKT.geometry"] = () => G("POINT Z (1 2 3)"),
        ["ToWKB.geometry"] = () => GeometryNodes.SetSRID(G("POINT Z (1 2 3)"), 4326),
        ["ToWKB (Hex).geometry"] = () => GeometryNodes.SetSRID(G("POINT Z (1 2 3)"), 4326),
        ["FromWKT.wkt"] = () => "POINT (1 2)",
        ["FromWKB.wkb"] = () => IONodes.ToWKB(G("POINT (1 2)")),
        ["FromWKB (Hex).hex"] = () => IONodes.ToWKBHex(G("POINT (1 2)")),
        ["FeatureRows.attributes"] = () => Attrs("A").Add("b", 2).Add("c", 3).Add("d", 4).Add("e", 5),
        ["FeatureRows.depth"] = () => 0,
        ["ViewFrame.geometry"] = () => SquareA,
        // The predicates: A and B overlap; each alternative flips the answer.
        ["Within.a"] = () => Inside,
        ["Within.b"] = () => SquareA,
        ["CoveredBy.a"] = () => Inside,
        ["CoveredBy.b"] = () => SquareA,
        ["Crosses.a"] = () => Crossing,
        ["Crosses.b"] = () => SquareA,
        ["Touches.a"] = () => Touching,
        ["Touches.b"] = () => SquareA,
        ["NearestPoints.b"] = () => FarSquare,
        ["Distance.b"] = () => FarSquare,
        ["IsWithinDistance.b"] = () => FarSquare,
        // The bridge: a circle, so Tolerance shows; rings for Polygon (FromVector2).
        ["FromSKPath.path"] = () => CirclePath(10),
        ["FromSKPath (Lines).path"] = () => CirclePath(10),
        ["Polygon (FromVector2).rings"] = () => Rings(0, 0, 4),
    };

    // The value each pin is changed to.
    static readonly Dictionary<string, Func<object?>> Alt = new()
    {
        // NetTopologySuite.Feature
        ["Feature.geometry"] = () => SquareB,
        ["Feature.attributes"] = () => Attrs("B"),
        ["GetAttribute.feature"] = () => FeatureNodes.Feature(SquareA, Attrs("B")),
        ["GetAttribute.name"] = () => "other",
        ["Split.feature"] = () => FeatureNodes.Feature(SquareB, Attrs("A")),

        // NetTopologySuite.Geometry: creation
        ["Coordinate.x"] = () => 5.0,
        ["Coordinate.y"] = () => 5.0,
        ["CoordinateZ.x"] = () => 5.0,
        ["CoordinateZ.y"] = () => 5.0,
        ["CoordinateZ.z"] = () => 5.0,
        ["Coordinate (FromVector2).vector"] = () => new Vector2(3, 4),
        ["Split.coordinate"] = () => new CoordinateZ(7, 8, 9),
        ["GeometryFactory.srid"] = () => 4326,
        ["Point.coordinate"] = () => C(9, 9),
        ["Point.factory"] = () => Srid4326,
        ["LineString.coordinates"] = () => new[] { C(0, 0), C(5, 5) },
        ["LineString.factory"] = () => Srid4326,
        ["LinearRing.coordinates"] = () => new[] { C(0, 0), C(5, 0), C(5, 5), C(0, 0) },
        ["LinearRing.factory"] = () => Srid4326,
        ["Polygon.shell"] = () => GeometryNodes.LinearRing([C(0, 0), C(20, 0), C(20, 20), C(0, 20)]),
        ["Polygon.holes"] = () => new[] { GeometryNodes.LinearRing([C(2, 2), C(4, 2), C(4, 4), C(2, 4)]) },
        ["Polygon.factory"] = () => Srid4326,
        ["MultiPoint.points"] = () => new[] { GeometryNodes.Point(C(0, 0)), GeometryNodes.Point(C(1, 1)) },
        ["MultiPoint.factory"] = () => Srid4326,
        ["MultiLineString.lineStrings"] = () => new[] { (LineString)Line, (LineString)Crossing },
        ["MultiLineString.factory"] = () => Srid4326,
        ["MultiPolygon.polygons"] = () => new[] { (Polygon)SquareA, (Polygon)FarSquare },
        ["MultiPolygon.factory"] = () => Srid4326,
        ["GeometryCollection.geometries"] = () => new[] { SquareA, Line },
        ["GeometryCollection.factory"] = () => Srid4326,
        ["GeometryEditor.wkt"] = () => "POINT (3 4)",
        ["GeometryEditor.srid"] = () => 4326,
        ["FromSKPath.path"] = () => SquarePath(5),
        ["FromSKPath.tolerance"] = () => 2.0,
        ["FromSKPath.factory"] = () => Srid4326,
        ["FromSKPath (Lines).path"] = () => SquarePath(5),
        ["FromSKPath (Lines).tolerance"] = () => 2.0,
        ["FromSKPath (Lines).factory"] = () => Srid4326,
        ["ToSKPath.geometry"] = () => SquareB,
        ["Polygon (FromVector2).rings"] = () => Rings(1, 1, 6),
        ["Polygon (FromVector2).factory"] = () => Srid4326,

        // NetTopologySuite.Geometry: shapes
        ["Rectangle.position"] = () => C(9, 9),
        ["Rectangle.width"] = () => 3.0,
        ["Rectangle.height"] = () => 3.0,
        ["Rectangle.anchor"] = () => VL.Lib.Mathematics.RectangleAnchor.TopLeft,
        ["Rectangle.factory"] = () => Srid4326,
        ["Rectangle (Join Points).cornerA"] = () => C(-1, -1),
        ["Rectangle (Join Points).cornerB"] = () => C(9, 9),
        ["Rectangle (Join Points).factory"] = () => Srid4326,
        ["Circle.position"] = () => C(9, 9),
        ["Circle.radius"] = () => 2.0,
        ["Circle.resolution"] = () => 8,
        ["Circle.factory"] = () => Srid4326,
        ["Ellipse.position"] = () => C(9, 9),
        ["Ellipse.width"] = () => 3.0,
        ["Ellipse.height"] = () => 3.0,
        ["Ellipse.resolution"] = () => 8,
        ["Ellipse.factory"] = () => Srid4326,
        ["RegularPolygon.position"] = () => C(9, 9),
        ["RegularPolygon.radius"] = () => 2.0,
        ["RegularPolygon.sides"] = () => 3,
        ["RegularPolygon.rotation"] = () => 0.1,
        ["RegularPolygon.factory"] = () => Srid4326,
        ["Arc.position"] = () => C(9, 9),
        ["Arc.radius"] = () => 2.0,
        ["Arc.start"] = () => 0.5,
        ["Arc.sweep"] = () => 0.5,
        ["Arc.resolution"] = () => 8,
        ["Arc.factory"] = () => Srid4326,
        ["Sector.position"] = () => C(9, 9),
        ["Sector.radius"] = () => 2.0,
        ["Sector.start"] = () => 0.5,
        ["Sector.sweep"] = () => 0.5,
        ["Sector.resolution"] = () => 8,
        ["Sector.factory"] = () => Srid4326,

        // NetTopologySuite.Geometry: inspection (one geometry in)
        ["GeometryType.geometry"] = () => Line,
        ["IsEmpty.geometry"] = () => G("POLYGON EMPTY"),
        ["SRID.geometry"] = () => GeometryNodes.SetSRID(SquareA, 4326),
        ["SetSRID.geometry"] = () => SquareB,
        ["SetSRID.srid"] = () => 4326,
        ["IsValid.geometry"] = () => SquareA,
        ["IsSimple.geometry"] = () => Line,
        ["Area.geometry"] = () => SquareB.Union(SquareA),
        ["Length.geometry"] = () => Line,
        ["Centroid.geometry"] = () => SquareB,
        ["InteriorPoint.geometry"] = () => SquareB,
        ["Bounds.geometry"] = () => SquareB,
        ["Envelope.geometry"] = () => SquareB,
        ["NumPoints.geometry"] = () => Line,
        ["Vertices.geometry"] = () => SquareB,
        ["Coordinates.geometry"] = () => SquareB,
        ["Geometries.geometry"] = () => G("MULTIPOINT ((0 0), (1 1))"),
        ["Outlines.geometry"] = () => SquareB,
        ["Boundary.geometry"] = () => Line,

        // NetTopologySuite.Index
        ["SpatialIndex.geometries"] = () => new[] { SquareA, FarSquare },
        ["Query.index"] = () => Index(SquareB, FarSquare),
        ["Query.searchGeometry"] = () => G("POINT (21 21)"),
        ["Query.predicate"] = () => SpatialPredicate.Contains,
        ["Nearest.index"] = () => Index(SquareB, FarSquare),
        ["Nearest.searchGeometry"] = () => G("POINT (19 19)"),
        ["Nearest.count"] = () => 2,
        ["Nearest.maxDistance"] = () => 5.0,

        // NetTopologySuite.IO
        ["FromWKT.wkt"] = () => "POINT (3 4)",
        ["FromWKT.factory"] = () => Srid4326,
        ["FromWKB.wkb"] = () => IONodes.ToWKB(G("POINT (3 4)")),
        ["FromWKB.factory"] = () => Srid4326,
        ["FromWKB (Hex).hex"] = () => IONodes.ToWKBHex(G("POINT (3 4)")),
        ["FromWKB (Hex).factory"] = () => Srid4326,
        ["ToWKT.geometry"] = () => G("POINT (5 6)"),
        ["ToWKT.includeZ"] = () => true,
        ["ToWKB.geometry"] = () => G("POINT (5 6)"),
        ["ToWKB.includeSRID"] = () => true,
        ["ToWKB.includeZ"] = () => true,
        ["ToWKB (Hex).geometry"] = () => G("POINT (5 6)"),
        ["ToWKB (Hex).includeSRID"] = () => true,
        ["ToWKB (Hex).includeZ"] = () => true,

        // NetTopologySuite.Network
        ["Network.lineStrings"] = () => new[] { G("LINESTRING (0 0, 10 0)"), G("LINESTRING (10 0, 10 10)") },
        ["ShortestPath.network"] = () => Streets("LINESTRING (0 0, 0 10)", "LINESTRING (0 10, 10 10)"),
        ["ShortestPath.from"] = () => GeometryNodes.Coordinate(10, 0),
        ["ShortestPath.to"] = () => GeometryNodes.Coordinate(10, 0),
        ["ShortestPath.maxSnapDistance"] = () => 0.5,

        // NetTopologySuite.Operation: one geometry in
        ["Buffer.geometry"] = () => Crossing,
        ["Buffer.distance"] = () => 2.0,
        ["Buffer.segments"] = () => 2,
        ["ConvexHull.geometry"] = () => SquareB,
        ["Reverse.geometry"] = () => SquareB,
        ["Simplify.geometry"] = () => Line,
        ["Simplify.tolerance"] = () => 0.0,
        ["Simplify.preserveTopology"] = () => false,
        ["Densify.geometry"] = () => Crossing,
        ["Densify.spacing"] = () => 1.0,
        ["MakeValid.geometry"] = () => SquareA,
        ["ConcaveHull.geometry"] = () => SquareB,
        ["ConcaveHull.ratio"] = () => 1.0,
        ["ConcaveHull.allowHoles"] = () => true,
        ["MinimumBoundingCircle.geometry"] = () => SquareB,
        ["Polygonize.lines"] = () => new[] { G("LINESTRING (0 0, 4 0)"), G("LINESTRING (4 0, 4 3)"), G("LINESTRING (4 3, 0 3)"), G("LINESTRING (0 3, 0 0)") },
        ["LineMerge.pieces"] = () => new[] { G("LINESTRING (0 0, 1 0)"), G("LINESTRING (2 0, 1 0)"), G("LINESTRING (2 0, 3 1)") },
        ["Split (Geometry).geometry"] = () => BigSquare,
        ["Split (Geometry).blade"] = () => G("LINESTRING (1 -1, 1 5)"),
        ["MaximumInscribedCircle.geometry"] = () => SquareB,
        ["MaximumInscribedCircle.tolerance"] = () => 3.0,
        ["Voronoi.points"] = () => G("MULTIPOINT ((1 1), (4 2), (2 6))"),
        ["Voronoi.area"] = () => SquareB,
        // Step 4 (2026-12-12)
        ["Triangulate.geometry"] = () => BigSquare,
        ["Delaunay.points"] = () => G("MULTIPOINT ((0 0), (5 0), (0 5), (6 6))"),
        ["Transform (Matrix).geometry"] = () => SquareB,
        ["Transform (Matrix).transformation"] = () => Matrix.Translation(1, 2, 0),
        ["SetCoordinates.geometry"] = () => Line,
        ["SetCoordinates.coordinates"] = () => new[] { C(1, 1) },
        ["OffsetCurve.geometry"] = () => Line,
        ["OffsetCurve.distance"] = () => 1.0,
        ["RandomPoints.area"] = () => FarSquare,
        ["RandomPoints.count"] = () => 3,
        ["RandomPoints.seed"] = () => 7,
        ["Translate.geometry"] = () => SquareB,
        ["Translate.x"] = () => 1.0,
        ["Translate.y"] = () => 1.0,
        ["Rotate.geometry"] = () => SquareB,
        ["Rotate.rotation"] = () => 0.1,
        ["Rotate.center"] = () => C(-5, -5),
        ["Scale.geometry"] = () => SquareB,
        ["Scale.x"] = () => 3.0,
        ["Scale.y"] = () => 3.0,
        ["Scale.center"] = () => C(-5, -5),
        ["Interpolate.line"] = () => Crossing,
        ["Interpolate.position"] = () => 0.25,
        ["Locate.line"] = () => Crossing,
        ["Locate.point"] = () => G("POINT (10 5)"),
        ["Substring.line"] = () => Crossing,
        ["Substring.start"] = () => 0.25,
        ["Substring.end"] = () => 0.75,
        ["Union (Spread).geometries"] = () => new[] { SquareA, SquareB },

        // NetTopologySuite.Operation: two geometries in
        ["Intersection.a"] = () => BigSquare,
        ["Intersection.b"] = () => FarSquare,
        ["Union.a"] = () => FarSquare,
        ["Union.b"] = () => FarSquare,
        ["Difference.a"] = () => FarSquare,
        ["Difference.b"] = () => FarSquare,
        ["SymmetricDifference.a"] = () => FarSquare,
        ["SymmetricDifference.b"] = () => FarSquare,
        ["Distance.a"] = () => BigSquare,
        ["Distance.b"] = () => SquareA,
        ["NearestPoints.a"] = () => BigSquare,
        ["NearestPoints.b"] = () => G("POINT (30 30)"),
        ["IsWithinDistance.a"] = () => BigSquare,
        ["IsWithinDistance.b"] = () => SquareA,
        ["IsWithinDistance.distance"] = () => 100.0,
        ["Intersects.a"] = () => FarSquare,
        ["Intersects.b"] = () => FarSquare,
        ["Contains.a"] = () => BigSquare,
        ["Contains.b"] = () => Inside,
        ["Within.a"] = () => FarSquare,
        ["Within.b"] = () => FarSquare,
        ["Touches.a"] = () => FarSquare,
        ["Touches.b"] = () => SquareB,
        ["Crosses.a"] = () => FarSquare,
        ["Crosses.b"] = () => FarSquare,
        ["Overlaps.a"] = () => FarSquare,
        ["Overlaps.b"] = () => FarSquare,
        ["Covers.a"] = () => BigSquare,
        ["Covers.b"] = () => Inside,
        ["CoveredBy.a"] = () => FarSquare,
        ["CoveredBy.b"] = () => FarSquare,
        ["Relate.a"] = () => FarSquare,
        ["Relate.b"] = () => FarSquare,

        // ROADMAP step 5 (2026-12-16): the Geometry members, wrapped
        ["Equals.a"] = () => SquareB,
        ["Equals.b"] = () => SquareA,
        ["EqualsExact.a"] = () => G("POLYGON ((0 0, 4 0, 4 4.1, 0 4, 0 0))"),
        ["EqualsExact.b"] = () => SquareA,
        ["EqualsExact.tolerance"] = () => 0.5,
        ["Relate (Pattern).a"] = () => G("POINT (3 3)"),
        ["Relate (Pattern).b"] = () => BigSquare,
        ["Relate (Pattern).pattern"] = () => "T********",
        ["ContainsProperly.a"] = () => BigSquare,
        ["ContainsProperly.b"] = () => Inside,
        ["Normalize.geometry"] = () => SquareB,
        ["Orient.geometry"] = () => SquareB,
        ["Orient.clockwise"] = () => true,
        ["IsClosed.geometry"] = () => G("LINESTRING (0 0, 1 0, 1 1, 0 0)"),
        ["IsRing.geometry"] = () => G("LINESTRING (0 0, 1 0, 1 1, 0 0)"),
        ["IsCCW.geometry"] = () => G("POLYGON ((0 0, 0 4, 4 4, 4 0, 0 0))"),
        ["HasZ.geometry"] = () => G("POINT Z (1 2 3)"),
        ["Dimension.geometry"] = () => Line,
        ["MinimumClearance.geometry"] = () => Line,

        // NetTopologySuite.Viewer (hidden, the HDE companion's)
        ["FeatureRows.attributes"] = () => Attrs("B"),
        ["FeatureRows.depth"] = () => FeatureRowsNode.FirstNestedDepth,
        ["ViewFrame.geometry"] = () => G("POLYGON ((0 0, 400 0, 400 400, 0 400, 0 0))"),
    };

    // Pins with no case here, each with the reason and where they are covered instead.
    public static readonly Dictionary<string, string> Exempt = new()
    {
        ["GeometryFill.geometry"] = "an ILayer drawn only by VL.Skia in the editor: GeometryFillTests checks the paths it builds",
        ["GeometryFill.color"] = "an ILayer drawn only by VL.Skia in the editor: GeometryFillTests checks the paths it builds",
        ["GeometryEditorWindow.selection"] = "the editor's selection, only in vvvv: SketchSessionTests and SketchViewTests cover the window",
    };

    public static Func<object?>? Case(string pin) => Alt.TryGetValue(pin, out var alt) ? alt : null;

    // ---- running a node ------------------------------------------------------------------------

    static object? BaseValue(NodeScan.Node node, ParameterInfo p)
    {
        if (Base.TryGetValue($"{node.Name}.{p.Name}", out var b)) return b();
        if (p.HasDefaultValue && p.DefaultValue is not null) return p.DefaultValue;
        var t = p.ParameterType;
        if (t == typeof(GeometryFactory)) return null;
        if (typeof(Geometry).IsAssignableFrom(t)) return p.Name == "b" ? SquareB : SquareA;
        if (t == typeof(NtsCoordinate)) return C(1, 2);
        if (t == typeof(string)) return "name";
        if (t == typeof(IEnumerable<NtsCoordinate>)) return new[] { C(0, 0), C(10, 0), C(10, 10), C(0, 10) };
        if (t.IsValueType) return Activator.CreateInstance(t);
        throw new InvalidOperationException($"{node}: no base value for {p.Name} ({t.Name})");
    }

    static string Run(NodeScan.Node node, string? pin, Func<object?>? alt)
    {
        var ps = node.Method.GetParameters();
        var args = ps.Select(p => p.IsOut ? null : (p.Name == pin ? alt!() : BaseValue(node, p))).ToArray();
        object? target = null;
        if (node.IsProcess)
        {
            var type = node.Method.DeclaringType!;
            // GeometryEditor takes a NodeContext, which needs vvvv's app host; its internal
            // constructor makes one that sits in no document.
            target = Activator.CreateInstance(type, nonPublic: true);
        }
        var result = node.Method.Invoke(target, args);
        (target as IDisposable)?.Dispose();
        var outs = ps.Select((p, i) => p.IsOut ? $"{p.Name}={Print(args[i])}" : null).Where(s => s is not null);
        return string.Join(" | ", outs.Prepend($"result={Print(result)}"));
    }

    static readonly WKTWriter Writer = new(4);

    static string Print(object? v) => v switch
    {
        null => "null",
        Geometry g => $"{g.SRID}:{Writer.Write(g)}",
        NtsCoordinate c => string.Create(CultureInfo.InvariantCulture, $"({c.X:R} {c.Y:R} {c.Z:R})"),
        string s => s,
        byte[] bytes => Convert.ToHexString(bytes),
        SkiaSharp.SKPath path => path.ToSvgPathData(),
        IFeature f => $"{Print(f.Geometry)} {string.Join(",", f.Attributes.GetNames().Select(n => $"{n}={f.Attributes[n]}"))}",
        STRtree<Geometry> tree => $"tree:{tree.Count}:{Print(tree.Query(new Envelope(-1e9, 1e9, -1e9, 1e9)))}",
        Network => "network",
        IFormattable f => f.ToString(null, CultureInfo.InvariantCulture),
        IEnumerable e => "[" + string.Join(", ", e.Cast<object?>().Select(Print)) + "]",
        _ => v.ToString() ?? "",
    };

    // ---- the tests -----------------------------------------------------------------------------

    public static IEnumerable<object[]> Pins() =>
        NodeScan.Nodes().SelectMany(n => n.Inputs.Select(p => new object[] { $"{n.Name}.{p.Name}" })).Distinct(new PinComparer());

    sealed class PinComparer : IEqualityComparer<object[]>
    {
        public bool Equals(object[]? a, object[]? b) => Equals(a?[0], b?[0]);
        public int GetHashCode(object[] o) => o[0].GetHashCode();
    }

    [Theory]
    [MemberData(nameof(Pins))]
    public void Changing_the_pin_changes_an_output(string pin)
    {
        if (Exempt.ContainsKey(pin)) return;
        var alt = Case(pin);
        Assert.True(alt is not null, $"{pin}: no case (add an Alt, or an Exempt with the reason)");

        var nodeName = pin[..pin.LastIndexOf('.')];
        var paramName = pin[(pin.LastIndexOf('.') + 1)..];
        var node = NodeScan.Nodes().Single(n => n.Name == nodeName && n.Inputs.Any(p => p.Name == paramName));

        var before = Run(node, null, null);
        var after = Run(node, paramName, alt);
        Assert.True(before != after, $"{pin}: the output did not change\n  {before}");
    }
}
