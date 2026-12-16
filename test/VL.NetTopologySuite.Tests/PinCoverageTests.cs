using System;
using System.Collections.Generic;
using System.Linq;
using Xunit;

namespace VL.NetTopologySuite.Tests;

// A test for every input pin of every node (2026-12-12, carried from VL.Mapsui with the move to
// vvvv 8.0). The pins are read from the assembly, so a new pin fails here until
// PinSensitivityTests has a case for it - and its node's own test file is where the case that says
// the change is the RIGHT one belongs.
public class PinCoverageTests
{
    static IEnumerable<string> Pins() =>
        NodeScan.Nodes().SelectMany(n => n.Inputs.Select(p => $"{n.Name}.{p.Name}")).Distinct();

    [Fact]
    public void Every_input_pin_has_a_test()
    {
        var missing = Pins()
            .Where(p => !PinSensitivityTests.Exempt.ContainsKey(p) && PinSensitivityTests.Case(p) is null)
            .OrderBy(p => p, StringComparer.Ordinal).ToList();
        Assert.True(missing.Count == 0,
            $"{missing.Count} of {Pins().Count()} input pins have no test:\n  " + string.Join("\n  ", missing));
    }

    [Fact]
    public void The_exemptions_name_only_pins_that_exist()
    {
        var pins = Pins().ToHashSet();
        var stale = PinSensitivityTests.Exempt.Keys.Where(p => !pins.Contains(p)).ToList();
        Assert.True(stale.Count == 0, "no such pin:\n  " + string.Join("\n  ", stale));
    }

    [Fact]
    public void The_scan_sees_every_pin()
    {
        // A scan that silently found fewer would pass anything. Counted 2026-12-12.
        Assert.Equal(PinCountAt20261212, Pins().ToList().Count);
    }

    const int PinCountAt20261212 = 231;   // 182, then the bridge's 9, then Nearest's 4 and Query's Predicate, then step 3's 8, then step 4's 8, then step 5's 19
}
