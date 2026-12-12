using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using NetTopologySuite.Geometries;
using NetTopologySuite.IO;
using Stride.Core.Mathematics;
using Xunit;

using NtsCoordinate = NetTopologySuite.Geometries.Coordinate;
using NtsPoint = NetTopologySuite.Geometries.Point;

namespace VL.NetTopologySuite.Tests;

// Step 4 (2026-12-12, docs/DESIGN-SELF-SUFFICIENCY.md): Triangulate, Delaunay, Transform (Matrix),
// SetCoordinates, OffsetCurve. Each test holds one fact measured in the design's probe or one
// decision the maintainer made.
public class SelfSufficiencyTests
{
    static readonly WKTReader Reader = new();
    static Geometry G(string wkt) => Reader.Read(wkt);
    static readonly Geometry Holed = G("POLYGON ((0 0, 10 0, 10 10, 0 10, 0 0), (4 4, 6 4, 6 6, 4 6, 4 4))");

    static Geometry World(string file) =>
        Reader.Read(File.ReadAllText(Path.Combine(WorldHelpDataTests.AssetsFolder(), file)).Trim());

    // ---- Triangulate ---------------------------------------------------------------------------

    [Fact]
    public void Triangulate_covers_the_area_and_leaves_the_hole_empty()
    {
        var triangles = OperationNodes.Triangulate(Holed);
        Assert.Equal(8, triangles.Count);
        Assert.All(triangles, t => Assert.Equal(4, t.NumPoints));   // three corners and the closing one
        Assert.Equal(96, triangles.Sum(t => t.Area), 9);
        Assert.All(triangles, t => Assert.False(t.Intersection(G("POLYGON ((4 4, 6 4, 6 6, 4 6, 4 4))")).Area > 1e-12));
    }

    [Fact]
    public void Triangulate_repairs_a_bowtie_rather_than_failing() // NTS throws on it
    {
        var bowtie = G("POLYGON ((0 0, 4 4, 4 0, 0 4, 0 0))");
        Assert.Equal(OperationNodes.MakeValid(bowtie).Area, OperationNodes.Triangulate(bowtie).Sum(t => t.Area), 9);   // two triangles of 4
        // A polygon with no area made NTS throw OverflowException (RobustnessTests): no triangles.
        Assert.Empty(OperationNodes.Triangulate(G("POLYGON ((0 0, 1 1, 2 2, 0 0))")));
    }

    [Fact]
    public void Triangulate_fills_each_polygon_of_a_multi_and_keeps_the_SRID()
    {
        var two = GeometryNodes.SetSRID(G("MULTIPOLYGON (((0 0, 1 0, 1 1, 0 0)), ((5 5, 6 5, 6 6, 5 6, 5 5)))"), 4326);
        var triangles = OperationNodes.Triangulate(two);
        Assert.Equal(3, triangles.Count);
        Assert.All(triangles, t => Assert.Equal(4326, t.SRID));
    }

    [Fact]
    public void Lines_and_points_give_no_triangles()
    {
        Assert.Empty(OperationNodes.Triangulate(G("LINESTRING (0 0, 5 5)")));
        Assert.Empty(OperationNodes.Triangulate(null));
    }

    [Fact]
    public void Every_country_triangulates_in_good_time()
    {
        var world = World("countries.wkt");
        var sw = Stopwatch.StartNew();
        var triangles = OperationNodes.Triangulate(world);
        sw.Stop();
        Assert.InRange(triangles.Count, 9000, 11000);
        Assert.Equal(1.0, triangles.Sum(t => t.Area) / world.Area, 6);
        Assert.True(sw.ElapsedMilliseconds < 2000, $"{sw.ElapsedMilliseconds} ms");
    }

    // ---- Delaunay ------------------------------------------------------------------------------

    [Fact]
    public void Delaunay_meshes_a_square_and_its_middle_into_four_triangles_and_eight_edges()
    {
        var triangles = OperationNodes.Delaunay(G("MULTIPOINT ((0 0), (10 0), (10 10), (0 10), (5 5))"), out var edges);
        Assert.Equal(4, triangles.Count);
        Assert.Equal(8, edges.NumGeometries);
        Assert.Equal(100, triangles.Sum(t => t.Area), 9);
    }

    [Fact]
    public void Repeated_points_count_once_and_a_straight_row_gives_nothing()
    {
        Assert.Single(OperationNodes.Delaunay(G("MULTIPOINT ((0 0), (0 0), (1 0), (0 1))"), out _));
        Assert.Empty(OperationNodes.Delaunay(G("MULTIPOINT ((0 0), (1 1), (2 2))"), out var edges));
        Assert.NotNull(edges);
    }

    [Fact]
    public void Delaunay_takes_the_vertices_of_any_geometry_and_keeps_the_SRID()
    {
        var triangles = OperationNodes.Delaunay(GeometryNodes.SetSRID(Holed, 3857), out var edges);
        Assert.NotEmpty(triangles);
        Assert.All(triangles, t => Assert.Equal(3857, t.SRID));
        Assert.Equal(3857, edges.SRID);
    }

    [Fact]
    public void The_world_s_cities_mesh_in_good_time()
    {
        var sw = Stopwatch.StartNew();
        var triangles = OperationNodes.Delaunay(World("cities.wkt"), out var edges);
        sw.Stop();
        Assert.InRange(triangles.Count, 14000, 15000);
        Assert.InRange(edges.NumGeometries, 21000, 23000);
        Assert.True(sw.ElapsedMilliseconds < 3000, $"{sw.ElapsedMilliseconds} ms");
    }

    // ---- Transform (Matrix) --------------------------------------------------------------------

    [Fact]
    public void A_matrix_applies_as_VL_applies_it_to_a_vector()
    {
        var m = Matrix.RotationZ(MathF.PI / 2) * Matrix.Translation(10, 0, 0);
        var expected = Vector3.TransformCoordinate(new Vector3(3, 1, 0), m);
        var moved = (NtsPoint)OperationNodes.TransformMatrix(G("POINT Z (3 1 7)"), m);
        Assert.Equal(expected.X, moved.X, 5);
        Assert.Equal(expected.Y, moved.Y, 5);
        Assert.Equal(7, moved.Coordinate.Z);   // Z is left alone
    }

    [Fact]
    public void An_unconnected_matrix_changes_nothing_rather_than_crushing_the_geometry()
        => Assert.True(OperationNodes.TransformMatrix(Holed, default).EqualsExact(Holed));

    [Fact]
    public void Transform_copies_and_keeps_the_SRID()
    {
        var input = GeometryNodes.SetSRID(Holed, 4326);
        var moved = OperationNodes.TransformMatrix(input, Matrix.Translation(1, 0, 0));
        Assert.Equal(4326, moved.SRID);
        Assert.Equal(0, input.Coordinates[0].X);
    }

    // ---- SetCoordinates ------------------------------------------------------------------------

    [Fact]
    public void Coordinates_out_and_back_in_give_the_same_geometry()
    {
        var round = GeometryNodes.SetCoordinates(Holed, GeometryNodes.Coordinates(Holed));
        Assert.True(round.EqualsExact(Holed));
        Assert.True(round.IsValid);
    }

    [Fact]
    public void Each_vertex_moves_in_Coordinates_order_and_the_input_is_untouched()
    {
        var line = G("LINESTRING (0 0, 1 0, 2 0)");
        var moved = GeometryNodes.SetCoordinates(line, GeometryNodes.Coordinates(line).Select(c => new NtsCoordinate(c.X, c.Y + c.X)));
        Assert.Equal("LINESTRING (0 0, 1 1, 2 2)", moved.AsText());
        Assert.Equal(0, line.Coordinates[2].Y);
    }

    [Fact]
    public void Fewer_coordinates_move_only_the_first_vertices_and_extra_ones_are_ignored()
    {
        // The maintainer's question (D2), answered by VL's own rule: a ForEach runs as often as its
        // shortest spread. The geometry cannot shrink, so the rest stays where it was.
        var line = G("LINESTRING (0 0, 1 0, 2 0)");
        Assert.Equal("LINESTRING (5 5, 1 0, 2 0)", GeometryNodes.SetCoordinates(line, new[] { new NtsCoordinate(5, 5) }).AsText());
        var more = Enumerable.Range(0, 10).Select(i => new NtsCoordinate(i, 9));
        Assert.Equal("LINESTRING (0 9, 1 9, 2 9)", GeometryNodes.SetCoordinates(line, more).AsText());
        Assert.Equal("LINESTRING (0 0, 7 7, 2 0)", GeometryNodes.SetCoordinates(line, new NtsCoordinate?[] { null, new(7, 7) }).AsText());
    }

    [Fact]
    public void A_ring_stays_closed_when_only_its_first_vertex_moves_or_its_copies_disagree()
    {
        var square = G("POLYGON ((0 0, 4 0, 4 4, 0 4, 0 0))");
        var one = (Polygon)GeometryNodes.SetCoordinates(square, new[] { new NtsCoordinate(-1, -1) });
        Assert.True(one.Shell.IsClosed);
        Assert.Equal(new NtsCoordinate(-1, -1), one.Shell.Coordinates.Last());
        // Noise gave the first and the closing copy different values: the first wins.
        var noisy = GeometryNodes.Coordinates(square).Select((c, i) => new NtsCoordinate(c.X + i * 0.1, c.Y)).ToArray();
        var ring = (Polygon)GeometryNodes.SetCoordinates(square, noisy);
        Assert.True(ring.Shell.IsClosed);
        Assert.True(ring.IsValid);
    }

    [Fact]
    public void SetCoordinates_reaches_into_holes_and_the_parts_of_a_collection()
    {
        var all = GeometryNodes.Coordinates(Holed).Select(c => new NtsCoordinate(c.X * 2, c.Y * 2));
        Assert.Equal(384, GeometryNodes.SetCoordinates(Holed, all).Area, 9);   // twice as wide: four times the area
        var mixed = G("GEOMETRYCOLLECTION (POINT (1 1), LINESTRING (0 0, 3 3))");
        var shifted = GeometryNodes.SetCoordinates(mixed, GeometryNodes.Coordinates(mixed).Select(c => new NtsCoordinate(c.X + 10, c.Y)));
        Assert.Equal("GEOMETRYCOLLECTION (POINT (11 1), LINESTRING (10 0, 13 3))", shifted.AsText());
    }

    // ---- OffsetCurve ---------------------------------------------------------------------------

    [Fact]
    public void Positive_goes_left_of_the_direction_negative_right()
    {
        var line = G("LINESTRING (0 0, 10 0)");
        Assert.Equal("LINESTRING (0 1, 10 1)", OperationNodes.OffsetCurve(line, 1).AsText());
        Assert.Equal("LINESTRING (0 -1, 10 -1)", OperationNodes.OffsetCurve(line, -1).AsText());
        Assert.True(OperationNodes.OffsetCurve(line, 0).EqualsExact(line));
    }

    [Fact]
    public void A_polygon_gives_its_outline_without_its_holes()   // NTS's rule, said in the tooltip
    {
        var curve = OperationNodes.OffsetCurve(Holed, 1);
        Assert.Equal("LineString", curve.GeometryType);
        Assert.True(curve.EnvelopeInternal.Width > 10);
    }

    [Fact]
    public void OffsetCurve_keeps_the_SRID_and_gives_a_point_an_empty_line()
    {
        Assert.Equal(4326, OperationNodes.OffsetCurve(GeometryNodes.SetSRID(G("LINESTRING (0 0, 1 0)"), 4326), 0.1).SRID);
        Assert.True(OperationNodes.OffsetCurve(G("POINT (1 1)"), 1).IsEmpty);
        Assert.True(OperationNodes.OffsetCurve(G("LINESTRING (0 0, 1 0)"), double.NaN).IsEmpty);
    }
}
