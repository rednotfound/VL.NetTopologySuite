using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using VL.Core.Import;

namespace VL.NetTopologySuite.Tests;

// Every C# node of the package, as VL imports it: a [ProcessNode] class's Update, or a public
// static method of a *Nodes class (named by its [Name] when it has one). A C# parameter's order is
// its pin's order; `out` parameters are outputs. Carried from VL.Mapsui (2026-12-12) and shared by
// NodeShapeTests (the shape of every node) and PinCoverageTests (a test per pin).
static class NodeScan
{
    public static readonly Assembly Package = typeof(GeometryNodes).Assembly;

    public record Node(string Category, string Name, MethodInfo Method, bool IsProcess)
    {
        public ParameterInfo[] Inputs => Method.GetParameters().Where(p => !p.IsOut).ToArray();
        public ParameterInfo[] Outputs => Method.GetParameters().Where(p => p.IsOut).ToArray();
        public string Key => $"{Name}";
        public override string ToString() => $"{Category}.{Name}";
    }

    public static IEnumerable<Node> Nodes()
    {
        foreach (var type in Package.GetExportedTypes())
        {
            var process = type.GetCustomAttribute<ProcessNodeAttribute>();
            if (process is not null)
            {
                var update = type.GetMethod("Update", BindingFlags.Public | BindingFlags.Instance);
                if (update is not null)
                    yield return new Node(process.Category ?? "", process.Name ?? type.Name, update, true);
            }
            else if (type.IsAbstract && type.IsSealed && type.Name.EndsWith("Nodes"))
            {
                var category = "NetTopologySuite." + (type.GetCustomAttribute<NameAttribute>()?.Name ?? type.Name);
                foreach (var m in type.GetMethods(BindingFlags.Public | BindingFlags.Static | BindingFlags.DeclaredOnly))
                    yield return new Node(category, m.GetCustomAttribute<NameAttribute>()?.Name ?? m.Name, m, false);
            }
        }
    }
}
