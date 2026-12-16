using System;
using System.Linq;
using NetTopologySuite.Algorithm;
using NetTopologySuite.Geometries;
using VL.Core.Import;

namespace VL.NetTopologySuite;

// OperationNodes.Compare.cs - ROADMAP step 5 (docs/DESIGN-GEOMETRY-MEMBERS.md, decided 2026-12-16).
// These were planned to stay raw NTS, with a help patch showing the way in. The maintainer reversed
// that: raw means a direct NetTopologySuite reference, a category one letter from ours, and none of
// the guarantees below. The probe proved the third point. Geometry.Relate(b, pattern) throws on a
// collection, on a self-crossing polygon and on any pattern not 9 characters long.
//
// Same rules as the other predicates: a missing input is false, and nothing throws.
public static partial class OperationNodes
{
    // Topological equality: the same set of points, whatever the vertex order, starting vertex,
    // extra vertices on an edge, or splitting into parts. PostGIS's ST_Equals, Shapely's equals.
    // D5: two empties are equal whatever their type, as in Shapely
    // (equals(Polygon(), GeometryCollection()) is True); NTS says false when the types differ.
    // VL's own "=" on two geometries calls Geometry.Equals(object), which is EqualsExact.

    /// <summary>
    /// Tells whether two geometries cover exactly the same points.
    /// </summary>
    /// <remarks>
    /// Vertex order, the starting vertex and extra vertices along an edge do not matter.
    /// VL's = node compares vertex by vertex instead, as EqualsExact does.
    /// </remarks>
    [Name("Equals")]
    public static bool EqualsTopologically(Geometry? a, Geometry? b)
    {
        if (a is null || b is null) return false;
        if (a.IsEmpty || b.IsEmpty) return a.IsEmpty && b.IsEmpty;
        try { return a.EqualsTopologically(b); }
        catch (Exception) { return a.EqualsExact(b); }
    }

    // NTS's EqualsExact compares X and Y only (measured: POINT Z (1 1 1) equals POINT Z (1 1 2)).
    // A node named Exact that ignores elevation would be a surprise, so Z is compared too, with the
    // same tolerance; a missing Z (NaN) equals a missing Z.

    /// <summary>
    /// Tells whether two geometries have the same vertices in the same order.
    /// </summary>
    /// <remarks>
    /// Z is compared too. A square drawn the other way round is not exactly equal; use Equals for that.
    /// </remarks>
    /// <param name="a">The first geometry.</param>
    /// <param name="b">The second geometry.</param>
    /// <param name="tolerance">How far a vertex may be off, in coordinate units. 0 is exact.</param>
    public static bool EqualsExact(Geometry? a, Geometry? b, double tolerance = 0)
    {
        if (a is null || b is null) return false;
        var t = double.IsNaN(tolerance) ? 0 : Math.Abs(tolerance);
        if (!a.EqualsExact(b, t)) return false;
        var ca = a.Coordinates;
        var cb = b.Coordinates;
        for (var i = 0; i < ca.Length; i++)
        {
            double za = ca[i].Z, zb = cb[i].Z;
            if (double.IsNaN(za) != double.IsNaN(zb)) return false;
            if (!double.IsNaN(za) && !(Math.Abs(za - zb) <= t)) return false;
        }
        return true;
    }

    // The DE-9IM pattern test (decided D2: a bad pattern is false with Success and Error Message).
    // RelateNG, as Relate: the classic one throws on a collection and on a self-crossing polygon.
    // RelateNG throws on a NaN ordinate instead, where the classic one answers, so that is the
    // fallback. The pattern is checked here because both throw on a bad one, each differently.
    // Lower case is accepted: "t*f**fff*" was silently false in both.

    /// <summary>
    /// Tells whether two geometries relate as a DE-9IM pattern says, such as T*F**F*** for Within.
    /// </summary>
    /// <remarks>
    /// Nine characters, for interior, boundary and exterior of A against those of B.
    /// T is any contact, F none, 0 1 2 a point, line or area, * anything.
    /// </remarks>
    /// <param name="a">The first geometry.</param>
    /// <param name="b">The second geometry.</param>
    /// <param name="pattern">Nine characters of T F * 0 1 2.</param>
    /// <param name="success">False when the pattern is not nine of those characters, or missing.</param>
    /// <param name="errorMessage">What is wrong with the pattern. Empty when it is right or missing.</param>
    [Name("Relate (Pattern)")]
    public static bool RelatePattern(
        Geometry? a,
        Geometry? b,
        string? pattern,
        out bool success,
        [Pin(Name = "Error Message")] out string errorMessage)
    {
        errorMessage = "";
        var p = (pattern ?? "").Trim().ToUpperInvariant();
        if (p.Length == 0)
        {
            // Nothing typed yet is the starting state, not an error (as FromWKT).
            success = false;
            return false;
        }
        if (p.Length != 9 || p.Any(c => "TF*012".IndexOf(c) < 0))
        {
            success = false;
            errorMessage = $"pattern must be 9 characters of T F * 0 1 2: {pattern}";
            return false;
        }

        success = true;
        if (a is null || b is null) return false;
        try { return global::NetTopologySuite.Operation.RelateNG.RelateNG.Relate(a, b, p); }
        catch (Exception)
        {
            try { return a.Relate(b, p); }
            catch (Exception) { return false; }
        }
    }

    // The ninth named predicate: B inside A without touching A's boundary at all (Contains allows
    // B's boundary on A's). Shapely's contains_properly.

    /// <summary>
    /// Tells whether B lies inside A without touching A's boundary.
    /// </summary>
    /// <remarks>
    /// Stricter than Contains: a point on A's edge is contained, but not properly.
    /// </remarks>
    public static bool ContainsProperly(Geometry? a, Geometry? b)
    {
        if (a is null || b is null) return false;
        // RelateNG has no ContainsProperly predicate in 2.6; this is its pattern.
        try { return global::NetTopologySuite.Operation.RelateNG.RelateNG.Relate(a, b, "T**FF*FF*"); }
        catch (Exception)
        {
            try { return a.Relate(b, "T**FF*FF*"); }
            catch (Exception) { return false; }
        }
    }

    // Normalized() copies (measured: no coordinate shared with the input, SRID kept). It puts
    // shells clockwise and holes counter-clockwise, the opposite of GeoJSON; Orient is for winding.

    /// <summary>
    /// Puts a geometry's vertices and parts in one standard order.
    /// </summary>
    /// <remarks>
    /// Two geometries drawn differently compare equal with EqualsExact after Normalize.
    /// Shells come out clockwise; use Orient for a winding such as GeoJSON's.
    /// </remarks>
    public static Geometry Normalize(Geometry? geometry)
    {
        if (geometry is null) return Overlays.Nothing();
        try { return geometry.Normalized(); }
        catch (Exception) { return geometry; }
    }

    // NTS has no one-call orient (D4). Shapely's orient_polygons(exterior_cw=False): shells
    // counter-clockwise, holes clockwise by default, which is GeoJSON's RFC 7946 winding. Lines and
    // points pass through. When no ring has to turn, the input itself comes back, so downstream
    // change detection (object identity) sees no change.

    /// <summary>
    /// Turns every polygon's outer ring one way and its holes the other.
    /// </summary>
    /// <remarks>
    /// Counter-clockwise outer rings by default, as GeoJSON wants. Lines and points are left as they are.
    /// </remarks>
    /// <param name="geometry">The geometry.</param>
    /// <param name="clockwise">True for clockwise outer rings, counter-clockwise holes.</param>
    public static Geometry Orient(Geometry? geometry, bool clockwise = false)
    {
        if (geometry is null) return Overlays.Nothing();
        try { return Oriented(geometry, !clockwise); }
        catch (Exception) { return geometry; }
    }

    private static Geometry Oriented(Geometry g, bool shellCcw)
    {
        switch (g)
        {
            case Polygon polygon:
            {
                if (polygon.IsEmpty) return polygon;
                var shell = Wound(polygon.Shell, shellCcw);
                var holes = polygon.Holes.Select(h => Wound(h, !shellCcw)).ToArray();
                if (ReferenceEquals(shell, polygon.Shell) && holes.Select((h, i) => ReferenceEquals(h, polygon.Holes[i])).All(same => same))
                    return polygon;
                var result = polygon.Factory.CreatePolygon(shell, holes);
                result.SRID = polygon.SRID;
                return result;
            }
            case GeometryCollection collection:
            {
                var parts = new Geometry[collection.NumGeometries];
                var changed = false;
                for (var i = 0; i < parts.Length; i++)
                {
                    var part = collection.GetGeometryN(i);
                    parts[i] = Oriented(part, shellCcw);
                    changed |= !ReferenceEquals(parts[i], part);
                }
                if (!changed) return collection;
                Geometry rebuilt = collection switch
                {
                    MultiPolygon => collection.Factory.CreateMultiPolygon(parts.Cast<Polygon>().ToArray()),
                    _ => collection.Factory.CreateGeometryCollection(parts),
                };
                rebuilt.SRID = collection.SRID;
                return rebuilt;
            }
            default:
                return g;
        }
    }

    // A ring of fewer than four coordinates has no winding; it is left as it is.
    private static LinearRing Wound(LinearRing ring, bool ccw)
    {
        var seq = ring.CoordinateSequence;
        if (seq.Count < 4 || Orientation.IsCCW(seq) == ccw) return ring;
        return (LinearRing)ring.Reverse();
    }
}
