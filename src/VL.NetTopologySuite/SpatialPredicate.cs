namespace VL.NetTopologySuite;

// Query's Predicate pin (docs/DESIGN-SPATIAL-QUERIES.md, D2), Shapely's STRtree.query(g, predicate):
// the search geometry is A, each indexed geometry is B, and the names are the predicate nodes'.
// None is first so an unset pin, and every patch saved before the pin existed, keeps the candidates.

/// <summary>
/// The question Query asks of each candidate: Search Geometry, then the predicate, then the candidate.
/// </summary>
public enum SpatialPredicate
{
    /// <summary>No test: every candidate whose box overlaps.</summary>
    None,
    /// <summary>The candidate touches or overlaps the search geometry at all.</summary>
    Intersects,
    /// <summary>The candidate lies entirely inside the search geometry.</summary>
    Contains,
    /// <summary>The search geometry lies entirely inside the candidate.</summary>
    Within,
    /// <summary>No point of the candidate lies outside the search geometry.</summary>
    Covers,
    /// <summary>No point of the search geometry lies outside the candidate.</summary>
    CoveredBy,
    /// <summary>They meet only at their edges.</summary>
    Touches,
    /// <summary>A line passes through the other and out again.</summary>
    Crosses,
    /// <summary>They share some of their area but not all.</summary>
    Overlaps,
    // Last, so the values before it keep their numbers (ROADMAP step 5, the maintainer, 2026-12-16).
    /// <summary>The candidate lies inside the search geometry without touching its edge.</summary>
    ContainsProperly,
}
