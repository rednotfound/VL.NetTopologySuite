using System.Linq;
using NetTopologySuite.Geometries;
using SkiaSharp;
using Stride.Core.Mathematics;
using VL.Core.Import;
using VL.Lib.Collections;

namespace VL.NetTopologySuite;

// The bridge to VL's own shapes (docs/DESIGN-BRIDGE.md, decided by the maintainer 2026-12-12). No VL
// package shares a type with NTS: the community draws with VL.Skia's SKPath, and keeps rings as
// Float32 Spread<Spread<Vector2>> (LibTess, VL.PolyTools, OpenCV contours). These four nodes bring
// those shapes in and hand ours to Skia, so PolyTools' offsets and meshes, Skia's text and SVG paths
// and our operations work on one another's data.
//
// - Named as VL.PolyTools names the same conversions (ToSKPath, FromSKPath (...)), in our own type's
//   category, as PolyTools keeps them in its own.
// - Static operations, as VL.Skia's path nodes and PolyTools' conversions are. VL.Skia's own help
//   ("Explanation Caching paths") puts path building in a Cache region; a process node could not cache
//   by reference anyway, because Skia's Add.. nodes write into the path they are given.
// - y is negated between the two, with no pin (the maintainer's choice, D1): SKPath is screen space,
//   y down, and this is the one place a screen meets map coordinates, as in the HDE viewers.
//   Polygon (FromVector2) does NOT flip: Coordinate (FromVector2) keeps Y as Y, and a Vector2 is not
//   by itself screen space.
// - Tolerance 0 is automatic, 1/1000 of the path's size (D2): one fixed number cannot suit a 0.2-unit
//   word in Skia's Normalized space and a 500-pixel SVG.
// - No new dependency: VL.Core.Skia was already referenced for the editor window, and vvvv ships Skia.

public static partial class GeometryNodes
{
    // Skia's PathOps Simplify resolves the path under its own fill type, so overlapping contours,
    // self-crossings, Winding and EvenOdd all come out as Skia would fill them: non-overlapping rings
    // whose nesting depth says shell (even) or hole (odd). An inverse fill type is read as its plain
    // one: an infinite area has no polygon. If Simplify fails the contours are taken as they are and
    // BuildArea's GeometryFixer repairs what even-odd nesting gets wrong.

    /// <summary>
    /// Makes the area a Skia path fills: polygons with their holes.
    /// </summary>
    /// <remarks>
    /// Curves become straight segments within Tolerance. Y is flipped, because Skia's y grows down and a map's grows north.
    /// Holes follow the path's fill type, as Skia draws it.
    /// </remarks>
    /// <param name="path">A path, from GetTextPath, FromSVGPathData, the Add nodes or VL.PolyTools.</param>
    /// <param name="tolerance">How far a curve may stray from its segments, in path units. 0 picks 1/1000 of the path's size.</param>
    /// <param name="factory">Sets the SRID. Unconnected: SRID 0.</param>
    /// <returns>A Polygon, a MultiPolygon, or an empty polygon.</returns>
    [Name("FromSKPath")]
    [return: Pin(Name = "Geometry")]
    public static Geometry FromSKPath(SKPath? path, double tolerance = 0, GeometryFactory? factory = null)
    {
        var f = Defaults.Or(factory);
        if (path is null || path.IsEmpty) return f.CreatePolygon();

        using var copy = new SKPath(path);
        copy.FillType = copy.FillType switch
        {
            SKPathFillType.InverseWinding => SKPathFillType.Winding,
            SKPathFillType.InverseEvenOdd => SKPathFillType.EvenOdd,
            var same => same,
        };
        // Measured on the original: Simplify may move points by a float ulp, never the size.
        var tol = SkiaPaths.ToleranceFor(copy, tolerance);
        using var simple = copy.Simplify();
        var contours = SkiaPaths.Flatten(simple ?? copy, tol);
        return SkiaPaths.BuildArea(contours.Select(c => SkiaPaths.ToMap(c.Points)), f);
    }

    /// <summary>
    /// Makes a line of every contour of a Skia path.
    /// </summary>
    /// <remarks>
    /// A closed contour gives a closed line. There is no area: for that, use FromSKPath. Y is flipped, as in FromSKPath.
    /// </remarks>
    /// <param name="path">A path, from GetTextPath, FromSVGPathData, the Add nodes or VL.PolyTools.</param>
    /// <param name="tolerance">How far a curve may stray from its segments, in path units. 0 picks 1/1000 of the path's size.</param>
    /// <param name="factory">Sets the SRID. Unconnected: SRID 0.</param>
    /// <returns>A LineString, a MultiLineString, or an empty line.</returns>
    [Name("FromSKPath (Lines)")]
    [return: Pin(Name = "Geometry")]
    public static Geometry FromSKPathLines(SKPath? path, double tolerance = 0, GeometryFactory? factory = null)
    {
        var f = Defaults.Or(factory);
        var lines = SkiaPaths.Flatten(path, tolerance)
            .Select(c =>
            {
                var pts = SkiaPaths.ToMap(c.Points);
                if (c.Closed && pts.Length > 2 && !pts[0].Equals2D(pts[^1])) pts = [.. pts, pts[0].Copy()];
                return pts;
            })
            .Where(pts => pts.Length >= 2)
            .Select(pts => f.CreateLineString(pts))
            .ToArray();
        return lines.Length switch
        {
            0 => f.CreateLineString(),
            1 => lines[0],
            _ => f.CreateMultiLineString(lines),
        };
    }

    // A new path each call, as VL.Skia's Create: a path the patch then extends with Skia's Add.. nodes
    // is the patch's own. EvenOdd, so a hole stays open whatever the direction of its ring.
    // Float32: a path is for drawing. That is the precision ToVector2 was dropped for on 2026-11-08,
    // accepted here because the job is to draw.

    /// <summary>
    /// Makes a Skia path of a geometry, to draw with DrawPath.
    /// </summary>
    /// <remarks>
    /// Areas are closed contours with their holes open, lines are open contours, and points are left out.
    /// Y is flipped for Skia. Fill draws the areas, Stroke the lines.
    /// </remarks>
    /// <param name="geometry">The geometry to draw.</param>
    /// <returns>A new path, in Float32.</returns>
    [Name("ToSKPath")]
    [return: Pin(Name = "Path")]
    public static SKPath ToSKPath(Geometry? geometry) => SkiaPaths.ToPath(geometry);

    // Rings as the community keeps them: OpenCV's FindContours, LibTess's input, a hand-drawn outline.
    // Holes by nesting, the even-odd rule GEOS and PostGIS's BuildArea use, so the order and direction
    // of the rings do not matter. Y stays Y, as in Coordinate (FromVector2). Named as that node is: the
    // result type, then the representation it is made from; the output is a MultiPolygon when there
    // are several outer rings.

    /// <summary>
    /// Makes polygons from rings of Vector2: outer rings and holes, found by how they nest.
    /// </summary>
    /// <remarks>
    /// The rings may come in any order and direction, closed or not. Y stays Y, as in Coordinate (FromVector2).
    /// Rings that cross are repaired into a valid area.
    /// </remarks>
    /// <param name="rings">Outer rings and holes, for example from OpenCV's contours.</param>
    /// <param name="factory">Sets the SRID. Unconnected: SRID 0.</param>
    /// <returns>A Polygon for one outer ring, a MultiPolygon for several, or an empty polygon.</returns>
    [Name("Polygon (FromVector2)")]
    [return: Pin(Name = "Geometry")]
    public static Geometry PolygonFromVector2(Spread<Spread<Vector2>>? rings, GeometryFactory? factory = null)
    {
        var f = Defaults.Or(factory);
        if (rings is null) return f.CreatePolygon();
        return SkiaPaths.BuildArea(
            rings.Where(r => r is not null).Take(Defaults.MaxVertices)
                 .Select(r => r.Take(Defaults.MaxVertices).Select(v => new Coordinate(v.X, v.Y)).ToArray()),
            f);
    }
}
