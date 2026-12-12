using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using NetTopologySuite.Geometries;
using NetTopologySuite.Index.Strtree;
using VL.Core.Import;
using VL.Lib.Collections;

namespace VL.NetTopologySuite;

// One type per file, as vvvv's own libraries do (VL.CoreLib, VL.ImGui, VL.Skia; measured 2026-10-17):
// the process node lives in SpatialIndexNode.cs, the static Query holder here. Both are NetTopologySuite.Index.
//
// The /// text below is what vvvv shows on hover and in the NodeBrowser - user-facing, short, one
// sentence per line (a line break in the source is a line break in the tooltip). The reasoning
// lives here.

/// <summary>
/// Asks a spatial index which geometries are near a search geometry.
/// </summary>
[Name("Index")]
public static class IndexNodes
{
    // A candidate is not a result. The index compares bounding boxes, because that is what makes it
    // fast; it never looks at the geometry itself. A diagonal line's box covers a whole square, so
    // the line comes back as a candidate for a corner of that square it passes nowhere near. Finish
    // the job with the exact predicate you meant - Intersects, Contains, Distance - on the
    // candidates. The index did not answer your question; it narrowed who gets asked.
    //
    // The search geometry's own envelope is used, so any geometry works as a query - a polygon, a
    // buffered point, a line. An Envelope is deliberately not a pin: this package does not expose
    // that type, and a patch already knows how to make a rectangle.
    //
    // No index, or no search geometry, or an empty one, gives no candidates rather than an error.

    // Predicate (2026-12-12, D2 of docs/DESIGN-SPATIAL-QUERIES.md): Shapely's STRtree.query(g,
    // predicate). None, the default, is today's candidates, so a patch saved before the pin keeps
    // its answer. Any other value tests each candidate exactly, with the search geometry prepared
    // once for the whole call (0.19 ms measured, against 24 times faster on every candidate).
    // Candidate Count stays the count before the test, so a patch can see what the index saved.

    /// <summary>
    /// Returns the geometries near a search geometry: by bounding box, or by an exact test.
    /// </summary>
    /// <remarks>
    /// With Predicate None these are candidates: a diagonal line's box covers a whole square.
    /// Choose a Predicate, such as Intersects or Contains, to keep only the exact answers.
    /// </remarks>
    /// <param name="index">The index from SpatialIndex.</param>
    /// <param name="searchGeometry">Anything with an extent. Its bounding box is what is searched.</param>
    /// <param name="predicate">The exact test, search geometry first: Contains keeps what lies inside it. None keeps every candidate.</param>
    /// <param name="indices">Where each one sat in the spread given to SpatialIndex: GetSlice your own data with it.</param>
    /// <param name="candidateCount">How many candidates the bounding boxes gave, before the exact test.</param>
    public static Spread<Geometry> Query(
        STRtree<Geometry>? index,
        Geometry? searchGeometry,
        SpatialPredicate predicate,
        out Spread<int> indices,
        out int candidateCount)
    {
        indices = Spread<int>.Empty;
        if (index is null || searchGeometry is null || searchGeometry.IsEmpty)
        {
            candidateCount = 0;
            return Spread<Geometry>.Empty;
        }

        var candidates = index.Query(searchGeometry.EnvelopeInternal);   // an IList; List<T> underneath
        candidateCount = candidates.Count;
        Spread<Geometry> result;
        if (predicate == SpatialPredicate.None)
            result = candidates.ToSpread();
        else
        {
            var prepared = candidates.Count > 1 ? Prepared.Now(searchGeometry) : null;
            var builder = new SpreadBuilder<Geometry>(candidates.Count);
            foreach (var candidate in candidates)
                if (Prepared.Ask(predicate, prepared, searchGeometry, candidate))
                    builder.Add(candidate);
            result = builder.ToSpread();
        }
        indices = IndexedTree.IndicesOf(index, result);
        return result;
    }

    // Nearest (2026-12-12, docs/DESIGN-SPATIAL-QUERIES.md): STRtree's k-nearest with NTS's
    // GeometryItemDistance, which measures the geometries, not their boxes - a short line close by
    // beats a long one whose box holds the point. So unlike Query this is an answer, not candidates.
    //
    // Measured on NTS 2.6.0: the k-nearest array comes back FARTHEST first; it is sorted here by
    // distance, ties in NTS's order. k beyond the tree gives what there is; an empty tree gives null.
    // The search geometry, when it is in the index, comes back at distance 0 (D4: JTS and PostGIS do
    // the same; "the nearest OTHER shop" is Count + 1 and skip the first).
    //
    // Max Distance (D3) is Shapely's and GeoPandas's max_distance; 0 means no limit. It filters after
    // the k-nearest search, so Count is "at most".
    //
    // Indices (2026-12-12, both nodes): the position of each find in the spread SpatialIndex was
    // given, as Shapely's STRtree answers. It is the way back to the user's own data - names, records
    // - through GetSlice; the first real-data help patch needed it for every city it found.
    //
    // Count and Max Distance carry [Optional, DefaultParameterValue] rather than "= 1": C# allows no
    // default before the out parameter, and the attribute is what a default compiles to.

    /// <summary>
    /// Returns the geometries in the index nearest to a search geometry, nearest first.
    /// </summary>
    /// <remarks>
    /// Distances are exact, in the coordinates' units: degrees on longitude and latitude.
    /// A search geometry that is itself in the index is found at distance 0.
    /// </remarks>
    /// <param name="index">The index from SpatialIndex.</param>
    /// <param name="searchGeometry">The geometry to measure from.</param>
    /// <param name="count">How many to find, at most.</param>
    /// <param name="maxDistance">Leave out anything farther, in coordinate units. 0 means no limit.</param>
    /// <param name="indices">Where each one sat in the spread given to SpatialIndex: GetSlice your own data with it.</param>
    /// <param name="distances">The distance to each, in the same order.</param>
    [return: Pin(Name = "Nearest")]
    public static Spread<Geometry> Nearest(
        STRtree<Geometry>? index,
        Geometry? searchGeometry,
        [Optional, DefaultParameterValue(1)] int count,
        [Optional, DefaultParameterValue(0.0)] double maxDistance,
        out Spread<int> indices,
        out Spread<double> distances)
    {
        indices = Spread<int>.Empty;
        distances = Spread<double>.Empty;
        if (index is null || searchGeometry is null || searchGeometry.IsEmpty || count < 1 || index.Count == 0)
            return Spread<Geometry>.Empty;

        var k = Math.Min(count, Math.Min(index.Count, Defaults.MaxVertices));
        var found = index.NearestNeighbour(searchGeometry.EnvelopeInternal, searchGeometry, new GeometryItemDistance(), k);
        if (found is null || found.Length == 0)
            return Spread<Geometry>.Empty;

        var measured = found
            .Where(g => g is not null)
            .Select((g, i) => (Geometry: g, Distance: g.Distance(searchGeometry), Order: i))
            .Where(x => maxDistance <= 0 || x.Distance <= maxDistance)
            .OrderBy(x => x.Distance).ThenByDescending(x => x.Order)
            .ToArray();

        distances = measured.Select(x => x.Distance).ToSpread();
        var nearest = measured.Select(x => x.Geometry).ToSpread();
        indices = IndexedTree.IndicesOf(index, nearest);
        return nearest;
    }
}