using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using VL.Core.Import;
using VL.Lib.Collections;
using Xunit;

namespace VL.NetTopologySuite.Tests;

// The shape of every node, held the way NodeDocsTests holds the tooltips (2026-12-12, after the
// review in docs/REVIEW-NODES.md). Rules kept only in a document drift: VL.Mapsui had Enabled out
// of place on six nodes a week after the rule was written. The rules are the vvvv-node-design
// skill's, sections 4 and 6. A C# parameter's order is its pin's order; `out` parameters are outputs.
public class NodeShapeTests
{
    static string PinName(ParameterInfo p) => p.GetCustomAttribute<PinAttribute>()?.Name ?? p.Name!;

    // VL splits a camelCase identifier into words; a [Pin(Name)] is taken as written.
    static string Label(ParameterInfo p) =>
        string.Concat(PinName(p).Select((ch, i) => i > 0 && char.IsUpper(ch) && char.IsLower(PinName(p)[i - 1]) ? " " + ch : ch.ToString()))
            .Replace(" ", "").ToLowerInvariant();

    static IEnumerable<string> Problems()
    {
        foreach (var node in NodeScan.Nodes())
        {
            var inputs = node.Inputs.Select(Label).ToList();
            var outputs = node.Outputs.Select(Label).ToList();
            // The returned value is an output pin too, named by [return: Pin] (LineMerge took Lines and
            // returned Lines until 2026-12-12, and this test, reading only the out parameters, missed it).
            var returned = node.Method.ReturnParameter;
            if (returned.ParameterType != typeof(void))
            {
                var pinName = returned.GetCustomAttribute<PinAttribute>()?.Name;
                if (pinName is not null)
                    outputs.Insert(0, pinName.Replace(" ", "").ToLowerInvariant());
            }

            int enabled = inputs.IndexOf("enabled");
            if (enabled >= 0 && enabled != inputs.Count - 1)
                yield return $"{node}: Enabled is input {enabled + 1} of {inputs.Count}, not the last";

            int trigger = inputs.IndexOf("trigger");
            if (trigger >= 0 && trigger != (enabled >= 0 ? inputs.Count - 2 : inputs.Count - 1))
                yield return $"{node}: Trigger is not the last input (before Enabled)";

            // A failure is Success then Error Message, the last two outputs (section 6).
            int success = outputs.IndexOf("success"), error = outputs.IndexOf("errormessage");
            if (error >= 0 && success < 0)
                yield return $"{node}: Error Message without Success";
            if (error >= 0 && (success != outputs.Count - 2 || error != outputs.Count - 1))
                yield return $"{node}: Success and Error Message are not the last two outputs";
            if (success >= 0 && error < 0 && !AnswersOnly.Contains(node.Name))
                yield return $"{node}: Success without Error Message - a reader says why it failed";
            if (outputs.Contains("status"))
                yield return $"{node}: a Status output - it is Success and Error Message";

            // Never an input and an output of one name: the editor wires the wrong one.
            foreach (var same in inputs.Intersect(outputs))
                yield return $"{node}: an input and an output both called {same}";

            // An output list is VL's Spread, not a .NET interface the IOBox prints as a type name.
            foreach (var t in node.Outputs.Select(p => p.ParameterType.GetElementType()!).Append(node.Method.ReturnType))
                if (t.IsGenericType && t.GetGenericTypeDefinition() == typeof(IReadOnlyList<>))
                    yield return $"{node}: outputs {t.Name}; a list output is a Spread";
        }
    }

    // A lookup whose False is an answer, not a failure, as CoreLib's TryGetValue: no Error Message.
    static readonly HashSet<string> AnswersOnly = ["GetAttribute"];

    [Fact]
    public void Every_node_has_the_family_shape()
    {
        var problems = Problems().ToList();
        Assert.True(problems.Count == 0, $"{problems.Count} shape problem(s):\n  " + string.Join("\n  ", problems));
    }

    [Fact]
    public void Every_angle_pin_says_it_is_in_cycles()
    {
        // Section 4: angles are cycles; the tooltip says so. Read from the built XML, as NodeDocsTests does.
        var xml = System.Xml.Linq.XDocument.Load(System.IO.Path.ChangeExtension(NodeScan.Package.Location, ".xml"));
        string ParamDoc(MethodInfo m, string param) =>
            xml.Descendants("member")
               .Where(e => ((string?)e.Attribute("name") ?? "").StartsWith($"M:{m.DeclaringType!.FullName}.{m.Name}("))
               .SelectMany(e => e.Elements("param")).FirstOrDefault(e => (string?)e.Attribute("name") == param)?.Value ?? "";
        var angles = NodeScan.Nodes().SelectMany(n => n.Inputs
            .Where(p => p.Name is "rotation" or "angle" || (p.Name is "start" or "sweep" && n.Name is "Arc" or "Sector"))
            .Select(p => (n, p))).ToList();
        Assert.NotEmpty(angles);
        foreach (var (n, p) in angles)
        {
            var doc = ParamDoc(n.Method, p.Name!);
            Assert.True(doc.Contains("cycles"), $"{n}.{p.Name}: the tooltip does not say cycles: '{doc}'");
        }
    }

    [Fact]
    public void Resolution_is_an_optional_pin_on_the_round_shapes()
    {
        foreach (var name in new[] { "Circle", "Ellipse", "Arc", "Sector" })
        {
            var pin = NodeScan.Nodes().Single(n => n.Name == name).Inputs.Single(p => p.Name == "resolution");
            Assert.Equal(VL.Model.PinVisibility.Optional, pin.GetCustomAttribute<PinAttribute>()?.Visibility);
        }
        // The same for a precision most patches never set (2026-12-12).
        var tolerance = NodeScan.Nodes().Single(n => n.Name == "MaximumInscribedCircle").Inputs.Single(p => p.Name == "tolerance");
        Assert.Equal(VL.Model.PinVisibility.Optional, tolerance.GetCustomAttribute<PinAttribute>()?.Visibility);
    }

    [Fact]
    public void The_scan_sees_every_node()
    {
        // 84 public nodes and 4 hidden viewer nodes, 2026-12-12. A scan that silently found fewer would pass anything.
        Assert.Equal(115, NodeScan.Nodes().Count());   // 88, then the bridge's 4, then Nearest, the same day, then step 3's 5, then step 4's 5, then step 5's 12
    }
}
