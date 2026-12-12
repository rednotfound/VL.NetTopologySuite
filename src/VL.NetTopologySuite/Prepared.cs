using System.Runtime.CompilerServices;
using System.Threading;
using NetTopologySuite.Geometries;
using NetTopologySuite.Geometries.Prepared;

namespace VL.NetTopologySuite;

/// <summary>
/// The predicate nodes' prepared geometries: a geometry seen a second time is prepared and kept,
/// weakly, for as long as the geometry itself lives.
/// </summary>
/// <remarks>
/// PostGIS's rule (PrepGeomCache), chosen by the maintainer on 2026-12-12 over a PreparedGeometry
/// process node (docs/DESIGN-SPATIAL-QUERIES.md, D1). Measured on NTS 2.6.0: Contains of 100,000
/// points in a 622-vertex area takes 2,299 ms plain and 97 ms prepared; the prepare itself, with its
/// first call, 0.19 ms. So the cost is not in preparing but in asking the same area many times, and
/// a ForEach over points does exactly that with the same A object on every iteration.
///
/// Why the second call and not the first: a patch that asks one question per frame of a geometry
/// made fresh every frame (FromWKT upstream) would prepare on every call and gain nothing.
///
/// Safe because a geometry does not change after this package made it (every node copies its
/// coordinates in and out; MutationTests), and the answer is the prepared algorithm's, which
/// PreparedTests compares with the plain one over every predicate. A geometry changed in place
/// through raw NTS after it was prepared would be answered from the old shape; that path is not
/// reachable through this package's nodes.
///
/// Only polygons and lines are prepared: NTS's prepared point and its plain point are the same
/// work, and a heterogeneous GeometryCollection gets NTS's BasicPreparedGeometry, which only
/// delegates.
///
/// Thread-safe: ConditionalWeakTable is, the prepare is done once under a lock, and NTS's prepared
/// geometry answered the same from eight threads at once (measured).
/// </remarks>
internal static class Prepared
{
    sealed class Entry
    {
        public int Seen;
        public IPreparedGeometry? Geometry;
    }

    static readonly ConditionalWeakTable<Geometry, Entry> Cache = new();

    /// <summary>The prepared form of a geometry asked about before, else null (ask it plainly).</summary>
    public static IPreparedGeometry? Of(Geometry geometry)
    {
        if (!Worth(geometry)) return null;
        var entry = Cache.GetValue(geometry, _ => new Entry());
        if (entry.Geometry is { } ready) return ready;
        if (Interlocked.Increment(ref entry.Seen) < 2) return null;
        lock (entry)
            return entry.Geometry ??= PreparedGeometryFactory.Prepare(geometry);
    }

    /// <summary>Prepared now, without waiting for a second call: for one call that asks many.</summary>
    public static IPreparedGeometry? Now(Geometry geometry)
        => Worth(geometry) ? PreparedGeometryFactory.Prepare(geometry) : null;

    // NTS 2.6 answers only Intersects, Contains and Covers (and ContainsProperly) faster when
    // prepared; its prepared Touches, Crosses, Overlaps and Within hand the question to the plain
    // geometry. So Within and CoveredBy are asked the other way round, of the prepared B, and the
    // other three are always asked plainly.

    /// <summary>A predicate node's answer, through the prepared form of whichever side repeats.</summary>
    public static bool Ask(SpatialPredicate predicate, Geometry a, Geometry b) => predicate switch
    {
        SpatialPredicate.Intersects => Of(a) is { } pa ? pa.Intersects(b)
                                     : Of(b) is { } pb ? pb.Intersects(a)
                                     : a.Intersects(b),
        SpatialPredicate.Contains => Of(a) is { } pa ? pa.Contains(b) : a.Contains(b),
        SpatialPredicate.Covers => Of(a) is { } pa ? pa.Covers(b) : a.Covers(b),
        SpatialPredicate.Within => Of(b) is { } pb ? pb.Contains(a) : a.Within(b),
        SpatialPredicate.CoveredBy => Of(b) is { } pb ? pb.Covers(a) : a.CoveredBy(b),
        _ => Plainly(predicate, a, b),
    };

    /// <summary>The answer with A already prepared (or null), as Query asks every candidate.</summary>
    public static bool Ask(SpatialPredicate predicate, IPreparedGeometry? preparedA, Geometry a, Geometry b) =>
        preparedA is null ? Plainly(predicate, a, b) : predicate switch
        {
            SpatialPredicate.Intersects => preparedA.Intersects(b),
            SpatialPredicate.Contains => preparedA.Contains(b),
            SpatialPredicate.Covers => preparedA.Covers(b),
            _ => Plainly(predicate, a, b),
        };

    /// <summary>NTS's own predicate, nothing prepared.</summary>
    public static bool Plainly(SpatialPredicate predicate, Geometry a, Geometry b) => predicate switch
    {
        SpatialPredicate.None => true,
        SpatialPredicate.Intersects => a.Intersects(b),
        SpatialPredicate.Contains => a.Contains(b),
        SpatialPredicate.Within => a.Within(b),
        SpatialPredicate.Covers => a.Covers(b),
        SpatialPredicate.CoveredBy => a.CoveredBy(b),
        SpatialPredicate.Touches => a.Touches(b),
        SpatialPredicate.Crosses => a.Crosses(b),
        SpatialPredicate.Overlaps => a.Overlaps(b),
        _ => false,
    };

    static bool Worth(Geometry geometry) =>
        !geometry.IsEmpty && geometry.OgcGeometryType is
            OgcGeometryType.Polygon or OgcGeometryType.MultiPolygon or
            OgcGeometryType.LineString or OgcGeometryType.MultiLineString;
}
