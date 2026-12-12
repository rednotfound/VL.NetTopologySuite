using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using NetTopologySuite.Geometries;
using NetTopologySuite.IO;
using VL.NetTopologySuite;
using Xunit;

namespace VL.NetTopologySuite.Tests;

/// <summary>
/// Step 3 of the ROADMAP, docs/DESIGN-GIS-OPERATIONS.md: Polygonize, LineMerge, Split (Geometry),
/// MaximumInscribedCircle and Voronoi. The cases are the design doc's measurements.
/// </summary>
public class GisOperationTests
{
    static readonly WKTReader Reader = new();
    static Geometry G(string wkt) => Reader.Read(wkt);
    static Geometry Pt(double x, double y) => GeometryNodes.Point(GeometryNodes.Coordinate(x, y));

    // ---- Polygonize ---------------------------------------------------------------------------

    [Fact]
    public void Polygonize_finds_the_block_of_crossing_lines_that_are_not_split()
    {
        // Raw NTS gives 0 polygons here (design doc, section 1); D2: the node splits them first.
        var grid = new[] { G("LINESTRING (0 1, 3 1)"), G("LINESTRING (0 2, 3 2)"), G("LINESTRING (1 0, 1 3)"), G("LINESTRING (2 0, 2 3)") };
        var polygons = OperationNodes.Polygonize(grid, out var leftovers);
        var block = Assert.Single(polygons);
        Assert.Equal(1.0, block.Area, 9);
        Assert.True(block.EqualsTopologically(G("POLYGON ((1 1, 2 1, 2 2, 1 2, 1 1))")));
        Assert.Equal(8, leftovers.NumGeometries);   // the eight dead ends sticking out of the #
    }

    [Fact]
    public void Polygonize_closes_a_block_from_its_four_sides_and_keeps_a_hole()
    {
        var sides = new[] { G("LINESTRING (0 0, 4 0)"), G("LINESTRING (4 0, 4 3)"), G("LINESTRING (4 3, 0 3)"), G("LINESTRING (0 3, 0 0)") };
        Assert.Equal(12.0, Assert.Single(OperationNodes.Polygonize(sides, out var none)).Area, 9);
        Assert.True(none.IsEmpty);

        var withCourtyard = sides.Append(G("LINESTRING (1 1, 2 1, 2 2, 1 2, 1 1)")).ToArray();
        var parts = OperationNodes.Polygonize(withCourtyard, out _);
        Assert.Equal(2, parts.Count);   // the block with a hole, and the courtyard
        Assert.Contains(parts, p => Math.Abs(p.Area - 11.0) < 1e-9 && ((Polygon)p).NumInteriorRings == 1);
    }

    [Fact]
    public void Polygonize_takes_polygons_by_their_outlines_and_copies_coordinates()
    {
        var square = G("POLYGON ((0 0, 4 0, 4 4, 0 4, 0 0))");
        var cut = G("LINESTRING (2 -1, 2 5)");
        var parts = OperationNodes.Polygonize(new[] { square, cut }, out _);
        Assert.Equal(2, parts.Count);
        Assert.All(parts, p => Assert.Equal(8.0, p.Area, 9));
        parts[0].Coordinates[0].X = 99;
        Assert.Equal(0, square.Coordinates[0].X);
    }

    [Fact]
    public void Polygonize_of_nothing_is_empty()
    {
        Assert.Empty(OperationNodes.Polygonize(null, out var l1));
        Assert.True(l1.IsEmpty);
        Assert.Empty(OperationNodes.Polygonize(new Geometry?[] { null, G("POINT (1 1)"), G("LINESTRING EMPTY") }, out var l2));
        Assert.True(l2.IsEmpty);
    }

    // ---- LineMerge ----------------------------------------------------------------------------

    [Fact]
    public void LineMerge_joins_pieces_turns_reversed_ones_round_and_stops_at_a_fork()
    {
        var pieces = new[] { G("LINESTRING (0 0, 1 0)"), G("LINESTRING (2 0, 1 0)"), G("LINESTRING (2 0, 3 1)"), G("LINESTRING (3 1, 3 2)"), G("LINESTRING (3 1, 4 1)") };
        var lines = OperationNodes.LineMerge(pieces);
        Assert.Equal(3, lines.Count);
        Assert.Contains(lines, l => l.NumPoints == 4 && l.EqualsTopologically(G("LINESTRING (0 0, 1 0, 2 0, 3 1)")));
    }

    [Fact]
    public void LineMerge_of_nothing_is_empty_and_one_line_stays_one()
    {
        Assert.Empty(OperationNodes.LineMerge(null));
        Assert.Empty(OperationNodes.LineMerge(new Geometry?[] { null }));
        Assert.True(Assert.Single(OperationNodes.LineMerge(new[] { G("LINESTRING (0 0, 5 5)") })).EqualsExact(G("LINESTRING (0 0, 5 5)")));
    }

    // ---- Split (Geometry) ---------------------------------------------------------------------

    [Fact]
    public void Split_cuts_a_square_by_a_line_into_two_halves()
    {
        var parts = OperationNodes.SplitGeometry(G("POLYGON ((0 0, 4 0, 4 4, 0 4, 0 0))"), G("LINESTRING (2 -1, 2 5)"));
        Assert.Equal(2, parts.Count);
        Assert.All(parts, p => Assert.Equal(8.0, p.Area, 9));
    }

    [Fact]
    public void Split_of_a_polygon_keeps_its_hole_and_does_not_give_the_hole_as_a_part()
    {
        var withHole = G("POLYGON ((0 0, 10 0, 10 10, 0 10, 0 0), (4 4, 6 4, 6 6, 4 6, 4 4))");
        var parts = OperationNodes.SplitGeometry(withHole, G("LINESTRING (5 -1, 5 11)"));
        Assert.Equal(2, parts.Count);
        Assert.Equal(withHole.Area, parts.Sum(p => p.Area), 9);
    }

    [Fact]
    public void Split_cuts_a_line_at_a_point_exactly()
    {
        // Difference with a tiny buffer leaves a 2e-9 gap (design doc); this must not.
        var parts = OperationNodes.SplitGeometry(G("LINESTRING (0 0, 10 0)"), G("POINT (4 0)"));
        Assert.Equal(2, parts.Count);
        Assert.True(parts[0].EqualsExact(G("LINESTRING (0 0, 4 0)")));
        Assert.True(parts[1].EqualsExact(G("LINESTRING (4 0, 10 0)")));
    }

    [Fact]
    public void Split_cuts_a_line_at_several_points_in_order_and_ignores_points_off_it()
    {
        var parts = OperationNodes.SplitGeometry(G("LINESTRING (0 0, 10 0, 10 10)"), G("MULTIPOINT ((10 5), (3 0), (50 50), (0 0))"));
        Assert.Equal(3, parts.Count);
        Assert.True(parts[0].EqualsExact(G("LINESTRING (0 0, 3 0)")));
        Assert.True(parts[1].EqualsExact(G("LINESTRING (3 0, 10 0, 10 5)")));
        Assert.True(parts[2].EqualsExact(G("LINESTRING (10 5, 10 10)")));
    }

    [Fact]
    public void Split_cuts_a_line_by_a_crossing_line_in_the_lines_own_direction()
    {
        var parts = OperationNodes.SplitGeometry(G("LINESTRING (10 0, 0 0)"), G("MULTILINESTRING ((4 -1, 4 1), (7 -1, 7 1))"));
        Assert.Equal(3, parts.Count);
        Assert.True(parts[0].EqualsExact(G("LINESTRING (10 0, 7 0)")));
        Assert.True(parts[1].EqualsExact(G("LINESTRING (7 0, 4 0)")));
        Assert.True(parts[2].EqualsExact(G("LINESTRING (4 0, 0 0)")));
    }

    [Fact]
    public void Split_gives_the_geometry_whole_when_the_blade_misses_or_is_missing()
    {
        var square = G("POLYGON ((0 0, 4 0, 4 4, 0 4, 0 0))");
        Assert.True(Assert.Single(OperationNodes.SplitGeometry(square, G("LINESTRING (10 10, 20 20)"))).EqualsTopologically(square));
        Assert.Same(square, Assert.Single(OperationNodes.SplitGeometry(square, null)));
        Assert.Same(square, Assert.Single(OperationNodes.SplitGeometry(square, G("POINT (1 1)"))));   // a point cuts no area
        Assert.Empty(OperationNodes.SplitGeometry(null, G("LINESTRING (0 0, 1 1)")));
        Assert.Empty(OperationNodes.SplitGeometry(G("POLYGON EMPTY"), G("LINESTRING (0 0, 1 1)")));
    }

    [Fact]
    public void Split_keeps_the_SRID()
    {
        var square = GeometryNodes.SetSRID(G("POLYGON ((0 0, 4 0, 4 4, 0 4, 0 0))"), 4326);
        Assert.All(OperationNodes.SplitGeometry(square, G("LINESTRING (2 -1, 2 5)")), p => Assert.Equal(4326, p.SRID));
        var line = GeometryNodes.SetSRID(G("LINESTRING (0 0, 10 0)"), 4326);
        Assert.All(OperationNodes.SplitGeometry(line, G("POINT (4 0)")), p => Assert.Equal(4326, p.SRID));
    }

    // ---- MaximumInscribedCircle ---------------------------------------------------------------

    [Fact]
    public void The_inscribed_centre_of_a_C_is_inside_where_the_centroid_is_not()
    {
        var c = G("POLYGON ((0 0, 10 0, 10 2, 2 2, 2 8, 10 8, 10 10, 0 10, 0 0))");
        Assert.False(c.Contains(c.Centroid));
        var circle = OperationNodes.MaximumInscribedCircle(c, 0, out var center, out var radius);
        Assert.NotNull(center);
        Assert.True(c.Contains(c.Factory.CreatePoint(center)));
        Assert.InRange(radius, 1.0, 1.25);   // the corners of the C are 2 wide
        Assert.Equal(33, circle.NumPoints);   // 32 corners, closed, as MinimumBoundingCircle
    }

    [Fact]
    public void The_inscribed_circle_of_a_square_is_its_centre_and_half_its_side()
    {
        var square = GeometryNodes.SetSRID(G("POLYGON ((0 0, 4 0, 4 4, 0 4, 0 0))"), 3857);
        var circle = OperationNodes.MaximumInscribedCircle(square, 0.0001, out var center, out var radius);
        Assert.Equal(2.0, center!.X, 3);
        Assert.Equal(2.0, center.Y, 3);
        Assert.Equal(2.0, radius, 3);
        Assert.Equal(3857, circle.SRID);
    }

    [Fact]
    public void The_inscribed_circle_of_anything_but_a_polygon_is_nothing()
    {
        foreach (var g in new Geometry?[] { null, G("POLYGON EMPTY"), G("LINESTRING (0 0, 1 1)"), G("POINT (1 1)") })
        {
            var circle = OperationNodes.MaximumInscribedCircle(g, 0, out var center, out var radius);
            Assert.True(circle.IsEmpty);
            Assert.Null(center);
            Assert.Equal(0, radius);
        }
    }

    [Fact]
    public void A_tiny_tolerance_cannot_freeze_a_frame()
    {
        var c = G("POLYGON ((0 0, 10 0, 10 2, 2 2, 2 8, 10 8, 10 10, 0 10, 0 0))");
        var sw = Stopwatch.StartNew();
        OperationNodes.MaximumInscribedCircle(c, 1e-300, out var center, out _);
        Assert.NotNull(center);
        Assert.True(sw.ElapsedMilliseconds < 500, $"{sw.ElapsedMilliseconds} ms");
    }

    // ---- Voronoi ------------------------------------------------------------------------------

    static readonly Geometry Shops = G("MULTIPOINT ((1 1), (4 2), (2 5), (7 6), (8 1), (5 8), (9 4))");

    [Fact]
    public void Voronoi_gives_each_point_its_own_cell_in_the_points_order()
    {
        // NTS's own order was [1,4,0,5,2,3,6] for these (design doc); D3 puts it back.
        var cells = OperationNodes.Voronoi(Shops, null);
        Assert.Equal(Shops.NumGeometries, cells.Count);
        for (var i = 0; i < cells.Count; i++)
            Assert.True(cells[i].Contains(Shops.GetGeometryN(i)), $"cell {i}");
    }

    [Fact]
    public void Voronoi_clips_to_any_area_and_fills_it()
    {
        var town = G("POLYGON ((0 0, 10 0, 10 9, 5 12, 0 9, 0 0))");   // not a rectangle
        var cells = OperationNodes.Voronoi(Shops, town);
        Assert.Equal(town.Area, cells.Sum(c => c.Area), 6);
        Assert.All(cells, c => Assert.True(town.Covers(c)));
    }

    [Fact]
    public void Voronoi_without_an_area_stays_near_the_points()
    {
        var cells = OperationNodes.Voronoi(Shops, null);
        var all = new Envelope();
        foreach (var c in cells) all.ExpandToInclude(c.EnvelopeInternal);
        Assert.InRange(all.Width, 8, 10);    // the points span 8; a tenth more on each side
        Assert.InRange(all.Height, 7, 9);
    }

    [Fact]
    public void Voronoi_of_repeated_points_shares_the_cell_and_one_point_fills_the_area()
    {
        var cells = OperationNodes.Voronoi(G("MULTIPOINT ((1 1), (5 5), (1 1))"), null);
        Assert.Equal(3, cells.Count);
        Assert.True(cells[0].EqualsExact(cells[2]));

        var square = G("POLYGON ((0 0, 4 0, 4 4, 0 4, 0 0))");
        Assert.Equal(16.0, Assert.Single(OperationNodes.Voronoi(Pt(1, 1), square)).Area, 9);
        Assert.False(Assert.Single(OperationNodes.Voronoi(Pt(1, 1), null)).IsEmpty);
    }

    [Fact]
    public void Voronoi_of_nothing_is_empty_and_keeps_the_SRID()
    {
        Assert.Empty(OperationNodes.Voronoi(null, null));
        Assert.Empty(OperationNodes.Voronoi(G("MULTIPOINT EMPTY"), null));
        var points = GeometryNodes.SetSRID(Shops, 4326);
        Assert.All(OperationNodes.Voronoi(points, null), c => Assert.Equal(4326, c.SRID));
    }

    [Fact]
    public void Voronoi_of_the_world_cities_lines_up_with_their_names()
    {
        var dir = WorldHelpDataTests.AssetsFolder();
        var cities = IONodes.FromWKT(File.ReadAllText(Path.Combine(dir, "cities.wkt")), null, out _, out _);
        var sw = Stopwatch.StartNew();
        var cells = OperationNodes.Voronoi(cities, null);
        sw.Stop();
        Assert.Equal(cities.NumGeometries, cells.Count);
        foreach (var i in new[] { 0, 100, 4000, cities.NumGeometries - 1 })
            Assert.True(cells[i].Covers(cities.GetGeometryN(i)), $"city {i}");
        Assert.True(sw.ElapsedMilliseconds < 3000, $"{sw.ElapsedMilliseconds} ms");
    }
}
