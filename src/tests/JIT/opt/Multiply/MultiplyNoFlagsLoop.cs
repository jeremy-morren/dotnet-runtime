// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.

// mulx takes its first operand in EDX. A local that is live across it must be
// allocated to another register rather than spilled and reloaded in the loop.

using System;
using System.Runtime.CompilerServices;
using System.Runtime.Intrinsics.X86;
using Xunit;

public class MultiplyNoFlagsLoop
{
    private const ulong Multiplier = 0x9E3779B97F4A7C15UL;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static ulong MultiplyFold(ulong left, ulong right) => Bmi2.X64.MultiplyNoFlags(left, right) ^ (left * right);

    // The seed arrives in EDX, on Windows as the second argument and on Unix as the third.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static ulong FoldWindows(ref ulong values, ulong seed, nuint count)
    {
        // X64-WINDOWS-NOT: {{\[rsp|\[rbp-}}
        // X64-WINDOWS: mulx
        // X64-WINDOWS-NOT: {{\[rsp|\[rbp-}}
        ulong fold = seed;
        ulong sum = seed;
        for (nuint i = 0; i + 1 < count; i += 2)
        {
            fold = MultiplyFold(Unsafe.Add(ref values, i) ^ Multiplier, Unsafe.Add(ref values, i + 1) ^ fold);
            sum += MultiplyFold(Unsafe.Add(ref values, i), Multiplier);
        }
        return fold ^ sum;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static ulong FoldUnix(ref ulong values, nuint count, ulong seed)
    {
        // X64-LINUX-NOT: {{\[rsp|\[rbp-}}
        // X64-LINUX: mulx
        // X64-LINUX-NOT: {{\[rsp|\[rbp-}}
        ulong fold = seed;
        ulong sum = seed;
        for (nuint i = 0; i + 1 < count; i += 2)
        {
            fold = MultiplyFold(Unsafe.Add(ref values, i) ^ Multiplier, Unsafe.Add(ref values, i + 1) ^ fold);
            sum += MultiplyFold(Unsafe.Add(ref values, i), Multiplier);
        }
        return fold ^ sum;
    }

    [Fact]
    public static void TestEntryPoint()
    {
        if (!Bmi2.X64.IsSupported)
        {
            return;
        }

        ulong[] values = [0, 1, 0x8000000000000000, 0xFFFFFFFFFFFFFFFF, 0x0123456789ABCDEF, 0xFEDCBA9876543210];
        const ulong Seed = 12345;

        ulong fold = Seed;
        ulong sum = Seed;
        for (int i = 0; i < values.Length; i += 2)
        {
            fold = Reference(values[i] ^ Multiplier, values[i + 1] ^ fold);
            sum += Reference(values[i], Multiplier);
        }

        Assert.Equal(fold ^ sum, FoldWindows(ref values[0], Seed, (nuint)values.Length));
        Assert.Equal(fold ^ sum, FoldUnix(ref values[0], (nuint)values.Length, Seed));

        static ulong Reference(ulong left, ulong right)
        {
            UInt128 product = (UInt128)left * right;
            return (ulong)(product >> 64) ^ (ulong)product;
        }
    }
}
