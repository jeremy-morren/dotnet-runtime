// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.

using System.Runtime.CompilerServices;
using Xunit;

public class LargeConstants
{
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static ulong SumInLoop(ulong[] values)
    {
        // The constant is materialized once, not once per use.
        // X64: mov {{r[0-9a-z]+}}, 0x
        // X64-NOT: mov {{r[0-9a-z]+}}, 0x
        ulong sum = 0;
        for (int i = 0; i < values.Length; i++)
        {
            sum += (values[i] ^ 0x9E3779B97F4A7C15UL) * 0x9E3779B97F4A7C15UL;
        }
        return sum;
    }

    [Fact]
    public static void TestEntryPoint()
    {
        ulong constant = ulong.Parse("11400714819323198485");
        Assert.Equal(unchecked((constant * constant) + ((1 ^ constant) * constant)), SumInLoop([0, 1]));
    }
}
