using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Reflection;
using NetTopologySuite.Geometries;
using NetTopologySuite.IO;
using Xunit;

namespace VL.NetTopologySuite.Tests;

// Every static node, every geometry pin, fed every awkward geometry (2026-12-12, asked for as
// "did we test every node today"). The contract of the 2026-11-14 review, held for the whole
// package instead of node by node: a node runs sixty times a second, so it never throws, never
// returns a null geometry or spread, and never takes long. Hand-listed checks (OperationTests'
// unconnected pins, ReviewRegressionTests) missed new nodes until someone added them; this one
// finds a new node by reflection the day it is written. Process nodes have their own tests.
public class RobustnessTests
{
    static readonly WKTReader Reader = new();
    static Geometry G(string wkt) => Reader.Read(wkt);
    static readonly GeometryFactory F = new();

    // The awkward inputs: missing, empty of each kind, invalid, degenerate, mixed, NaN, huge, 3D.
    static IEnumerable<(string Name, Geometry? Geometry)> Corpus() => new (string, Geometry?)[]
    {
        ("null", null),
        ("empty point", G("POINT EMPTY")),
        ("empty line", G("LINESTRING EMPTY")),
        ("empty polygon", G("POLYGON EMPTY")),
        ("empty collection", G("GEOMETRYCOLLECTION EMPTY")),
        ("bowtie", G("POLYGON ((0 0, 4 4, 4 0, 0 4, 0 0))")),
        ("flat polygon", G("POLYGON ((0 0, 1 1, 2 2, 0 0))")),
        ("repeated points", G("LINESTRING (1 1, 1 1, 1 1)")),
        ("mixed collection", G("GEOMETRYCOLLECTION (POINT (1 1), LINESTRING (0 0, 3 3), POLYGON ((0 0, 2 0, 2 2, 0 2, 0 0)))")),
        ("polygon with hole", G("POLYGON ((0 0, 10 0, 10 10, 0 10, 0 0), (4 4, 6 4, 6 6, 4 6, 4 4))")),
        ("duplicate multipoint", G("MULTIPOINT ((1 1), (1 1), (1 1))")),
        ("NaN point", F.CreatePoint(new Coordinate(double.NaN, double.NaN))),
        ("huge line", G("LINESTRING (-1e300 -1e300, 1e300 1e300)")),
        ("3D line", G("LINESTRING Z (0 0 1, 5 5 2, 10 0 3)")),
        ("lon/lat country", GeometryNodes.SetSRID(G("POLYGON ((5 50, 6 50, 6 51, 5 51, 5 50))"), 4326)),
    };

    static bool IsGeometryPin(Type t) =>
        typeof(Geometry).IsAssignableFrom(t) ||
        (t != typeof(string) && typeof(IEnumerable).IsAssignableFrom(t) && t.IsGenericType &&
         typeof(Geometry).IsAssignableFrom(t.GetGenericArguments()[0]));

    static object? AsPinValue(Type t, Geometry? g)
    {
        if (typeof(Geometry).IsAssignableFrom(t))
            return g is null || t.IsInstanceOfType(g) ? g : null;
        // A spread pin gets the geometry twice and a null, as a patch might wire it (an item of
        // the wrong kind for a typed spread, a Point spread given a polygon, is left out).
        var item = t.GetGenericArguments()[0];
        var list = Array.CreateInstance(item, g is not null && item.IsInstanceOfType(g) ? 3 : 1);
        if (list.Length == 3) { list.SetValue(g, 0); list.SetValue(g, 2); }
        return list;
    }

    // A pin that is not the one under test: its own default, else a plain value of its type.
    static object? Plain(ParameterInfo p)
    {
        if (p.HasDefaultValue && p.DefaultValue is not null && p.DefaultValue is not DBNull) return p.DefaultValue;
        var t = p.ParameterType;
        if (IsGeometryPin(t)) return AsPinValue(t, G("POLYGON ((0 0, 4 0, 4 4, 0 4, 0 0))"));
        if (t == typeof(double)) return 1.0;
        if (t == typeof(float)) return 1f;
        if (t == typeof(int)) return 3;
        if (t == typeof(bool)) return false;
        if (t == typeof(string)) return "";
        if (t == typeof(Coordinate)) return new Coordinate(1, 1);
        return t.IsValueType ? Activator.CreateInstance(t) : null;
    }

    public static IEnumerable<object[]> Cases() =>
        NodeScan.Nodes().Where(n => !n.IsProcess && !n.Category.EndsWith(".Viewer"))
            .SelectMany(n => n.Inputs.Where(p => IsGeometryPin(p.ParameterType)).Select(p => new object[] { n.ToString(), p.Name! }));

    [Theory]
    [MemberData(nameof(Cases))]
    public void Never_throws_never_null_never_slow(string node, string pin)
    {
        var n = NodeScan.Nodes().Single(x => x.ToString() == node && x.Inputs.Any(p => p.Name == pin));
        var parameters = n.Method.GetParameters();
        var problems = new List<string>();
        foreach (var (name, g) in Corpus())
        {
            var args = parameters.Select(p => p.IsOut ? null : p.Name == pin ? AsPinValue(p.ParameterType, g) : Plain(p)).ToArray();
            var sw = Stopwatch.StartNew();
            object? result;
            try { result = n.Method.Invoke(null, args); }
            catch (TargetInvocationException e) { problems.Add($"{name}: throws {e.InnerException!.GetType().Name}: {e.InnerException.Message}"); continue; }
            sw.Stop();
            if (sw.ElapsedMilliseconds > 2000) problems.Add($"{name}: {sw.ElapsedMilliseconds} ms");
            if (result is null && n.Method.ReturnType != typeof(void) && !n.Method.ReturnType.IsValueType
                && (typeof(Geometry).IsAssignableFrom(n.Method.ReturnType) || typeof(IEnumerable).IsAssignableFrom(n.Method.ReturnType))
                && n.Method.ReturnType != typeof(string))
                problems.Add($"{name}: returns null");
        }
        Assert.True(problems.Count == 0, $"{node}.{pin}:\n  " + string.Join("\n  ", problems));
    }
}
