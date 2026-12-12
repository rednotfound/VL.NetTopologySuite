using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using NetTopologySuite.Algorithm.Construct;
using NetTopologySuite.Geometries;
using NetTopologySuite.Triangulate;
using VL.Core.Import;
using VL.Lib.Collections;

namespace VL.NetTopologySuite;

// OperationNodes.Areas.cs - step 3 of the ROADMAP: where to put a label, and whose area is whose
// (docs/DESIGN-GIS-OPERATIONS.md, decided 2026-12-12). The same class, split by topic.
//
// MaximumInscribedCircle - measured on NTS 2.6.0: a C-shaped polygon has its centroid OUTSIDE it
// (4.08, 5); InteriorPoint is inside but on the thin back (1, 5); the inscribed circle's centre
// (1.17, 8.83) is the roomiest spot, the place for a label (QGIS's "pole of inaccessibility",
// polylabel). It mirrors MinimumBoundingCircle: Circle, Center, Radius, the circle with 32 corners.
// The algorithm refines a grid down to Tolerance: 177 countries at 1/1000 of each one's size took
// 349 ms, ~2 ms each. Tolerance 0 means that 1/1000; a smaller one is held at 1/1,000,000 of the
// size so a typed 0.0000001 cannot freeze a frame (the review's "never unbounded" rule). The pin is
// Optional, as Circle's Resolution: precision most patches never set (node review, 2026-12-12).
//
// Voronoi - measured: VoronoiDiagramBuilder's cells come back in its own order, not the points'
// (the cell holding point i was [1,4,0,5,2,3,6]), with each cell's point in UserData. D3: the cells
// are put back in the order of the points, one per point, so GetSlice with the same index finds a
// cell's own data, as Indices does for Query. Its clip is a rectangle only: with an Area the cells
// are clipped to it by an Intersection, so any polygon works (a country, a coastline); without one,
// to the points' box grown by a tenth, so the outer cells do not reach far out of the view (unclipped
// they reached 2.5 times the points' extent). 7342 cities: 122 ms.

public static partial class OperationNodes
{
    /// <summary>
    /// Gives the largest circle that fits inside a polygon. Its centre is the place for a label.
    /// </summary>
    /// <remarks>
    /// Unlike Centroid, the centre is always inside, at the roomiest spot. Lines and points give nothing.
    /// About 2 ms for a country's outline: many of them belong in a Cache region.
    /// </remarks>
    /// <param name="geometry">A polygon or multipolygon.</param>
    /// <param name="tolerance">How exact, in the geometry's units. 0 means a thousandth of its size.</param>
    /// <param name="center">The centre: the label point. Nothing for anything but a polygon.</param>
    /// <param name="radius">The radius, in the geometry's own units.</param>
    public static Polygon MaximumInscribedCircle(
        Geometry? geometry,
        [Optional, DefaultParameterValue(0.0), Pin(Visibility = VL.Model.PinVisibility.Optional)] double tolerance,
        out Coordinate? center,
        out double radius)
    {
        center = null;
        radius = 0;
        var factory = geometry?.Factory ?? Defaults.Factory;
        if (geometry is not IPolygonal || geometry.IsEmpty)
            return factory.CreatePolygon();

        var e = geometry.EnvelopeInternal;
        var size = Math.Max(e.Width, e.Height);
        if (!(size > 0))
            return factory.CreatePolygon();
        var t = double.IsFinite(tolerance) && tolerance > 0 ? Math.Max(tolerance, size * 1e-6) : size / 1000;

        try
        {
            var mic = new MaximumInscribedCircle(geometry, t);
            center = mic.GetCenter().Coordinate.Copy();
            radius = mic.GetRadiusLine().Length;
        }
        catch (Exception ex) when (ex is TopologyException or ArgumentException or InvalidOperationException)
        {
            return factory.CreatePolygon();
        }
        var circle = GeometryNodes.Circle(center, radius, 32, factory);
        circle.SRID = geometry.SRID;
        return circle;
    }

    /// <summary>
    /// Divides the plane among points: each cell holds the places nearer to its point than to any other.
    /// </summary>
    /// <remarks>
    /// One cell per point, in the points' order, so GetSlice with the same index finds a cell's own data.
    /// Cells are clipped to Area, or without one to the points' box. Thousands of points belong in a Cache region.
    /// </remarks>
    /// <param name="points">The points; every vertex of a line or polygon counts as one.</param>
    /// <param name="area">The area to fill, such as a country. Nothing: the points' bounding box, a little larger.</param>
    /// <returns>A cell per point. Points at the same place share their cell.</returns>
    [return: Pin(Name = "Cells")]
    public static Spread<Geometry> Voronoi(Geometry? points, Geometry? area)
    {
        if (points is null || points.IsEmpty)
            return Spread<Geometry>.Empty;
        var factory = points.Factory;
        var sites = points.Coordinates.Take(Defaults.MaxVertices).Select(c => new Coordinate(c.X, c.Y)).ToArray();

        var hasArea = area is IPolygonal && !area.IsEmpty;
        var box = new Envelope();
        foreach (var c in sites) box.ExpandToInclude(c);
        var grow = Math.Max(box.Width, box.Height) / 10;
        box.ExpandBy(grow > 0 ? grow : 1);
        var region = hasArea ? area! : factory.ToGeometry(box);

        var distinct = sites.Distinct().Count();
        var cells = new Dictionary<Coordinate, Geometry>();
        if (distinct == 1)
            cells[sites[0]] = region.Copy();
        else
        {
            var clip = new Envelope(box);
            clip.ExpandToInclude(region.EnvelopeInternal);
            var builder = new VoronoiDiagramBuilder();
            builder.SetSites(sites);
            builder.ClipEnvelope = clip;
            Geometry diagram;
            try { diagram = builder.GetDiagram(factory); }
            catch (Exception ex) when (ex is TopologyException or ArgumentException or InvalidOperationException or global::NetTopologySuite.Triangulate.QuadEdge.LocateFailureException) { return Spread<Geometry>.Empty; }
            for (var i = 0; i < diagram.NumGeometries; i++)
            {
                var cell = diagram.GetGeometryN(i);
                if (cell.UserData is not Coordinate site)
                    continue;
                cell.UserData = null;
                cells[new Coordinate(site.X, site.Y)] = Overlays.Intersection(cell, region);
            }
        }

        var builderOut = new SpreadBuilder<Geometry>(sites.Length);
        foreach (var c in sites)
        {
            var cell = cells.TryGetValue(c, out var found) ? found : factory.CreatePolygon();
            cell.SRID = points.SRID;
            builderOut.Add(cell);
        }
        return builderOut.ToSpread();
    }
}
