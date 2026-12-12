using System.Collections.Generic;
using NetTopologySuite.Geometries;
using NetTopologySuite.Index.Strtree;
using VL.Lib.Collections;

namespace VL.NetTopologySuite;

/// <summary>
/// The STRtree SpatialIndex builds, which also knows where each geometry sat in the spread it was
/// given, so Query and Nearest can say which of the user's items they found.
/// </summary>
/// <remarks>
/// Added 2026-12-12 for the Indices outputs, after the first real-data help patch (cities and
/// countries) had no way back from a found geometry to its name. Shapely's STRtree answers with
/// indices for the same reason. The pin type stays STRtree&lt;Geometry&gt;, so saved links hold; an
/// STRtree built some other way gives -1.
///
/// Positions are kept by reference: the tree hands back the very objects it was given. The same
/// object given twice is found twice, and the two finds get its two positions in order.
/// </remarks>
internal sealed class IndexedTree : STRtree<Geometry>
{
    readonly Dictionary<Geometry, int> _first = new(ReferenceEqualityComparer.Instance);
    Dictionary<Geometry, List<int>>? _repeated;

    public void Add(Geometry geometry, int position)
    {
        Insert(geometry.EnvelopeInternal, geometry);
        if (_first.TryAdd(geometry, position))
            return;
        _repeated ??= new(ReferenceEqualityComparer.Instance);
        if (!_repeated.TryGetValue(geometry, out var more))
            _repeated[geometry] = more = new List<int> { _first[geometry] };
        more.Add(position);
    }

    public static Spread<int> IndicesOf(STRtree<Geometry> tree, IReadOnlyList<Geometry> found)
    {
        var builder = new SpreadBuilder<int>(found.Count);
        if (tree is not IndexedTree indexed)
        {
            for (var i = 0; i < found.Count; i++)
                builder.Add(-1);
            return builder.ToSpread();
        }

        Dictionary<Geometry, int>? used = null;
        foreach (var geometry in found)
        {
            if (indexed._repeated is not null && indexed._repeated.TryGetValue(geometry, out var positions))
            {
                used ??= new(ReferenceEqualityComparer.Instance);
                used.TryGetValue(geometry, out var n);
                used[geometry] = n + 1;
                builder.Add(positions[n % positions.Count]);
            }
            else
                builder.Add(indexed._first.TryGetValue(geometry, out var position) ? position : -1);
        }
        return builder.ToSpread();
    }
}
