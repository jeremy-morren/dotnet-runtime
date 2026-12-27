// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.

using System;
using System.Runtime.CompilerServices;
using Xunit;

public class FoldNullChecks
{
    private struct TwoLongs
    {
        public long First;
        public long Second;
    }

    private class Holder
    {
        public long Pad;
        public TwoLongs Value;
    }

    private static int s_static;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static bool AreEqual(ref TwoLongs left, ref TwoLongs right) =>
        (left.First == right.First) && (left.Second == right.Second);

    // Both null checks fold into the first load from the same object, past each other.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static bool CompareFields(Holder left, Holder right)
    {
        // X64-NOT: cmp {{ *}}dword ptr
        // ARM64-NOT: wzr, [
        return AreEqual(ref left.Value, ref right.Value);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static bool CompareFieldsInTry(Holder left, Holder right, ref int state)
    {
        try
        {
            state = 1;
            bool result = AreEqual(ref left.Value, ref right.Value);
            state = 2;
            return result;
        }
        catch (NullReferenceException) when (state == 1)
        {
            state = 3;
            return false;
        }
    }

    // The remaining methods have a different side effect between the null check and the load.

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static bool CompareElements(Holder[] left, int i, Holder[] right, int j) =>
        AreEqual(ref left[i].Value, ref right[j].Value);

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static long DivideBetween(Holder holder, int x, int y)
    {
        ref long first = ref holder.Value.First;
        int quotient = x / y;
        return first + quotient;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static long StoreBetween(Holder holder, Holder other)
    {
        ref long first = ref holder.Value.First;
        long value = other.Pad;
        s_static = 1;
        return first + value;
    }

    [Fact]
    public static void NullChecksAreFolded()
    {
        Holder a = new Holder { Value = new TwoLongs { First = 1, Second = 2 } };
        Holder b = new Holder { Value = new TwoLongs { First = 1, Second = 2 } };
        Holder c = new Holder { Value = new TwoLongs { First = 1, Second = 3 } };

        Assert.True(CompareFields(a, b));
        Assert.False(CompareFields(a, c));
        Assert.Throws<NullReferenceException>(() => CompareFields(null, b));
        Assert.Throws<NullReferenceException>(() => CompareFields(a, null));
        Assert.Throws<NullReferenceException>(() => CompareFields(null, null));
    }

    [Fact]
    public static void NullChecksInTry()
    {
        Holder a = new Holder();
        int state = 0;
        Assert.True(CompareFieldsInTry(a, a, ref state));
        Assert.Equal(2, state);
        Assert.False(CompareFieldsInTry(null, a, ref state));
        Assert.Equal(3, state);
        Assert.False(CompareFieldsInTry(a, null, ref state));
        Assert.Equal(3, state);
    }

    [Fact]
    public static void NullChecksStayBeforeOtherSideEffects()
    {
        Holder[] full = new Holder[] { new Holder() };
        Holder[] empty = new Holder[] { null };

        Assert.True(CompareElements(full, 0, full, 0));
        Assert.Throws<NullReferenceException>(() => CompareElements(empty, 0, full, 1));
        Assert.Throws<IndexOutOfRangeException>(() => CompareElements(full, 0, full, 1));
        Assert.Throws<NullReferenceException>(() => CompareElements(full, 0, empty, 0));

        Assert.Equal(2, DivideBetween(full[0], 4, 2));
        Assert.Throws<NullReferenceException>(() => DivideBetween(null, 4, 0));
        Assert.Throws<DivideByZeroException>(() => DivideBetween(full[0], 4, 0));

        s_static = 0;
        Assert.Throws<NullReferenceException>(() => StoreBetween(null, full[0]));
        Assert.Throws<NullReferenceException>(() => StoreBetween(full[0], null));
        Assert.Equal(0, s_static);
        Assert.Equal(0, StoreBetween(full[0], full[0]));
        Assert.Equal(1, s_static);
    }
}
