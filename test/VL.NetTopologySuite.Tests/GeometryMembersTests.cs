using System.Linq;
using NetTopologySuite.Algorithm;
using NetTopologySuite.Geometries;
using NetTopologySuite.IO;
using Xunit;

namespace VL.NetTopologySuite.Tests;

// ROADMAP step 5 (docs/DESIGN-GEOMETRY-MEMBERS.md, 2026-12-16): the Geometry members, wrapped.
// Each case below is one the probe found where the raw NTS member throws, or answers something
// other than what the node promises.
public class GeometryMembersTests
{
    static readonly WKTReader Reader = new();
    static Geometry G(string wkt) => Reader.Read(wkt);

    const string Square = "POLYGON ((0 0, 1 0, 1 1, 0 1, 0 0))";
    const string SquareClockwise = "POLYGON ((0 0, 0 1, 1 1, 1 0, 0 0))";
    const string Bowtie = "POLYGON ((0 0, 2 2, 2 0, 0 2, 0 0))";
    const string Mixed = "GEOMETRYCOLLECTION (POLYGON ((0 0, 1 0, 1 1, 0 0)), POLYGON ((0 0, 1 1, 0 1, 0 0)))";

    // ---- Equals ---------------------------------------------------------------------------------

    [Theory]
    [InlineData(Square, SquareClockwise)]
    [InlineData(Square, "POLYGON ((1 0, 1 1, 0 1, 0 0, 1 0))")]
    [InlineData(Square, "POLYGON ((0 0, 0.5 0, 1 0, 1 1, 0 1, 0 0))")]
    [InlineData("LINESTRING (0 0, 1 1)", "MULTILINESTRING ((0 0, 0.5 0.5), (0.5 0.5, 1 1))")]
    [InlineData("POINT (1 1)", "MULTIPOINT ((1 1))")]
    [InlineData(Mixed, Square)]
    public void Equals_ignores_how_the_shape_is_drawn(string a, string b)
    {
        Assert.True(OperationNodes.EqualsTopologically(G(a), G(b)));
        Assert.False(OperationNodes.EqualsExact(G(a), G(b)));
    }

    [Fact]
    public void Two_empties_are_equal_whatever_their_type()
    {
        // D5, as Shapely. Raw NTS says false.
        Assert.False(G("POINT EMPTY").EqualsTopologically(G("LINESTRING EMPTY")));
        Assert.True(OperationNodes.EqualsTopologically(G("POINT EMPTY"), G("LINESTRING EMPTY")));
        Assert.False(OperationNodes.EqualsTopologically(G("POINT EMPTY"), G("POINT (0 0)")));
        Assert.False(OperationNodes.EqualsTopologically(null, null));
    }

    // ---- EqualsExact ----------------------------------------------------------------------------

    [Fact]
    public void EqualsExact_compares_Z_which_NTS_ignores()
    {
        var a = G("POINT Z (1 1 1)");
        var b = G("POINT Z (1 1 2)");
        Assert.True(a.EqualsExact(b));
        Assert.False(OperationNodes.EqualsExact(a, b));
        Assert.True(OperationNodes.EqualsExact(a, b, 1));
        Assert.False(OperationNodes.EqualsExact(a, G("POINT (1 1)")));
        Assert.True(OperationNodes.EqualsExact(G("POINT (1 1)"), G("POINT (1 1)")));
    }

    [Fact]
    public void EqualsExact_takes_a_tolerance_and_ignores_its_sign()
    {
        var a = G(Square);
        var b = G("POLYGON ((0 0, 1.0000001 0, 1 1, 0 1, 0 0))");
        Assert.False(OperationNodes.EqualsExact(a, b));
        Assert.True(OperationNodes.EqualsExact(a, b, 1e-6));
        Assert.True(OperationNodes.EqualsExact(a, b, -1e-6));
        Assert.False(OperationNodes.EqualsExact(a, b, double.NaN));
    }

    // ---- Relate (Pattern) -----------------------------------------------------------------------

    static bool Relate(string a, string b, string? pattern, out bool success, out string message)
        => OperationNodes.RelatePattern(G(a), G(b), pattern, out success, out message);

    [Fact]
    public void Relate_Pattern_answers_the_named_predicates_patterns()
    {
        Assert.True(Relate("POINT (0.5 0.5)", Square, "T*F**F***", out var ok, out var message));
        Assert.True(ok);
        Assert.Equal("", message);
        Assert.False(Relate("POINT (5 5)", Square, "T*F**F***", out _, out _));
        Assert.True(Relate(Square, SquareClockwise, "T*F**FFF*", out _, out _));
    }

    [Theory]
    [InlineData("T*F**FFF")]
    [InlineData("T*F**FFF*0")]
    [InlineData("XYZ")]
    [InlineData("T*F**FFX*")]
    public void A_bad_pattern_is_false_with_a_message(string pattern)
    {
        Assert.False(Relate(Square, Square, pattern, out var ok, out var message));
        Assert.False(ok);
        Assert.StartsWith("pattern must be 9 characters of T F * 0 1 2", message);
    }

    [Fact]
    public void No_pattern_is_not_an_error()
    {
        Assert.False(Relate(Square, Square, null, out var ok, out var message));
        Assert.False(ok);
        Assert.Equal("", message);
        Assert.False(Relate(Square, Square, "  ", out ok, out message));
        Assert.Equal("", message);
    }

    [Fact]
    public void Lower_case_is_accepted()
    {
        // Raw NTS reads "t*f**fff*" as false, silently.
        Assert.False(G(Square).Relate(G(Square), "t*f**fff*"));
        Assert.True(Relate(Square, Square, "t*f**fff*", out var ok, out _));
        Assert.True(ok);
    }

    [Theory]
    [InlineData(Mixed, Square, true)]
    [InlineData(Bowtie, Square, false)]
    [InlineData("LINESTRING (0 0, NaN 1)", "LINESTRING (0 0, NaN 1)", true)]
    public void Relate_Pattern_answers_where_raw_NTS_throws(string a, string b, bool equal)
    {
        Assert.Equal(equal, Relate(a, b, "T*F**FFF*", out var ok, out _));
        Assert.True(ok);
    }

    // ---- ContainsProperly -----------------------------------------------------------------------

    [Fact]
    public void ContainsProperly_excludes_the_boundary()
    {
        var big = G("POLYGON ((0 0, 4 0, 4 4, 0 4, 0 0))");
        var inside = G("POLYGON ((1 1, 2 1, 2 2, 1 2, 1 1))");
        var onEdge = G("POLYGON ((0 1, 2 1, 2 2, 0 2, 0 1))");
        Assert.True(OperationNodes.ContainsProperly(big, inside));
        Assert.True(OperationNodes.Contains(big, onEdge));
        Assert.False(OperationNodes.ContainsProperly(big, onEdge));
        Assert.False(OperationNodes.ContainsProperly(big, G("POINT (0 2)")));
        Assert.False(OperationNodes.ContainsProperly(null, inside));
    }

    // ---- Normalize and Orient -------------------------------------------------------------------

    [Fact]
    public void Normalize_makes_differently_drawn_shapes_exactly_equal_and_copies()
    {
        var a = G(Square);
        var b = G("POLYGON ((1 0, 1 1, 0 1, 0 0, 1 0))");
        var na = OperationNodes.Normalize(a);
        Assert.True(OperationNodes.EqualsExact(na, OperationNodes.Normalize(b)));
        Assert.DoesNotContain(na.Coordinates, c => a.Coordinates.Any(d => ReferenceEquals(c, d)));
        Assert.True(OperationNodes.Normalize(null).IsEmpty);
    }

    static bool ShellCcw(Geometry g) => Orientation.IsCCW(((Polygon)g).Shell.CoordinateSequence);
    static bool HoleCcw(Geometry g) => Orientation.IsCCW(((Polygon)g).Holes[0].CoordinateSequence);

    [Fact]
    public void Orient_turns_shells_counter_clockwise_and_holes_clockwise()
    {
        // Every ring the wrong way for GeoJSON, as Normalize leaves them.
        var g = G("POLYGON ((0 0, 0 10, 10 10, 10 0, 0 0), (2 2, 4 2, 4 4, 2 4, 2 2))");
        g.SRID = 4326;
        var o = OperationNodes.Orient(g);
        Assert.True(ShellCcw(o));
        Assert.False(HoleCcw(o));
        Assert.Equal(4326, o.SRID);
        Assert.True(OperationNodes.EqualsTopologically(g, o));

        var cw = OperationNodes.Orient(o, clockwise: true);
        Assert.False(ShellCcw(cw));
        Assert.True(HoleCcw(cw));
    }

    [Fact]
    public void Orient_hands_back_the_same_object_when_nothing_turns()
    {
        var g = G("MULTIPOLYGON (((0 0, 1 0, 1 1, 0 0)), ((5 5, 6 5, 6 6, 5 5)))");
        Assert.Same(g, OperationNodes.Orient(g));
        var line = G("LINESTRING (1 1, 0 0)");
        Assert.Same(line, OperationNodes.Orient(line));
    }

    [Fact]
    public void Orient_goes_into_multipolygons_and_collections()
    {
        var multi = OperationNodes.Orient(G("MULTIPOLYGON (((0 0, 1 1, 1 0, 0 0)), ((5 5, 6 5, 6 6, 5 5)))"));
        Assert.IsType<MultiPolygon>(multi);
        Assert.All(Enumerable.Range(0, 2), i => Assert.True(ShellCcw(multi.GetGeometryN(i))));

        var mixed = OperationNodes.Orient(G("GEOMETRYCOLLECTION (POINT (0 0), POLYGON ((0 0, 0 1, 1 1, 1 0, 0 0)))"));
        Assert.True(ShellCcw(mixed.GetGeometryN(1)));
        Assert.IsType<Point>(mixed.GetGeometryN(0));
    }

    // ---- the questions a geometry answers about itself -----------------------------------------

    [Theory]
    [InlineData("LINESTRING (0 0, 1 0, 1 1, 0 0)", true, true)]
    [InlineData("LINESTRING (0 0, 2 2, 2 0, 0 2, 0 0)", true, false)]
    [InlineData("LINESTRING (0 0, 1 0, 1 1)", false, false)]
    [InlineData("LINESTRING EMPTY", false, false)]
    [InlineData("MULTILINESTRING ((0 0, 1 0, 0 0), (5 5, 6 5, 6 6, 5 5))", true, false)]
    [InlineData("MULTILINESTRING ((0 0, 1 0, 0 0), (5 5, 6 6))", false, false)]
    [InlineData("MULTILINESTRING EMPTY", false, false)]
    [InlineData(Square, false, false)]
    [InlineData("POINT (1 1)", false, false)]
    public void IsClosed_and_IsRing(string wkt, bool closed, bool ring)
    {
        Assert.Equal(closed, GeometryNodes.IsClosed(G(wkt)));
        Assert.Equal(ring, GeometryNodes.IsRing(G(wkt)));
    }

    [Theory]
    [InlineData(Square, true)]
    [InlineData(SquareClockwise, false)]
    [InlineData("POLYGON ((0 0, 10 0, 10 10, 0 10, 0 0), (2 2, 2 4, 4 4, 4 2, 2 2))", true)]
    [InlineData("LINESTRING (0 0, 1 0, 1 1, 0 0)", true)]
    [InlineData("LINESTRING (0 0, 1 0, 1 1)", false)]
    [InlineData("LINESTRING (0 0, 0 0)", false)]
    [InlineData("MULTIPOLYGON (((0 0, 1 0, 1 1, 0 0)))", false)]
    [InlineData("POLYGON EMPTY", false)]
    public void IsCCW_reads_a_ring_or_a_polygons_shell(string wkt, bool ccw)
        => Assert.Equal(ccw, GeometryNodes.IsCCW(G(wkt)));

    [Theory]
    [InlineData("POINT Z (1 2 3)", true)]
    [InlineData("LINESTRING Z (0 0 NaN, 1 1 2)", true)]
    [InlineData("POINT (1 2)", false)]
    [InlineData("POINT EMPTY", false)]
    [InlineData("LINESTRING EMPTY", false)]
    public void HasZ_looks_at_the_coordinates(string wkt, bool hasZ)
        => Assert.Equal(hasZ, GeometryNodes.HasZ(G(wkt)));

    [Theory]
    [InlineData("POINT (1 2)", 0)]
    [InlineData("POINT EMPTY", 0)]
    [InlineData("LINESTRING (0 0, 1 1)", 1)]
    [InlineData(Square, 2)]
    [InlineData("GEOMETRYCOLLECTION (POINT (0 0), LINESTRING (0 0, 1 1))", 1)]
    [InlineData("GEOMETRYCOLLECTION EMPTY", -1)]
    public void Dimension_is_a_number(string wkt, int dimension)
        => Assert.Equal(dimension, GeometryNodes.Dimension(G(wkt)));

    [Fact]
    public void Dimension_of_nothing_is_minus_one() => Assert.Equal(-1, GeometryNodes.Dimension(null));

    // ---- MinimumClearance -----------------------------------------------------------------------

    [Fact]
    public void MinimumClearance_gives_the_distance_and_where_it_is()
    {
        var g = G("POLYGON ((0 0, 10 0, 10 10, 0 10, 0 0), (2 2, 2 4, 4 4, 4 2, 2 2))");
        g.SRID = 3857;
        Assert.Equal(2, GeometryNodes.MinimumClearance(g, out var line));
        Assert.Equal(2, line.NumPoints);
        Assert.Equal(2, line.Length, 9);
        Assert.Equal(3857, line.SRID);
        Assert.DoesNotContain(line.Coordinates, c => g.Coordinates.Any(d => ReferenceEquals(c, d)));
    }

    [Theory]
    [InlineData("POINT (1 2)")]
    [InlineData("POINT EMPTY")]
    [InlineData("POLYGON EMPTY")]
    [InlineData("LINESTRING (0 0, 0 0)")]
    public void No_clearance_is_infinity_as_PostGIS_and_Shapely(string wkt)
    {
        // NTS itself gives double.MaxValue, which reads as a number.
        Assert.Equal(double.PositiveInfinity, GeometryNodes.MinimumClearance(G(wkt), out var line));
        Assert.True(line.IsEmpty);
    }

    [Fact]
    public void MinimumClearance_of_nothing_is_infinity()
    {
        Assert.Equal(double.PositiveInfinity, GeometryNodes.MinimumClearance(null, out var line));
        Assert.True(line.IsEmpty);
    }
}
