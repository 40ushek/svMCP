using System;
using System.Collections.Generic;
using System.Linq;

namespace TeklaMcpServer.Api.Drawing;

/// <summary>
/// The order of the chains standing past the outline on one side, nearest the part first: the
/// chain with the most points nearest, coarser ones further out, the overall always outermost;
/// equal ones keep the order they were given in. A heuristic that reduces crossings, not a
/// guarantee: a point of an outer chain inside a segment of an inner one still crosses it
/// (user, 2026-11-14, M.116 front view: about 12 crossings became one).
/// </summary>
internal static class DimensionRowOrder
{
    internal static IEnumerable<int> Order<T>(IReadOnlyList<T> chains, Func<T, int> points, Func<T, bool> overall) =>
        Enumerable.Range(0, chains.Count)
            .OrderBy(index => overall(chains[index]) ? 1 : 0)
            .ThenByDescending(index => points(chains[index]))
            .ThenBy(index => index);
}
