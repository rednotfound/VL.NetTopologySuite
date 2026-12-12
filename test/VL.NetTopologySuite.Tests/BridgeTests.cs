using System;
using System.Linq;
using NetTopologySuite.Geometries;
using NetTopologySuite.IO;
using SkiaSharp;
using Stride.Core.Mathematics;
using VL.Lib.Collections;
using Xunit;

namespace VL.NetTopologySuite.Tests;

/// <summary>
/// The bridge to VL's own shapes (docs/DESIGN-BRIDGE.md): FromSKPath, FromSKPath (Lines), ToSKPath,
/// Polygon (FromVector2). Holes by Skia's fill rule and by nesting, curves within tolerance, y north.
/// </summary>
public class BridgeTests
{
    static Geometry W(string wkt) => new WKTReader().Read(wkt);

    static SKPath Square(float x, float y, float size, SKPathDirection dir = SKPathDirection.Clockwise)
    {
        var p = new SKPath();
        p.AddRect(new SKRect(x, y, x + size, y + size), dir);
        return p;
    }

    static SKPath SquareWithHole(SKPathFillType fill, SKPathDirection holeDirection)
    {
        var p = Square(0, 0, 10);
        p.AddRect(new SKRect(3, 3, 7, 7), holeDirection);
        p.FillType = fill;
        return p;
    }

    // ---- FromSKPath: holes as Skia fills them ---------------------------------------------------

    [Theory]
    [InlineData(SKPathFillType.EvenOdd, SKPathDirection.Clockwise)]
    [InlineData(SKPathFillType.EvenOdd, SKPathDirection.CounterClockwise)]
    [InlineData(SKPathFillType.Winding, SKPathDirection.CounterClockwise)]
    public void A_hole_is_a_hole_where_Skia_leaves_it_unfilled(SKPathFillType fill, SKPathDirection dir)
    {
        using var path = SquareWithHole(fill, dir);
        var g = GeometryNodes.FromSKPath(path);
        var polygon = Assert.IsType<Polygon>(g);
        Assert.Equal(1, polygon.NumInteriorRings);
        Assert.Equal(100 - 16, g.Area, 3);
    }

    [Fact]
    public void Under_Winding_a_ring_drawn_the_same_way_is_filled_not_a_hole()
    {
        // Skia fills the inner square too: both rings run clockwise, the winding number is 2 there.
        using var path = SquareWithHole(SKPathFillType.Winding, SKPathDirection.Clockwise);
        var g = GeometryNodes.FromSKPath(path);
        Assert.IsType<Polygon>(g);
        Assert.Equal(0, ((Polygon)g).NumInteriorRings);
        Assert.Equal(100, g.Area, 3);
    }

    [Fact]
    public void Overlapping_contours_follow_the_fill_type()
    {
        using var winding = Square(0, 0, 4);
        winding.AddRect(new SKRect(2, 2, 6, 6));
        winding.FillType = SKPathFillType.Winding;
        Assert.Equal(16 + 16 - 4, GeometryNodes.FromSKPath(winding).Area, 3);      // the union

        using var evenOdd = new SKPath(winding) { FillType = SKPathFillType.EvenOdd };
        Assert.Equal(16 + 16 - 8, GeometryNodes.FromSKPath(evenOdd).Area, 3);      // the overlap cut out
    }

    [Fact]
    public void Separate_shapes_make_a_multipolygon_and_the_result_is_valid()
    {
        using var path = Square(0, 0, 2);
        path.AddRect(new SKRect(5, 5, 7, 7));
        var g = GeometryNodes.FromSKPath(path);
        Assert.IsType<MultiPolygon>(g);
        Assert.Equal(2, g.NumGeometries);
        Assert.True(g.IsValid);
    }

    [Fact]
    public void Text_outlines_keep_their_counters()
    {
        using var paint = new SKPaint { TextSize = 100 };
        using var b = paint.GetTextPath("B", 0, 0);
        var letterB = GeometryNodes.FromSKPath(b);
        Assert.Equal(1, letterB.NumGeometries);
        Assert.Equal(2, ((Polygon)letterB.GetGeometryN(0)).NumInteriorRings);

        using var i = paint.GetTextPath("i", 0, 0);
        Assert.Equal(2, GeometryNodes.FromSKPath(i).NumGeometries);                  // the dot and the stem
    }

    // ---- y and curves ---------------------------------------------------------------------------

    [Fact]
    public void Y_is_flipped_so_what_is_up_on_screen_is_north()
    {
        // Skia y 0..2 is above Skia y 8..10 on a screen; on the map it must be the northern one.
        using var path = Square(0, 0, 2);
        path.AddRect(new SKRect(0, 8, 2, 10));
        var g = GeometryNodes.FromSKPath(path);
        var top = g.GetGeometryN(0).Centroid.Y > g.GetGeometryN(1).Centroid.Y ? g.GetGeometryN(0) : g.GetGeometryN(1);
        Assert.Equal(-1, top.Centroid.Y, 6);
        Assert.All(g.Coordinates, c => Assert.True(c.Y <= 0));
    }

    [Theory]
    [InlineData(1.0)]
    [InlineData(1000.0)]
    public void A_circle_is_flattened_within_the_automatic_tolerance_at_any_scale(double radius)
    {
        using var path = new SKPath();
        path.AddCircle(0, 0, (float)radius);
        var g = GeometryNodes.FromSKPath(path);
        // Tolerance 0 = 1/1000 of the size (2 r): the chord sits inside the circle by at most that.
        var tol = 2 * radius / 1000;
        var exact = Math.PI * radius * radius;
        Assert.InRange(g.Area, Math.PI * (radius - tol) * (radius - tol), exact);
        Assert.All(g.Coordinates, c => Assert.InRange(Math.Sqrt(c.X * c.X + c.Y * c.Y), radius - tol, radius * 1.0001));
    }

    [Fact]
    public void A_finer_tolerance_gives_more_vertices()
    {
        using var path = new SKPath();
        path.AddCircle(0, 0, 10);
        var coarse = GeometryNodes.FromSKPath(path, 0.5).NumPoints;
        var fine = GeometryNodes.FromSKPath(path, 0.001).NumPoints;
        Assert.True(fine > coarse * 4, $"{coarse} -> {fine}");
    }

    [Fact]
    public void Cubic_curves_stay_within_the_tolerance()
    {
        using var path = new SKPath();
        path.MoveTo(0, 0);
        path.CubicTo(0, 100, 100, 100, 100, 0);
        path.Close();
        var g = GeometryNodes.FromSKPath(path, 0.1);
        // The top of this cubic is at y = 75 (t = 0.5), on the map at -75... flipped: the area is
        // below y = 0, its lowest point -75 within the tolerance.
        var minY = g.Coordinates.Min(c => c.Y);
        Assert.InRange(minY, -75.0 - 1e-3, -75.0 + 0.1 + 1e-3);
    }

    // ---- empty and the factory ------------------------------------------------------------------

    [Fact]
    public void Nothing_in_gives_an_empty_geometry_never_null()
    {
        Assert.True(GeometryNodes.FromSKPath(null).IsEmpty);
        using var empty = new SKPath();
        Assert.True(GeometryNodes.FromSKPath(empty).IsEmpty);
        using var moveOnly = new SKPath();
        moveOnly.MoveTo(1, 1);
        Assert.True(GeometryNodes.FromSKPath(moveOnly).IsEmpty);
        Assert.True(GeometryNodes.FromSKPathLines(null).IsEmpty);
        Assert.True(GeometryNodes.PolygonFromVector2(null).IsEmpty);
        using var none = GeometryNodes.ToSKPath(null);
        Assert.True(none.IsEmpty);
    }

    [Fact]
    public void An_open_contour_is_closed_for_the_area_as_Skia_closes_it_to_fill()
    {
        using var path = new SKPath();
        path.MoveTo(0, 0); path.LineTo(4, 0); path.LineTo(4, 4);           // no Close
        Assert.Equal(8, GeometryNodes.FromSKPath(path).Area, 3);
    }

    [Fact]
    public void The_factory_sets_the_SRID()
    {
        using var path = Square(0, 0, 1);
        var f = GeometryNodes.GeometryFactory(4326);
        Assert.Equal(4326, GeometryNodes.FromSKPath(path, 0, f).SRID);
        Assert.Equal(4326, GeometryNodes.FromSKPathLines(path, 0, f).SRID);
        Assert.Equal(4326, GeometryNodes.PolygonFromVector2(Rings([(0, 0), (1, 0), (1, 1)]), f).SRID);
    }

    // ---- FromSKPath (Lines) ---------------------------------------------------------------------

    [Fact]
    public void Lines_keep_every_contour_and_close_the_closed_ones()
    {
        using var path = Square(0, 0, 4);                                  // closed
        path.MoveTo(10, 0); path.LineTo(20, 0);                            // open
        var g = GeometryNodes.FromSKPathLines(path);
        var lines = Assert.IsType<MultiLineString>(g);
        Assert.Equal(2, lines.NumGeometries);
        Assert.True(((LineString)lines.GetGeometryN(0)).IsClosed);
        Assert.False(((LineString)lines.GetGeometryN(1)).IsClosed);
        Assert.Equal(16 + 10, g.Length, 3);
    }

    // ---- ToSKPath -------------------------------------------------------------------------------

    [Fact]
    public void ToSKPath_and_back_gives_the_same_geometry()
    {
        var original = W("MULTIPOLYGON (((0 0, 10 0, 10 10, 0 10, 0 0), (3 3, 7 3, 7 7, 3 7, 3 3)), ((20 0, 24 0, 24 4, 20 4, 20 0)))");
        using var path = GeometryNodes.ToSKPath(original);
        Assert.Equal(SKPathFillType.EvenOdd, path.FillType);
        var back = GeometryNodes.FromSKPath(path);
        Assert.True(back.EqualsTopologically(original), back.ToText());
    }

    [Fact]
    public void ToSKPath_puts_north_up_on_screen()
    {
        using var path = GeometryNodes.ToSKPath(W("LINESTRING (0 0, 0 10)"));
        // y 10 (north) is Skia y -10: above y 0 on a screen.
        Assert.Equal(-10, path.Bounds.Top, 3);
        Assert.Equal(0, path.Bounds.Bottom, 3);
    }

    [Fact]
    public void ToSKPath_keeps_lines_open_and_leaves_points_out()
    {
        using var path = GeometryNodes.ToSKPath(W("GEOMETRYCOLLECTION (LINESTRING (0 0, 5 0), POINT (9 9))"));
        Assert.Equal(2, path.PointCount);
        var lines = GeometryNodes.FromSKPathLines(path);
        Assert.False(((LineString)lines).IsClosed);
    }

    [Fact]
    public void ToSKPath_makes_a_new_path_each_call()
    {
        var g = W("POLYGON ((0 0, 1 0, 1 1, 0 0))");
        using var a = GeometryNodes.ToSKPath(g);
        using var b = GeometryNodes.ToSKPath(g);
        Assert.NotSame(a, b);
    }

    // ---- Polygon (FromVector2) ------------------------------------------------------------------

    static Spread<Spread<Vector2>> Rings(params (float X, float Y)[][] rings) =>
        Spread.Create(rings.Select(r => Spread.Create(r.Select(p => new Vector2(p.X, p.Y)).ToArray())).ToArray());

    [Fact]
    public void Rings_in_any_order_and_direction_make_shells_and_holes()
    {
        var g = GeometryNodes.PolygonFromVector2(Rings(
            [(3, 3), (3, 7), (7, 7), (7, 3)],                 // the hole first, clockwise
            [(0, 0), (10, 0), (10, 10), (0, 10)],             // its shell, counter-clockwise, unclosed
            [(4, 4), (6, 4), (6, 6), (4, 6)],                 // an island in the hole
            [(20, 0), (22, 0), (22, 2)]));                    // a separate triangle
        var mp = Assert.IsType<MultiPolygon>(g);
        Assert.Equal(3, mp.NumGeometries);
        Assert.Equal(100 - 16 + 4 + 2, g.Area, 6);
        Assert.True(g.IsValid);
    }

    [Fact]
    public void Vector2_rings_keep_y_as_Coordinate_FromVector2_does()
    {
        var g = GeometryNodes.PolygonFromVector2(Rings([(0, 5), (1, 5), (1, 6)]));
        Assert.All(g.Coordinates, c => Assert.True(c.Y >= 5));
    }

    [Fact]
    public void Degenerate_rings_are_skipped_and_crossing_rings_are_repaired()
    {
        Assert.True(GeometryNodes.PolygonFromVector2(Rings([(0, 0), (1, 1)], [(2, 2), (2, 2), (2, 2)])).IsEmpty);
        var bowtie = GeometryNodes.PolygonFromVector2(Rings([(0, 0), (4, 4), (4, 0), (0, 4)]));
        Assert.True(bowtie.IsValid);
        Assert.Equal(8, bowtie.Area, 6);
    }
}
