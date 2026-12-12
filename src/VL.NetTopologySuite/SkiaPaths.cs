using System;
using System.Collections.Generic;
using System.Linq;
using NetTopologySuite.Geometries;
using NetTopologySuite.Geometries.Utilities;
using SkiaSharp;

namespace VL.NetTopologySuite;

/// <summary>
/// The arithmetic behind FromSKPath, FromSKPath (Lines), ToSKPath and Polygon (FromVector2):
/// flattening a Skia path into contours of points, and sorting closed rings into shells and holes
/// by how deeply each is nested. Design: docs/DESIGN-BRIDGE.md.
/// </summary>
internal static class SkiaPaths
{
    /// <summary>One flattened contour, in the path's own coordinates (Skia: y down).</summary>
    internal sealed record Contour(List<Coordinate> Points, bool Closed);

    /// <summary>Tolerance 0 (or less, or NaN) means 1/1000 of the larger side of the path's bounds.</summary>
    internal static double ToleranceFor(SKPath path, double tolerance)
    {
        if (tolerance > 0 && !double.IsInfinity(tolerance)) return tolerance;
        var b = path.Bounds;
        var size = Math.Max(b.Width, b.Height);
        return size > 0 ? size / 1000.0 : 1e-6;
    }

    // A curve is cut into n equal steps of its parameter. For a step h the chord stays within
    // max|B''| * h² / 8 of the curve, so n = sqrt(max|B''| / (8 * tolerance)):
    //   quad:  B'' = 2 (p0 - 2 p1 + p2), constant
    //   cubic: |B''| <= 6 * max(|p0 - 2 p1 + p2|, |p1 - 2 p2 + p3|)
    // Conics (Skia's circles and ovals) are evaluated directly, with the quad's count.
    // Each curve is capped at 1,000 steps and the whole path at Defaults.MaxVertices points.
    const int MaxStepsPerCurve = 1000;

    internal static List<Contour> Flatten(SKPath? path, double tolerance)
    {
        var contours = new List<Contour>();
        if (path is null || path.IsEmpty) return contours;
        var tol = ToleranceFor(path, tolerance);

        var total = 0;
        List<Coordinate>? current = null;
        SKPoint start = default, last = default;

        void Finish(bool closed)
        {
            if (current is { Count: > 0 }) contours.Add(new Contour(current, closed));
            current = null;
        }

        void Add(SKPoint p)
        {
            if (total >= Defaults.MaxVertices) return;
            if (current is null)
            {
                // A segment after Close, with no Move: Skia starts it from the last contour's start.
                current = [new Coordinate(start.X, start.Y)];
                total++;
            }
            current.Add(new Coordinate(p.X, p.Y));
            total++;
            last = p;
        }

        void Quad(SKPoint p0, SKPoint p1, SKPoint p2)
        {
            var d = Length(p0.X - 2 * p1.X + p2.X, p0.Y - 2 * p1.Y + p2.Y);
            var n = Steps(2 * d, tol);
            for (var i = 1; i <= n; i++)
            {
                var t = (float)i / n; var u = 1 - t;
                Add(new SKPoint(u * u * p0.X + 2 * u * t * p1.X + t * t * p2.X,
                                u * u * p0.Y + 2 * u * t * p1.Y + t * t * p2.Y));
            }
        }

        using var it = path.CreateRawIterator();
        var pts = new SKPoint[4];
        SKPathVerb verb;
        while ((verb = it.Next(pts)) != SKPathVerb.Done)
        {
            switch (verb)
            {
                case SKPathVerb.Move:
                    Finish(false);
                    start = last = pts[0];
                    current = [new Coordinate(pts[0].X, pts[0].Y)];
                    total++;
                    break;
                case SKPathVerb.Line:
                    Add(pts[1]);
                    break;
                case SKPathVerb.Quad:
                    Quad(pts[0], pts[1], pts[2]);
                    break;
                case SKPathVerb.Conic:
                    // Evaluated directly. A conic of weight below 1 (Skia's circle and oval arcs) bends
                    // less than the quad on the same control points, so the quad's step count holds.
                    var w = it.ConicWeight();
                    var dc = Length(pts[0].X - 2 * pts[1].X + pts[2].X, pts[0].Y - 2 * pts[1].Y + pts[2].Y);
                    var nc = Steps(2 * dc * Math.Max(1.0, w), tol);
                    for (var i = 1; i <= nc; i++)
                    {
                        var t = (float)i / nc; var u = 1 - t;
                        var a0 = u * u; var a1 = 2 * w * u * t; var a2 = t * t; var den = a0 + a1 + a2;
                        Add(new SKPoint((a0 * pts[0].X + a1 * pts[1].X + a2 * pts[2].X) / den,
                                        (a0 * pts[0].Y + a1 * pts[1].Y + a2 * pts[2].Y) / den));
                    }
                    break;
                case SKPathVerb.Cubic:
                    var a = Length(pts[0].X - 2 * pts[1].X + pts[2].X, pts[0].Y - 2 * pts[1].Y + pts[2].Y);
                    var b = Length(pts[1].X - 2 * pts[2].X + pts[3].X, pts[1].Y - 2 * pts[2].Y + pts[3].Y);
                    var n = Steps(6 * Math.Max(a, b), tol);
                    for (var i = 1; i <= n; i++)
                    {
                        var t = (float)i / n; var u = 1 - t;
                        Add(new SKPoint(
                            u * u * u * pts[0].X + 3 * u * u * t * pts[1].X + 3 * u * t * t * pts[2].X + t * t * t * pts[3].X,
                            u * u * u * pts[0].Y + 3 * u * u * t * pts[1].Y + 3 * u * t * t * pts[2].Y + t * t * t * pts[3].Y));
                    }
                    break;
                case SKPathVerb.Close:
                    Finish(true);
                    break;
            }
        }
        Finish(false);
        return contours;
    }

    static double Length(double x, double y) => Math.Sqrt(x * x + y * y);

    static int Steps(double secondDerivative, double tolerance)
    {
        var n = Math.Ceiling(Math.Sqrt(secondDerivative / (8 * tolerance)));
        return double.IsNaN(n) || n < 1 ? 1 : n > MaxStepsPerCurve ? MaxStepsPerCurve : (int)n;
    }

    /// <summary>Skia (y down) to the map (y north): the bridge nodes' one transformation.</summary>
    internal static Coordinate[] ToMap(List<Coordinate> skia) =>
        skia.Select(c => new Coordinate(c.X, -c.Y)).ToArray();

    // ── Rings to an area ─────────────────────────────────────────────────────

    /// <summary>
    /// Sorts closed rings into polygons: a ring nested inside an even number of others is a shell,
    /// inside an odd number a hole of the smallest ring around it. Either direction, any order.
    /// Rings with fewer than three distinct points are skipped; an unclosed ring is closed.
    /// The result is valid: crossing rings are repaired with NTS's GeometryFixer.
    /// </summary>
    internal static Geometry BuildArea(IEnumerable<Coordinate[]> rings, GeometryFactory factory)
    {
        var found = new List<(LinearRing Ring, Polygon Alone, double Area)>();
        void Keep(LinearRing ring)
        {
            var alone = factory.CreatePolygon(ring);
            if (alone.Area > 0) found.Add((ring, alone, alone.Area));
        }
        foreach (var raw in rings)
        {
            var coords = Defaults.CopyAndClose(raw);
            if (coords.Distinct().Count() < 3) continue;
            var ring = factory.CreateLinearRing(coords);
            var alone = factory.CreatePolygon(ring);
            if (alone.IsValid) { Keep(ring); continue; }
            // A ring that crosses itself (a bowtie: area 0 by the shoelace sum) is first cut into the
            // rings it really draws - the even-odd reading, as GeometryFixer does - and those nest.
            var fixedUp = GeometryFixer.Fix(alone);
            for (var i = 0; i < fixedUp.NumGeometries; i++)
            {
                if (fixedUp.GetGeometryN(i) is not Polygon part) continue;
                Keep(factory.CreateLinearRing(part.ExteriorRing.Coordinates));
                foreach (var hole in part.InteriorRings) Keep(factory.CreateLinearRing(hole.Coordinates));
            }
        }
        if (found.Count == 0) return factory.CreatePolygon();

        // Largest first, so every ring that can contain ring i comes before it.
        found.Sort((a, b) => b.Area.CompareTo(a.Area));
        var depth = new int[found.Count];
        var parent = new int[found.Count];
        for (var i = 0; i < found.Count; i++)
        {
            parent[i] = -1;
            var probe = found[i].Alone.InteriorPoint;
            for (var j = 0; j < i; j++)
            {
                if (!found[j].Alone.EnvelopeInternal.Covers(found[i].Alone.EnvelopeInternal)) continue;
                if (!found[j].Alone.Contains(probe)) continue;
                depth[i]++;
                parent[i] = j;   // the last match is the smallest ring around it
            }
        }

        var holes = new Dictionary<int, List<LinearRing>>();
        for (var i = 0; i < found.Count; i++)
        {
            if (depth[i] % 2 == 0 || parent[i] < 0) continue;
            if (!holes.TryGetValue(parent[i], out var list)) holes[parent[i]] = list = [];
            list.Add(found[i].Ring);
        }

        var polygons = new List<Polygon>();
        for (var i = 0; i < found.Count; i++)
        {
            if (depth[i] % 2 != 0) continue;
            polygons.Add(factory.CreatePolygon(found[i].Ring,
                holes.TryGetValue(i, out var h) ? h.ToArray() : null));
        }

        Geometry result = polygons.Count == 1 ? polygons[0] : factory.CreateMultiPolygon(polygons.ToArray());
        if (!result.IsValid)
        {
            result = GeometryFixer.Fix(result);
            result.SRID = factory.SRID;
        }
        return result;
    }

    // ── A geometry to a path ─────────────────────────────────────────────────

    internal static SKPath ToPath(Geometry? geometry)
    {
        var path = new SKPath { FillType = SKPathFillType.EvenOdd };
        if (geometry is not null) Append(path, geometry);
        return path;
    }

    static void Append(SKPath path, Geometry g)
    {
        switch (g)
        {
            case Polygon p:
                AddContour(path, p.ExteriorRing.Coordinates, close: true);
                foreach (var hole in p.InteriorRings) AddContour(path, hole.Coordinates, close: true);
                break;
            case LineString l:   // a LinearRing is a LineString too
                AddContour(path, l.Coordinates, close: l.IsClosed && l.NumPoints > 3);
                break;
            case GeometryCollection c:
                for (var i = 0; i < c.NumGeometries; i++) Append(path, c.GetGeometryN(i));
                break;
            // A point has no area to fill and no length to stroke.
        }
    }

    static void AddContour(SKPath path, Coordinate[] coords, bool close)
    {
        if (coords.Length < 2) return;
        // A closed ring repeats its first point; Close draws that last edge.
        var n = close ? coords.Length - 1 : coords.Length;
        path.MoveTo((float)coords[0].X, (float)-coords[0].Y);
        for (var i = 1; i < n; i++) path.LineTo((float)coords[i].X, (float)-coords[i].Y);
        if (close) path.Close();
    }
}
