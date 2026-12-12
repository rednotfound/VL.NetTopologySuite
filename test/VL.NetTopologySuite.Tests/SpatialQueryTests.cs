using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using NetTopologySuite.Geometries;
using NetTopologySuite.Index.Strtree;
using NetTopologySuite.IO;
using VL.NetTopologySuite;
using Xunit;

namespace VL.NetTopologySuite.Tests;

/// <summary>
/// Step 2 of the ROADMAP, docs/DESIGN-SPATIAL-QUERIES.md: Nearest, Query's Predicate, and the
/// predicate nodes preparing an area they are asked about twice.
/// </summary>
public class SpatialQueryTests
{
    static readonly WKTReader Reader = new();
    static Geometry G(string wkt) => Reader.Read(wkt);
    static Geometry Pt(double x, double y) => GeometryNodes.Point(GeometryNodes.Coordinate(x, y));

    static STRtree<Geometry> Index(params Geometry[] geometries)
        => new SpatialIndexNode().Update(geometries, out _, out _)!;

    static List<Geometry> Grid()
        => Enumerable.Range(0, 10).SelectMany(x => Enumerable.Range(0, 10).Select(y => Pt(x, y))).ToList();

    // ---- Nearest -------------------------------------------------------------------------------

    [Fact]
    public void Nearest_comes_back_nearest_first_with_its_distances()
    {
        // NTS's k-nearest array is farthest first (measured); the node must turn it round.
        var index = Index(Grid().ToArray());

        var found = IndexNodes.Nearest(index, Pt(3.2, 4.1), 5, 0, out var distances);

        Assert.Equal(5, found.Count);
        Assert.Equal(5, distances.Count);
        Assert.Equal(new Coordinate(3, 4), found[0].Coordinate);
        Assert.Equal(Math.Sqrt(0.2 * 0.2 + 0.1 * 0.1), distances[0], 9);
        for (int i = 1; i < distances.Count; i++)
            Assert.True(distances[i - 1] <= distances[i], $"distance {i} out of order: {string.Join(", ", distances)}");
        for (int i = 0; i < found.Count; i++)
            Assert.Equal(found[i].Distance(Pt(3.2, 4.1)), distances[i], 12);
    }

    [Fact]
    public void Nearest_measures_the_geometry_not_its_box()
    {
        // The long diagonal's box holds the point; the short line's box does not. The short line is nearer.
        var longLine = G("LINESTRING (0 0, 100 100)");
        var shortLine = G("LINESTRING (60 30, 61 30)");

        var found = IndexNodes.Nearest(Index(longLine, shortLine), Pt(70, 20), 1, 0, out var distances);

        Assert.Same(shortLine, Assert.Single(found));
        Assert.Equal(shortLine.Distance(Pt(70, 20)), distances[0], 12);
    }

    [Fact]
    public void Nearest_gives_what_there_is_when_Count_is_more()
    {
        var found = IndexNodes.Nearest(Index(Pt(0, 0), Pt(5, 0)), Pt(1, 0), 10, 0, out var distances);

        Assert.Equal(2, found.Count);
        Assert.Equal(new[] { 1.0, 4.0 }, distances);
    }

    [Fact]
    public void Nearest_leaves_out_what_is_beyond_Max_Distance()
    {
        var index = Index(Grid().ToArray());

        var found = IndexNodes.Nearest(index, Pt(0, 0), 10, 1.0, out var distances);

        Assert.Equal(3, found.Count);                 // (0,0) at 0, (1,0) and (0,1) at 1
        Assert.All(distances, d => Assert.True(d <= 1.0));
        Assert.Empty(IndexNodes.Nearest(index, Pt(-5, -5), 3, 1.0, out var none));
        Assert.Empty(none);
    }

    [Fact]
    public void Nearest_finds_the_search_geometry_itself_at_zero()
    {
        // D4: as JTS and PostGIS. "The nearest other" is Count + 1, skipping the first.
        var grid = Grid();
        var self = grid[34];

        var found = IndexNodes.Nearest(Index(grid.ToArray()), self, 2, 0, out var distances);

        Assert.Same(self, found[0]);
        Assert.Equal(0, distances[0]);
        Assert.Equal(1, distances[1]);
    }

    [Fact]
    public void Nearest_with_nothing_to_search_is_empty_not_an_error()
    {
        var index = Index(Pt(0, 0));

        Assert.Empty(IndexNodes.Nearest(null, Pt(0, 0), 1, 0, out var a));
        Assert.Empty(IndexNodes.Nearest(index, null, 1, 0, out var b));
        Assert.Empty(IndexNodes.Nearest(index, G("POINT EMPTY"), 1, 0, out var c));
        Assert.Empty(IndexNodes.Nearest(index, Pt(0, 0), 0, 0, out var d));
        Assert.Empty(IndexNodes.Nearest(index, Pt(0, 0), -3, 0, out var e));
        Assert.Empty(IndexNodes.Nearest(Index(), Pt(0, 0), 1, 0, out var f));
        Assert.All(new[] { a, b, c, d, e, f }, s => Assert.Empty(s));
    }

    [Fact]
    public void Nearest_defaults_are_one_and_no_limit()
    {
        // The defaults vvvv shows on the pins come from the parameters' metadata.
        var parameters = typeof(IndexNodes).GetMethod(nameof(IndexNodes.Nearest))!.GetParameters();
        Assert.Equal(1, parameters.Single(p => p.Name == "count").DefaultValue);
        Assert.Equal(0.0, parameters.Single(p => p.Name == "maxDistance").DefaultValue);
    }

    // ---- Query with a predicate ---------------------------------------------------------------

    [Fact]
    public void Query_with_None_is_still_the_candidates()
    {
        var diagonal = G("LINESTRING (0 0, 10 10)");
        var corner = G("POLYGON ((8 0, 10 0, 10 2, 8 2, 8 0))");

        var found = IndexNodes.Query(Index(diagonal), corner, SpatialPredicate.None, out var candidates);

        Assert.Same(diagonal, Assert.Single(found));  // a candidate, though it passes nowhere near
        Assert.Equal(1, candidates);
    }

    [Fact]
    public void Query_with_a_predicate_keeps_only_the_exact_answers()
    {
        var diagonal = G("LINESTRING (0 0, 10 10)");
        var corner = G("POLYGON ((8 0, 10 0, 10 2, 8 2, 8 0))");

        var found = IndexNodes.Query(Index(diagonal), corner, SpatialPredicate.Intersects, out var candidates);

        Assert.Empty(found);
        Assert.Equal(1, candidates);                  // still the count before the test
    }

    [Theory]
    [InlineData(SpatialPredicate.Intersects)]
    [InlineData(SpatialPredicate.Contains)]
    [InlineData(SpatialPredicate.Within)]
    [InlineData(SpatialPredicate.Covers)]
    [InlineData(SpatialPredicate.CoveredBy)]
    [InlineData(SpatialPredicate.Touches)]
    [InlineData(SpatialPredicate.Crosses)]
    [InlineData(SpatialPredicate.Overlaps)]
    public void Query_with_a_predicate_answers_as_the_predicate_node_on_every_geometry(SpatialPredicate predicate)
    {
        var geometries = Corpus(new Random(7), 400);
        var search = G("POLYGON ((20 20, 60 25, 70 60, 40 75, 15 55, 20 20), (35 40, 45 40, 45 50, 35 50, 35 40))");

        var found = IndexNodes.Query(Index(geometries.ToArray()), search, predicate, out _).ToHashSet();
        var expected = geometries.Where(g => Prepared.Plainly(predicate, search, g)).ToHashSet();

        Assert.True(expected.SetEquals(found), $"{predicate}: {expected.Count} expected, {found.Count} found");
    }

    [Fact]
    public void Query_Predicate_default_is_None()
    {
        Assert.Equal(SpatialPredicate.None, default(SpatialPredicate));
    }

    // ---- the predicate nodes prepare a repeated area ------------------------------------------

    [Fact]
    public void Every_predicate_node_answers_exactly_as_NTS_asked_twice_in_a_row()
    {
        // Each pair is asked three times: the first plainly, the second and third prepared. All three
        // must be NTS's plain answer, on points, lines and polygons, inside, outside and on edges.
        var random = new Random(11);
        var areas = new[]
        {
            G("POLYGON ((20 20, 60 25, 70 60, 40 75, 15 55, 20 20), (35 40, 45 40, 45 50, 35 50, 35 40))"),
            G("MULTIPOLYGON (((0 0, 30 0, 30 30, 0 30, 0 0)), ((50 50, 90 50, 90 90, 50 90, 50 50)))"),
            G("LINESTRING (0 0, 40 40, 80 0, 100 50)"),
            G("MULTILINESTRING ((0 50, 100 50), (50 0, 50 100))"),
        };
        var others = Corpus(random, 300);
        var checks = new (string Name, Func<Geometry, Geometry, bool> Node, SpatialPredicate P)[]
        {
            ("Intersects", OperationNodes.Intersects, SpatialPredicate.Intersects),
            ("Contains", OperationNodes.Contains, SpatialPredicate.Contains),
            ("Within", OperationNodes.Within, SpatialPredicate.Within),
            ("Covers", OperationNodes.Covers, SpatialPredicate.Covers),
            ("CoveredBy", OperationNodes.CoveredBy, SpatialPredicate.CoveredBy),
        };

        var disagreements = new List<string>();
        foreach (var area in areas)
            foreach (var other in others)
                foreach (var (name, node, p) in checks)
                    for (int round = 0; round < 3; round++)
                    {
                        // A as the area, and B as the area: both sides repeat in some patch.
                        if (node(area, other) != Prepared.Plainly(p, area, other))
                            disagreements.Add($"{name}({area.GeometryType}, {other}) round {round}");
                        if (node(other, area) != Prepared.Plainly(p, other, area))
                            disagreements.Add($"{name}({other}, {area.GeometryType}) round {round}");
                    }

        Assert.True(disagreements.Count == 0, string.Join("\n", disagreements.Take(20)));
    }

    [Fact]
    public void An_area_is_prepared_on_its_second_question_not_its_first()
    {
        var area = G("POLYGON ((0 0, 10 0, 10 10, 0 10, 0 0))");

        Assert.Null(Prepared.Of(area));
        Assert.NotNull(Prepared.Of(area));
        Assert.Same(Prepared.Of(area), Prepared.Of(area));
        Assert.Null(Prepared.Of(Pt(1, 1)));           // a point is never worth it
        Assert.Null(Prepared.Of(Pt(1, 1)));
    }

    [Fact]
    public void A_ForEach_of_Contains_over_many_points_is_fast()
    {
        // Measured: 100,000 points in a 622-vertex area, 2,299 ms plain and 97 ms prepared. The budget
        // is far above prepared and far below plain, so a machine twice as slow still passes and a
        // node that stopped preparing does not.
        var coordinates = Enumerable.Range(0, 400).Select(i => new Coordinate(i, 40 * Math.Sin(i / 15.0))).ToArray();
        var area = new GeometryFactory().CreateLineString(coordinates).Buffer(20, 8);
        var random = new Random(1);
        var points = Enumerable.Range(0, 100_000)
            .Select(_ => Pt(random.NextDouble() * 420 - 10, random.NextDouble() * 140 - 70)).ToArray();

        OperationNodes.Contains(area, points[0]);     // warm up, and the first (plain) call
        var clock = Stopwatch.StartNew();
        var inside = points.Count(p => OperationNodes.Contains(area, p));
        clock.Stop();

        Assert.Equal(points.Count(p => area.Contains(p)), inside);
        Assert.True(clock.ElapsedMilliseconds < 800, $"{clock.ElapsedMilliseconds} ms for 100,000 points");
    }

    // ---- helpers ------------------------------------------------------------------------------

    /// <summary>Points, short lines and small squares over 0..100, a quarter of them on whole numbers (edges).</summary>
    static List<Geometry> Corpus(Random random, int count)
    {
        double V(bool snap) => snap ? Math.Round(random.NextDouble() * 100) : random.NextDouble() * 100;
        var list = new List<Geometry>();
        for (int i = 0; i < count; i++)
        {
            bool snap = i % 4 == 0;
            double x = V(snap), y = V(snap);
            list.Add((i % 3) switch
            {
                0 => Pt(x, y),
                1 => G(FormattableString.Invariant($"LINESTRING ({x} {y}, {x + 8} {y + 5})")),
                _ => G(FormattableString.Invariant($"POLYGON (({x} {y}, {x + 6} {y}, {x + 6} {y + 6}, {x} {y + 6}, {x} {y}))")),
            });
        }
        return list;
    }
}
