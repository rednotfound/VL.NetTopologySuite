using NetTopologySuite.Geometries;
using NetTopologySuite.Geometries.Prepared;

namespace VL.NetTopologySuite;

/// <summary>
/// Query's exact test: the search geometry prepared once for the whole call, then asked of every
/// candidate.
/// </summary>
/// <remarks>
/// Measured on NTS 2.6.0: Contains of 100,000 points in a 622-vertex area takes 2,299 ms plain and
/// 97 ms prepared; the prepare itself, with its first call, 0.19 ms. So a call that asks one area
/// many questions prepares it, and nothing is kept between calls.
///
/// Decided 2026-12-12 (docs/DESIGN-SPATIAL-QUERIES.md, D1, direction B): the predicate nodes
/// (Contains, Intersects ...) stay plain NTS calls. A version that prepared an area asked about
/// twice and kept it in a weak table was built, tested and taken out: no VL package keeps a hidden
/// cache of user data in a static node, the Gray Book's "Caching outputs" section is empty, and the
/// vvvv team's advice is to cache around a loop rather than inside it. Many points against one area
/// is SpatialIndex plus Query with a Predicate, outside the loop, where the state is a node the user
/// can see.
///
/// Only polygons and lines are prepared: NTS's prepared point and its plain point are the same
/// work, and a heterogeneous GeometryCollection gets NTS's BasicPreparedGeometry, which only
/// delegates.
/// </remarks>
internal static class Prepared
{
    /// <summary>The search geometry prepared, or null when preparing gains nothing.</summary>
    public static IPreparedGeometry? Now(Geometry geometry)
        => Worth(geometry) ? PreparedGeometryFactory.Prepare(geometry) : null;

    // NTS 2.6 answers only Intersects, Contains and Covers (and ContainsProperly) faster when
    // prepared; its prepared Touches, Crosses, Overlaps and Within hand the question to the plain
    // geometry. Within and CoveredBy ask about the search geometry inside each candidate, so the
    // prepared search geometry does not help them either.

    /// <summary>The answer with A already prepared (or null), as Query asks every candidate.</summary>
    public static bool Ask(SpatialPredicate predicate, IPreparedGeometry? preparedA, Geometry a, Geometry b) =>
        preparedA is null ? Plainly(predicate, a, b) : predicate switch
        {
            SpatialPredicate.Intersects => preparedA.Intersects(b),
            SpatialPredicate.Contains => preparedA.Contains(b),
            SpatialPredicate.Covers => preparedA.Covers(b),
            SpatialPredicate.ContainsProperly => preparedA.ContainsProperly(b),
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
        // NTS's Geometry has no ContainsProperly; the node's pattern test, which never throws.
        SpatialPredicate.ContainsProperly => OperationNodes.ContainsProperly(a, b),
        _ => false,
    };

    static bool Worth(Geometry geometry) =>
        !geometry.IsEmpty && geometry.OgcGeometryType is
            OgcGeometryType.Polygon or OgcGeometryType.MultiPolygon or
            OgcGeometryType.LineString or OgcGeometryType.MultiLineString;
}
