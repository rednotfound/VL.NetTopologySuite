using System;
using System.Collections.Generic;
using System.Linq;
using NetTopologySuite.Geometries;
using NetTopologySuite.Geometries.Utilities;
using NetTopologySuite.Triangulate;
using NetTopologySuite.Triangulate.Polygon;
using NetTopologySuite.Triangulate.QuadEdge;
using VL.Core.Import;
using VL.Lib.Collections;

namespace VL.NetTopologySuite;

// Step 4 of ROADMAP "Position and direction" (2026-12-12, docs/DESIGN-SELF-SUFFICIENCY.md): areas
// and points into triangles, so a map's areas can be filled in Stride or VL.Globe and its points
// meshed without leaving Geometry. VL.PolyTools (LibTess), VL.Triangle and VL.OpenCV have both, in
// Float32 and without holes or SRID.
//
// Measured on NTS 2.6 with Natural Earth: all 177 countries 47 ms with the constrained Delaunay
// (57 ms with PolygonTriangulator, the same 9,733 triangles, area error 1e-15), so the better-shaped
// one is used; 7,342 cities into a Delaunay mesh 83 ms. Both outputs are a Spread of triangles, as
// Voronoi's cells, so ForEach and the drawing nodes take them one by one.

public static partial class OperationNodes
{
    /// <summary>
    /// Fills the polygons of a geometry with triangles.
    /// </summary>
    /// <remarks>
    /// Holes stay empty, and together the triangles cover exactly the area.
    /// An invalid polygon is repaired first; lines and points give no triangles.
    /// </remarks>
    /// <param name="geometry">The polygons to fill.</param>
    /// <returns>One triangle per item.</returns>
    [return: Pin(Name = "Triangles")]
    public static Spread<Geometry> Triangulate(Geometry? geometry)
    {
        if (geometry is null || geometry.IsEmpty) return Spread<Geometry>.Empty;
        // A bowtie made the triangulator throw (the probe), so the area is repaired first, as
        // RandomPoints does. Too many vertices is refused, the package's frame-time rule.
        var polygons = PolygonExtracter.GetPolygons(geometry).Cast<Polygon>().ToList();
        if (polygons.Count == 0 || geometry.NumPoints > Defaults.MaxVertices) return Spread<Geometry>.Empty;
        var builder = new SpreadBuilder<Geometry>();
        foreach (var polygon in polygons)
        {
            if (polygon.IsEmpty) continue;
            Geometry triangles;
            try
            {
                var area = polygon.IsValid ? polygon : GeometryFixer.Fix(polygon);
                // A polygon with no area made NTS throw OverflowException (RobustnessTests): nothing
                // to fill. Read after the repair: a bowtie's two halves cancel to 0 before it.
                if (!(area.Area > 0)) continue;
                triangles = ConstrainedDelaunayTriangulator.Triangulate(area);
            }
            catch (Exception e) when (e is InvalidOperationException or ArgumentException or LocateFailureException or TopologyException or OverflowException)
            {
                continue;
            }
            for (int i = 0; i < triangles.NumGeometries; i++)
            {
                var t = triangles.GetGeometryN(i);
                t.SRID = geometry.SRID;
                builder.Add(t);
            }
        }
        return builder.ToSpread();
    }

    /// <summary>
    /// Connects points into a mesh of triangles, none with another point inside its circle.
    /// </summary>
    /// <remarks>
    /// Points at the same place count once; points all on one line give no triangles.
    /// The other side of Voronoi: each edge joins two points whose cells touch.
    /// </remarks>
    /// <param name="points">The points to connect, or any geometry whose vertices are used.</param>
    /// <param name="edges">Every edge of the mesh once, as one geometry.</param>
    /// <returns>One triangle per item.</returns>
    [return: Pin(Name = "Triangles")]
    public static Spread<Geometry> Delaunay(Geometry? points, out Geometry edges)
    {
        var factory = points?.Factory ?? Defaults.Factory;
        edges = factory.CreateMultiLineString();
        if (points is null || points.IsEmpty || points.NumPoints > Defaults.MaxVertices) return Spread<Geometry>.Empty;
        // NaN would poison the mesh; such a site is left out, as a missing one.
        var sites = points.Coordinates.Where(c => !double.IsNaN(c.X) && !double.IsNaN(c.Y)).Select(c => new Coordinate(c.X, c.Y)).ToList();
        if (sites.Count < 3) { edges.SRID = points.SRID; return Spread<Geometry>.Empty; }
        Geometry triangles;
        try
        {
            var builder = new DelaunayTriangulationBuilder();
            builder.SetSites(sites);
            triangles = builder.GetTriangles(factory);
            edges = builder.GetEdges(factory);
        }
        catch (Exception e) when (e is InvalidOperationException or ArgumentException or LocateFailureException or NullReferenceException)
        {
            edges = factory.CreateMultiLineString();
            edges.SRID = points.SRID;
            return Spread<Geometry>.Empty;
        }
        edges.SRID = points.SRID;
        var result = new SpreadBuilder<Geometry>(triangles.NumGeometries);
        for (int i = 0; i < triangles.NumGeometries; i++)
        {
            var t = triangles.GetGeometryN(i);
            t.SRID = points.SRID;
            result.Add(t);
        }
        return result.ToSpread();
    }
}
