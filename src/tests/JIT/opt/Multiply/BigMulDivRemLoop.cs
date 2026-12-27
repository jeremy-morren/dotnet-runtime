// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.

// BigMul and DivRem define EAX and EDX. A local that is live across them must be
// allocated to another register rather than spilled and reloaded around each one.

using System;
using System.Runtime.CompilerServices;
using System.Runtime.Intrinsics.X86;
using Xunit;

public class BigMulDivRemLoop
{
    private const ulong Multiplier = 0x9E3779B97F4A7C15UL;

    private static readonly ulong[] s_values =
        [0, 1, 2, 0x7FFFFFFFFFFFFFFF, 0x8000000000000000, 0xFFFFFFFFFFFFFFFF, 0x0123456789ABCDEF, 0xFEDCBA9876543210];

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static ulong SumBigMul(ulong[] values)
    {
        // X64-NOT: {{\[rsp|\[rbp-}}
        // X64: mul
        // X64-NOT: {{\[rsp|\[rbp-}}
        ulong sum = 0;
        for (int i = 0; i < values.Length; i++)
        {
            ulong high = Math.BigMul(values[i], Multiplier, out ulong low);
            sum += high ^ low;
        }
        return sum;
    }

    // The multiplier arrives in EDX on Windows and is live across every multiply.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static ulong SumBigMulArg(ulong[] values, ulong multiplier)
    {
        // X64-NOT: {{\[rsp|\[rbp-}}
        // X64: mul
        // X64-NOT: {{\[rsp|\[rbp-}}
        ulong sum = 0;
        for (int i = 0; i < values.Length; i++)
        {
            ulong high = Math.BigMul(values[i], multiplier, out ulong low);
            sum += high ^ low;
        }
        return sum;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static long SumBigMulSigned(long[] values, long multiplier)
    {
        long sum = 0;
        for (int i = 0; i < values.Length; i++)
        {
            long high = Math.BigMul(values[i], multiplier, out long low);
            sum += high ^ low;
        }
        return sum;
    }

#pragma warning disable SYSLIB5004 // X86Base.DivRem is experimental
    // The divisor and the sum are live across the division.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static ulong DivRemByLimb(ulong[] values, ulong divisor, out ulong remainder)
    {
        // X64-NOT: {{\[rbp-}}
        // X64: div
        ulong sum = 0;
        ulong rem = 0;
        for (int i = 0; i < values.Length; i++)
        {
            (ulong quotient, rem) = X86Base.X64.DivRem(values[i], rem, divisor);
            sum += quotient;
        }
        remainder = rem;
        return sum;
    }
#pragma warning restore SYSLIB5004

    [Fact]
    public static void TestBigMul()
    {
        ulong expected = 0;
        foreach (ulong value in s_values)
        {
            UInt128 product = (UInt128)value * Multiplier;
            expected += (ulong)(product >> 64) ^ (ulong)product;
        }

        Assert.Equal(expected, SumBigMul(s_values));
        Assert.Equal(expected, SumBigMulArg(s_values, Multiplier));
    }

    [Fact]
    public static void TestBigMulSigned()
    {
        long[] values = Array.ConvertAll(s_values, static v => (long)v);
        long expected = 0;
        foreach (long value in values)
        {
            Int128 product = (Int128)value * unchecked((long)Multiplier);
            expected += (long)(product >> 64) ^ (long)product;
        }

        Assert.Equal(expected, SumBigMulSigned(values, unchecked((long)Multiplier)));
    }

    [Theory]
    [InlineData(3UL)]
    [InlineData(0x8000000000000001UL)]
    [InlineData(0xFFFFFFFFFFFFFFFFUL)]
    public static void TestDivRem(ulong divisor)
    {
        if (!X86Base.X64.IsSupported)
        {
            return;
        }

        ulong expected = 0;
        ulong expectedRemainder = 0;
        foreach (ulong value in s_values)
        {
            UInt128 dividend = new UInt128(expectedRemainder, value);
            expected += (ulong)(dividend / divisor);
            expectedRemainder = (ulong)(dividend % divisor);
        }

        Assert.Equal(expected, DivRemByLimb(s_values, divisor, out ulong remainder));
        Assert.Equal(expectedRemainder, remainder);
    }
}
