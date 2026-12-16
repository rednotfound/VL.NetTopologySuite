using System;
using System.Linq;
using NetTopologySuite.Algorithm;
using NetTopologySuite.Geometries;
using VL.Core.Import;

namespace VL.NetTopologySuite;

// GeometryNodes.Properties.cs - ROADMAP step 5 (docs/DESIGN-GEOMETRY-MEMBERS.md, decided 2026-12-16):
// the yes/no questions and numbers a geometry answers about itself, which the plan of 2026-12-12 had
// left to raw NTS. Each one differs from its raw member somewhere the probe found, said beside it.
public static partial class GeometryNodes
{
    // Shapely's is_closed: lines only, false for everything else. NTS's MultiLineString.IsClosed
    // (every part closed) is kept, since a multiline is still lines.

    /// <summary>
    /// Tells whether a line ends where it starts.
    /// </summary>
    /// <remarks>
    /// For a multiline, every part must. False for points, polygons and empty lines.
    /// </remarks>
    public static bool IsClosed(Geometry? geometry) => geometry switch
    {
        LineString line => line.IsClosed,
        MultiLineString lines => !lines.IsEmpty && lines.IsClosed,
        _ => false,
    };

    /// <summary>
    /// Tells whether a line is closed and does not cross itself.
    /// </summary>
    /// <remarks>
    /// Such a line can be the outline of a polygon. False for anything that is not a single line.
    /// </remarks>
    public static bool IsRing(Geometry? geometry)
    {
        if (geometry is not LineString line) return false;
        try { return line.IsRing; }
        catch (Exception) { return false; }
    }

    // Orientation.IsCCW, the test GEOS and Shapely use. On a polygon the raw Coordinates are shell
    // and holes together, so the node reads the shell alone. A ring needs four coordinates to have
    // a winding.

    /// <summary>
    /// Tells whether a ring, or a polygon's outer ring, runs counter-clockwise.
    /// </summary>
    /// <remarks>
    /// Seen with y pointing north, as on a map. False for anything that is not a closed line or a polygon.
    /// </remarks>
    public static bool IsCCW(Geometry? geometry)
    {
        var seq = geometry switch
        {
            Polygon polygon => polygon.Shell.CoordinateSequence,
            LineString line when line.IsClosed => line.CoordinateSequence,
            _ => null,
        };
        if (seq is null || seq.Count < 4) return false;
        try { return Orientation.IsCCW(seq); }
        catch (Exception) { return false; }
    }

    // The coordinate sequence's HasZ is true for POINT EMPTY (measured): it says what the sequence
    // could hold. The node looks at what it holds.

    /// <summary>
    /// Tells whether a geometry has an elevation on any vertex.
    /// </summary>
    public static bool HasZ(Geometry? geometry)
        => geometry is not null && geometry.Coordinates.Any(c => !double.IsNaN(c.Z));

    // NTS's Dimension enum as a number. POINT EMPTY is still 0, but an empty collection has none.

    /// <summary>
    /// Returns 0 for points, 1 for lines and 2 for areas.
    /// </summary>
    /// <remarks>
    /// A mixed collection gives its largest. -1 for an empty collection or a missing geometry.
    /// </remarks>
    public static int Dimension(Geometry? geometry) => geometry is null ? -1 : (int)geometry.Dimension;

    // D3: Infinity where there is no clearance, as PostGIS and Shapely return. NTS gives
    // double.MaxValue, which would read as a number. The line is copied, as every reader copies.

    /// <summary>
    /// Returns how far a vertex can move before the geometry stops being valid.
    /// </summary>
    /// <remarks>
    /// In coordinate units. Infinity where nothing can break it, such as a single point.
    /// </remarks>
    /// <param name="geometry">The geometry.</param>
    /// <param name="line">Where the clearance is the smallest: two points. Empty where there is none.</param>
    public static double MinimumClearance(Geometry? geometry, out LineString line)
    {
        var factory = geometry?.Factory ?? Defaults.Factory;
        line = factory.CreateLineString();
        line.SRID = geometry?.SRID ?? 0;
        if (geometry is null || geometry.IsEmpty) return double.PositiveInfinity;
        try
        {
            var distance = global::NetTopologySuite.Precision.MinimumClearance.GetDistance(geometry);
            if (distance >= double.MaxValue || double.IsNaN(distance)) return double.PositiveInfinity;
            var raw = global::NetTopologySuite.Precision.MinimumClearance.GetLine(geometry);
            if (raw is LineString l && !l.IsEmpty)
                line = factory.CreateLineString(Defaults.CopyOf(l.Coordinates));
            line.SRID = geometry.SRID;
            return distance;
        }
        catch (Exception) { return double.PositiveInfinity; }
    }
}
