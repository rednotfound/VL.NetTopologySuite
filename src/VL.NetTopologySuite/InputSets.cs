using System.Collections.Generic;
using NetTopologySuite.Geometries;

namespace VL.NetTopologySuite;

/// <summary>
/// The one change-detection rule the package's stateful nodes share: an input SET has changed when
/// its count differs or any position holds a geometry with different content - another type, SRID,
/// or any ordinate (X, Y, Z, M). The same object is the same content without looking.
/// </summary>
/// <remarks>
/// <para>Content since 2026-12-12 (docs/REVIEW-NODES.md B3, the maintainer's decision): until then
/// it was references only, so FromWKT straight into SpatialIndex rebuilt sixty times a second (new
/// objects every frame, measured 2026-09-24: 1819 Network builds in 30 s) unless a Cache region sat
/// between. References are still compared first, so the cached case costs what it always did.</para>
/// <para>Not NTS's EqualsExact: it compares X and Y only, and a line whose Z changed would keep
/// the old network. The text below is the reasoning of the reference-only rule, kept for its history.</para>
/// </remarks>
/// <remarks>
/// <para>Why not the collection reference: VL's only change signal is object identity, and a static
/// node upstream hands out a fresh <c>Spread</c> every frame even when every element inside is the
/// same object — comparing wrappers would rebuild every frame. Why not structural comparison:
/// <c>EqualsExact</c> over a hundred thousand geometries costs more than the structure it guards.
/// Element-wise <c>ReferenceEquals</c> is tens of microseconds for 100k and catches the one case
/// wrapper identity misses — the same mutable list with an item added.</para>
/// <para>What it cannot see, by contract: an element mutated in place. This package's creation
/// nodes copy on the way in, so that state is only reachable with a raw NTS handle from elsewhere.
/// First written for <c>SpatialIndex</c>; shared here so the second stateful node makes the same
/// promise in the same words.</para>
/// </remarks>
internal static class InputSets
{
    internal static bool SameReferences<T>(T?[] a, T?[] b) where T : class
    {
        if (ReferenceEquals(a, b)) return true;
        if (a.Length != b.Length) return false;
        for (var i = 0; i < a.Length; i++)
            if (!ReferenceEquals(a[i], b[i])) return false;
        return true;
    }

    /// <summary>Same count, and at each position the same object or a geometry of equal content.</summary>
    internal static bool SameGeometries(Geometry?[] a, Geometry?[] b)
    {
        if (ReferenceEquals(a, b)) return true;
        if (a.Length != b.Length) return false;
        for (var i = 0; i < a.Length; i++)
        {
            var x = a[i];
            var y = b[i];
            if (ReferenceEquals(x, y)) continue;
            if (x is null || y is null || !SameContent(x, y)) return false;
        }
        return true;
    }

    internal static bool SameContent(Geometry x, Geometry y)
    {
        if (ReferenceEquals(x, y)) return true;
        if (x.GetType() != y.GetType() || x.SRID != y.SRID) return false;
        switch (x)
        {
            case Point p:
                return SameSequence(p.CoordinateSequence, ((Point)y).CoordinateSequence);
            case LineString l:
                return SameSequence(l.CoordinateSequence, ((LineString)y).CoordinateSequence);
            case Polygon p:
            {
                var q = (Polygon)y;
                if (p.NumInteriorRings != q.NumInteriorRings) return false;
                if (!SameSequence(p.Shell.CoordinateSequence, q.Shell.CoordinateSequence)) return false;
                for (var i = 0; i < p.NumInteriorRings; i++)
                    if (!SameSequence(p.Holes[i].CoordinateSequence, q.Holes[i].CoordinateSequence)) return false;
                return true;
            }
            case GeometryCollection c:
            {
                if (c.NumGeometries != y.NumGeometries) return false;
                for (var i = 0; i < c.NumGeometries; i++)
                    if (!SameContent(c.GetGeometryN(i), y.GetGeometryN(i))) return false;
                return true;
            }
            default:
                return x.EqualsExact(y);
        }
    }

    // Every ordinate the sequence carries. double.Equals, so NaN (no Z) equals NaN.
    static bool SameSequence(CoordinateSequence s, CoordinateSequence t)
    {
        if (s.Count != t.Count || s.Dimension != t.Dimension || s.Measures != t.Measures) return false;
        for (var i = 0; i < s.Count; i++)
            for (var d = 0; d < s.Dimension; d++)
                if (!s.GetOrdinate(i, d).Equals(t.GetOrdinate(i, d))) return false;
        return true;
    }

    internal static T?[] ToArray<T>(IEnumerable<T?> items) where T : class
    {
        if (items is T?[] array) return array;
        if (items is IReadOnlyCollection<T?> known)
        {
            var result = new T?[known.Count];
            var i = 0;
            foreach (var item in known) result[i++] = item;
            return result;
        }
        return new List<T?>(items).ToArray();
    }
}
