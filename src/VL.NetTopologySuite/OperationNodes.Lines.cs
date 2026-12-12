using System;
using System.Collections.Generic;
using System.Linq;
using NetTopologySuite.Geometries;
using NetTopologySuite.Geometries.Utilities;
using NetTopologySuite.LinearReferencing;
using NetTopologySuite.Operation.Linemerge;
using NetTopologySuite.Operation.Polygonize;
using VL.Core.Import;
using VL.Lib.Collections;

namespace VL.NetTopologySuite;

// OperationNodes.Lines.cs - step 3 of the ROADMAP, what only a GIS does with lines
// (docs/DESIGN-GIS-OPERATIONS.md, decided 2026-12-12). The same class, split by topic.
//
// Measured on NTS 2.6.0 before writing (the design doc's section 1):
// - Polygonizer finds rings only where lines END at each other. Four crossing lines that are not
//   split at the crossings (a # street grid drawn as four long lines) give 0 polygons, silently.
//   D2: Polygonize nodes its input first, as QGIS's Polygonize does, by a unary union of the
//   linework, which also drops duplicated segments. Dangles and cut edges come out as Leftovers.
// - LineMerger joins pieces that meet end to end, turns reversed pieces round, and stops at every
//   fork (a node where more than two pieces meet), as Shapely's line_merge and PostGIS's
//   ST_LineMerge do. It needs no noding: a crossing without a shared vertex is not a join.
// - NTS has no Split class. Split (Geometry) is composed the way GEOS and JTS users do it:
//   a polygon by lines: its boundary and the blade, noded together, polygonized, keeping the parts
//     that lie inside the polygon (a part inside a hole is not kept);
//   a line by points: cut exactly at each point's position along the line (LengthIndexedLine, as
//     Substring). Difference with a tiny buffer, the common shortcut, leaves a 2e-9 gap: measured;
//   a line by lines or polygons: both noded by a union, keeping the pieces that lie on the line.
//   LineMerge's input is Pieces, not Lines: Lines is its output, and one name on both sides is what
//   the editor wires wrongly (skill section 4; NodeShapeTests now reads returned pins too).
//   D1: the name is the GIS world's, ST_Split / shapely.ops.split, with the version Geometry
//   because Split alone is the Feature category's container split.

public static partial class OperationNodes
{
    /// <summary>
    /// Turns lines into the areas they enclose: streets into blocks.
    /// </summary>
    /// <remarks>
    /// Lines that cross are split where they cross first, so a grid drawn as long lines still gives its blocks.
    /// A large input belongs in a Cache region.
    /// </remarks>
    /// <param name="lines">The lines. Polygons count by their outlines.</param>
    /// <param name="leftovers">The lines that enclose nothing: dead ends and lines between two areas' outsides.</param>
    /// <returns>One polygon per enclosed area.</returns>
    [return: Pin(Name = "Polygons")]
    public static Spread<Geometry> Polygonize(IEnumerable<Geometry?>? lines, out Geometry leftovers)
    {
        var factory = Defaults.Factory;
        var linework = Linework(lines, ref factory);
        if (linework.Count == 0)
        {
            leftovers = factory.CreateGeometryCollection();
            return Spread<Geometry>.Empty;
        }

        var noded = Noded(linework, factory);
        var polygonizer = new Polygonizer();
        polygonizer.Add(noded);
        var polygons = polygonizer.GetPolygons();
        var rest = polygonizer.GetDangles().Concat(polygonizer.GetCutEdges()).Concat(polygonizer.GetInvalidRingLines()).ToArray();
        leftovers = factory.CreateGeometryCollection(rest);
        return polygons.ToSpread();
    }

    /// <summary>
    /// Joins line pieces that meet end to end into longer lines.
    /// </summary>
    /// <remarks>
    /// A reversed piece is turned round. A line stops where three or more pieces meet, at a fork.
    /// </remarks>
    /// <param name="pieces">The line pieces. Polygons count by their outlines.</param>
    /// <returns>The joined lines.</returns>
    [return: Pin(Name = "Lines")]
    public static Spread<Geometry> LineMerge(IEnumerable<Geometry?>? pieces)
    {
        var factory = Defaults.Factory;
        var linework = Linework(pieces, ref factory);
        if (linework.Count == 0)
            return Spread<Geometry>.Empty;
        var merger = new LineMerger();
        merger.Add(linework);
        return merger.GetMergedLineStrings().ToSpread();
    }

    /// <summary>
    /// Cuts a geometry with a blade: a polygon by a line, a line by points or by another line.
    /// </summary>
    /// <remarks>
    /// A polygon gives its parts on either side of the blade; a line gives its pieces between the cuts.
    /// A blade that cuts nothing gives the geometry back whole, as one part.
    /// </remarks>
    /// <param name="geometry">The polygon or line to cut.</param>
    /// <param name="blade">A line cuts a polygon or a line; points cut a line where they lie on it.</param>
    /// <returns>The parts.</returns>
    [Name("Split (Geometry)")]
    [return: Pin(Name = "Parts")]
    public static Spread<Geometry> SplitGeometry(Geometry? geometry, Geometry? blade)
    {
        if (geometry is null || geometry.IsEmpty)
            return Spread<Geometry>.Empty;
        if (blade is null || blade.IsEmpty)
            return Spread.Create(geometry);

        try
        {
            if (geometry is IPolygonal && blade.Dimension >= Dimension.Curve)
                return SplitArea(geometry, blade);
            if (geometry is ILineal && blade.Dimension == Dimension.Point)
                return SplitLineAtPoints(geometry, blade);
            if (geometry is ILineal)
                return SplitLineByLines(geometry, blade);
        }
        catch (Exception e) when (e is TopologyException or ArgumentException or InvalidOperationException)
        {
            // A self-crossing or otherwise broken input: give it back whole rather than a red node.
        }
        return Spread.Create(geometry);
    }

    // ---- helpers --------------------------------------------------------------------------------

    // Every line of the input - LineStrings as they are, polygons by their rings - copied, so the
    // results never share coordinates with the user's geometries.
    static List<Geometry> Linework(IEnumerable<Geometry?>? geometries, ref GeometryFactory factory)
    {
        var result = new List<Geometry>();
        if (geometries is null)
            return result;
        var total = 0;
        foreach (var g in geometries)
        {
            if (g is null || g.IsEmpty)
                continue;
            if (result.Count == 0)
                factory = g.Factory;
            foreach (var line in LinearComponentExtracter.GetLines(g, true))
            {
                total += line.NumPoints;
                if (total > Defaults.MaxVertices)
                    return result;
                result.Add(factory.CreateLineString(line.Coordinates.Select(Defaults.CopyOf).ToArray()));
            }
        }
        return result;
    }

    // Split at every crossing, duplicates dropped: what Polygonizer needs and does not do itself.
    static Geometry Noded(IReadOnlyList<Geometry> lines, GeometryFactory factory)
        => Overlays.UnaryUnion(lines.ToArray()) is { IsEmpty: false } u ? u : factory.CreateGeometryCollection(lines.ToArray());

    static double Eps(Geometry g)
    {
        var e = g.EnvelopeInternal;
        return 1e-9 * Math.Max(1, Math.Max(e.Width, e.Height));
    }

    static Spread<Geometry> SplitArea(Geometry area, Geometry blade)
    {
        var factory = area.Factory;
        var edges = new List<Geometry>();
        edges.AddRange(LinearComponentExtracter.GetLines(area.Boundary, true));
        edges.AddRange(LinearComponentExtracter.GetLines(blade, true));
        var polygonizer = new Polygonizer();
        polygonizer.Add(Noded(edges, factory));
        var parts = polygonizer.GetPolygons()
            .Where(p => area.Covers(p.InteriorPoint))
            .Select(p => { p.SRID = area.SRID; return p; })
            .ToArray();
        return parts.Length == 0 ? Spread.Create(area) : parts.ToSpread();
    }

    static Spread<Geometry> SplitLineAtPoints(Geometry lines, Geometry points)
    {
        var builder = new SpreadBuilder<Geometry>();
        var eps = Eps(lines);
        var cuts = points.Coordinates;
        for (var n = 0; n < lines.NumGeometries; n++)
        {
            var line = (LineString)lines.GetGeometryN(n);
            if (line.IsEmpty)
                continue;
            var indexed = new LengthIndexedLine(line);
            var at = new List<double> { indexed.StartIndex, indexed.EndIndex };
            foreach (var c in cuts)
            {
                var i = indexed.Project(c);
                if (indexed.ExtractPoint(i).Distance(c) <= eps)
                    at.Add(i);
            }
            var stops = at.Distinct().OrderBy(i => i).ToArray();
            for (var k = 0; k + 1 < stops.Length; k++)
                if (stops[k + 1] - stops[k] > eps)
                {
                    var piece = indexed.ExtractLine(stops[k], stops[k + 1]);
                    piece.SRID = lines.SRID;
                    builder.Add(piece);
                }
        }
        return builder.Count == 0 ? Spread.Create(lines) : builder.ToSpread();
    }

    static Spread<Geometry> SplitLineByLines(Geometry lines, Geometry blade)
    {
        var edges = new List<Geometry>();
        edges.AddRange(LinearComponentExtracter.GetLines(lines, true));
        edges.AddRange(LinearComponentExtracter.GetLines(blade, true));
        var noded = Noded(edges, lines.Factory);
        var eps = Eps(lines);
        var components = Enumerable.Range(0, lines.NumGeometries)
            .Select(n => (Line: (LineString)lines.GetGeometryN(n), Index: new LengthIndexedLine(lines.GetGeometryN(n)))).ToArray();
        var kept = new List<(int Component, double At, Geometry Piece)>();
        foreach (LineString piece in LinearComponentExtracter.GetLines(noded, true))
        {
            // A piece belongs to the line being cut when its middle lies on that line. The union
            // gives no order and may turn a piece round, so each is put back in order along its
            // line and in the line's direction.
            var middle = new LengthIndexedLine(piece).ExtractPoint(piece.Length / 2);
            for (var n = 0; n < components.Length; n++)
            {
                var (line, index) = components[n];
                var at = index.Project(middle);
                if (index.ExtractPoint(at).Distance(middle) > eps)
                    continue;
                var oriented = index.Project(piece.StartPoint.Coordinate) > index.Project(piece.EndPoint.Coordinate)
                    ? (LineString)piece.Reverse() : piece;
                oriented.SRID = lines.SRID;
                kept.Add((n, at, oriented));
                break;
            }
        }
        return kept.Count == 0
            ? Spread.Create(lines)
            : kept.OrderBy(k => k.Component).ThenBy(k => k.At).Select(k => k.Piece).ToSpread();
    }
}

// Step 4 (2026-12-12, docs/DESIGN-SELF-SUFFICIENCY.md): a line shifted sideways - the two edges of a
// road, a cycle lane beside the kerb. Buffer gives the area around a line; this gives one side of
// it as a line. NTS's OffsetCurve, measured: positive goes left of the line's direction, negative
// right with the outer corners rounded, 0 returns the line, a point gives an empty line, and a
// polygon gives its shell only (its holes are dropped) - the tooltip says so; Outlines then a
// ForEach offsets every ring.
public static partial class OperationNodes
{
    /// <summary>
    /// Shifts a line sideways by a distance.
    /// </summary>
    /// <remarks>
    /// Positive goes to the left of the line's direction, negative to the right.
    /// A polygon gives its outline only, without its holes. The distance is in the geometry's units.
    /// </remarks>
    /// <param name="geometry">The line to shift.</param>
    /// <param name="distance">How far to the left; negative goes right.</param>
    public static Geometry OffsetCurve(Geometry? geometry, double distance = 0)
    {
        if (geometry is null) return Overlays.Nothing();
        if (geometry.IsEmpty || double.IsNaN(distance) || geometry.NumPoints > Defaults.MaxVertices)
            return geometry.Factory.CreateLineString();
        Geometry curve;
        try
        {
            curve = global::NetTopologySuite.Operation.Buffer.OffsetCurve.GetCurve(geometry, distance);
        }
        catch (Exception e) when (e is TopologyException or ArgumentException or InvalidOperationException or NullReferenceException)
        {
            curve = geometry.Factory.CreateLineString();
        }
        curve.SRID = geometry.SRID;
        return curve;
    }
}
