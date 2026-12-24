using System;
using System.Collections.Generic;
using System.Numerics;
using Platform.Memory;

// A window anywhere in the infinite sequence of squares.
static FunctionArrayMemory<BigInteger> Squares(BigInteger start) =>
    new(100, i => BigInteger.Pow(start + i, 2));

var origin = BigInteger.One << 100;
Console.WriteLine(Squares(origin)[3]);

// Keep only edits to an identity function and record them in order.
var edits = new Dictionary<long, long>();
var journal = new List<(long Index, long Value)>();
IArrayMemory<long> view = new FunctionArrayMemory<long>(1_000_000_000_000,
    i => edits.GetValueOrDefault(i, i),
    (i, value) =>
    {
        journal.Add((i, value));
        edits[i] = value;
    });

long last = view.Length - 1;
view[last] = view[7];
view[last] = 42;
edits.Clear();
Console.WriteLine(view[last]);
foreach (var (index, value) in journal)
{
    edits[index] = value;
}
Console.WriteLine(view[last]);
