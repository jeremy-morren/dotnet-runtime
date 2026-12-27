// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.

// (x << c1) | (x >>> c2) is a rotate when c1 + c2 is the bit size of the element.

using System;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.Intrinsics;
using Xunit;

namespace TestVectorRotate
{
    public class Program
    {
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static Vector128<uint> RotateLeftUInt32(Vector128<uint> x)
        {
            //ARM64: shl {{v[0-9]+}}.4s, {{v[0-9]+}}.4s, #13
            //ARM64-NEXT: sri {{v[0-9]+}}.4s, {{v[0-9]+}}.4s, #19
            //ARM64-NOT: orr
            return (x << 13) | (x >>> 19);
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static Vector128<int> RotateLeftInt32Xor(Vector128<int> x)
        {
            //ARM64: shl {{v[0-9]+}}.4s, {{v[0-9]+}}.4s, #1
            //ARM64-NEXT: sri {{v[0-9]+}}.4s, {{v[0-9]+}}.4s, #31
            //ARM64-NOT: eor
            return (x << 1) ^ (x >>> 31);
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static Vector128<ulong> RotateRightUInt64(Vector128<ulong> x)
        {
            //ARM64: shl {{v[0-9]+}}.2d, {{v[0-9]+}}.2d, #57
            //ARM64-NEXT: sri {{v[0-9]+}}.2d, {{v[0-9]+}}.2d, #7
            //ARM64-NOT: orr
            return (x >>> 7) | (x << 57);
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static Vector128<ushort> RotateLeftUInt16(Vector128<ushort> x)
        {
            //ARM64: shl {{v[0-9]+}}.8h, {{v[0-9]+}}.8h, #5
            //ARM64-NEXT: sri {{v[0-9]+}}.8h, {{v[0-9]+}}.8h, #11
            //ARM64-NOT: orr
            return (x << 5) | (x >>> 11);
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static Vector128<short> SwapBytesInt16(Vector128<short> x)
        {
            //ARM64: rev16 {{v[0-9]+}}.16b, {{v[0-9]+}}.16b
            //ARM64-NOT: orr
            return (x << 8) | (x >>> 8);
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static Vector128<uint> SwapHalvesUInt32(Vector128<uint> x)
        {
            //ARM64: rev32 {{v[0-9]+}}.8h, {{v[0-9]+}}.8h
            //ARM64-NOT: orr
            return (x << 16) | (x >>> 16);
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static Vector128<ulong> SwapHalvesUInt64(Vector128<ulong> x)
        {
            //ARM64: rev64 {{v[0-9]+}}.4s, {{v[0-9]+}}.4s
            //ARM64-NOT: orr
            return (x >>> 32) | (x << 32);
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static Vector64<uint> RotateLeftVector64(Vector64<uint> x)
        {
            //ARM64: shl {{v[0-9]+}}.2s, {{v[0-9]+}}.2s, #7
            //ARM64-NEXT: sri {{v[0-9]+}}.2s, {{v[0-9]+}}.2s, #25
            //ARM64-NOT: orr
            return (x << 7) | (x >>> 25);
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static Vector64<ulong> RotateLeftVector64Long(Vector64<ulong> x) => (x << 7) | (x >>> 57);

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static Vector128<byte> RotateLeftByte(Vector128<byte> x) => (x << 3) | (x >>> 5);

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static Vector256<uint> RotateLeftVector256(Vector256<uint> x) => (x << 13) | (x >>> 19);

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static Vector512<ulong> RotateLeftVector512(Vector512<ulong> x) => (x << 32) ^ (x >>> 32);

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static Vector128<uint> RotateLeftFromMemory(ref Vector128<uint> x) => (x << 13) | (x >>> 19);

        // The shapes below look alike but are not rotates.

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static Vector128<int> ArithmeticShift(Vector128<int> x)
        {
            //ARM64-NOT: sri
            //ARM64: orr
            return (x << 13) | (x >> 19);
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static Vector128<uint> CountsTooSmall(Vector128<uint> x)
        {
            //ARM64-NOT: sri
            //ARM64: orr
            return (x << 13) | (x >>> 18);
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static Vector128<uint> DifferentValues(Vector128<uint> x, Vector128<uint> y)
        {
            //ARM64-NOT: sri
            //ARM64: orr
            return (x << 13) | (y >>> 19);
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static Vector128<uint> DifferentElementSizes(Vector128<uint> x)
        {
            //ARM64-NOT: sri
            //ARM64: orr
            return (x << 16) | (x.AsUInt64() >>> 16).AsUInt32();
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static Vector128<uint> ZeroCount(Vector128<uint> x) => (x << 32) | (x >>> 0);

        private static void Check<T>(ReadOnlySpan<T> actual, ReadOnlySpan<T> input, Func<T, T> expected)
        {
            for (int i = 0; i < actual.Length; i++)
            {
                Assert.Equal(expected(input[i]), actual[i]);
            }
        }

        private static T[] ToArray<T>(Vector128<T> value)
        {
            T[] result = new T[Vector128<T>.Count];
            value.CopyTo(result);
            return result;
        }

        [Fact]
        public static void TestRotates()
        {
            Random random = new Random(42);
            byte[] bytes = new byte[64];

            for (int i = 0; i < 100; i++)
            {
                random.NextBytes(bytes);

                Vector512<byte> v512 = Vector512.Create(bytes);
                Vector256<uint> v256 = v512.GetLower().AsUInt32();
                Vector128<byte> v128 = v512.GetLower().GetLower();
                Vector64<byte> v64 = v128.GetLower();

                Vector128<uint> asUInt32 = v128.AsUInt32();
                Check<uint>(ToArray(RotateLeftUInt32(asUInt32)), ToArray(asUInt32), x => BitOperations.RotateLeft(x, 13));
                Check<uint>(ToArray(RotateLeftFromMemory(ref asUInt32)), ToArray(asUInt32), x => BitOperations.RotateLeft(x, 13));
                Check<int>(ToArray(RotateLeftInt32Xor(v128.AsInt32())), ToArray(v128.AsInt32()), x => int.RotateLeft(x, 1));
                Check<ulong>(ToArray(RotateRightUInt64(v128.AsUInt64())), ToArray(v128.AsUInt64()), x => BitOperations.RotateRight(x, 7));
                Check<ushort>(ToArray(RotateLeftUInt16(v128.AsUInt16())), ToArray(v128.AsUInt16()), x => ushort.RotateLeft(x, 5));
                Check<short>(ToArray(SwapBytesInt16(v128.AsInt16())), ToArray(v128.AsInt16()), x => short.RotateLeft(x, 8));
                Check<uint>(ToArray(SwapHalvesUInt32(asUInt32)), ToArray(asUInt32), x => BitOperations.RotateLeft(x, 16));
                Check<ulong>(ToArray(SwapHalvesUInt64(v128.AsUInt64())), ToArray(v128.AsUInt64()), x => BitOperations.RotateLeft(x, 32));
                Check<byte>(ToArray(RotateLeftByte(v128)), ToArray(v128), x => byte.RotateLeft(x, 3));

                Vector64<uint> rotated64 = RotateLeftVector64(v64.AsUInt32());
                Vector64<ulong> rotated64Long = RotateLeftVector64Long(v64.AsUInt64());
                Assert.Equal(BitOperations.RotateLeft(v64.AsUInt32()[0], 7), rotated64[0]);
                Assert.Equal(BitOperations.RotateLeft(v64.AsUInt32()[1], 7), rotated64[1]);
                Assert.Equal(BitOperations.RotateLeft(v64.AsUInt64()[0], 7), rotated64Long[0]);

                Vector256<uint> rotated256 = RotateLeftVector256(v256);
                for (int j = 0; j < Vector256<uint>.Count; j++)
                {
                    Assert.Equal(BitOperations.RotateLeft(v256[j], 13), rotated256[j]);
                }

                Vector512<ulong> rotated512 = RotateLeftVector512(v512.AsUInt64());
                for (int j = 0; j < Vector512<ulong>.Count; j++)
                {
                    Assert.Equal(BitOperations.RotateLeft(v512.AsUInt64()[j], 32), rotated512[j]);
                }
            }
        }

        [Fact]
        public static void TestNotRotates()
        {
            Vector128<uint> x = Vector128.Create(0x80000001u, 0x12345678u, 0xFFFFFFFFu, 0xFEDCBA98u);
            Vector128<uint> y = Vector128.Create(0x0F0F0F0Fu, 0x87654321u, 0u, 0x89ABCDEFu);

            Check<int>(ToArray(ArithmeticShift(x.AsInt32())), ToArray(x.AsInt32()), v => (v << 13) | (v >> 19));
            Check<uint>(ToArray(CountsTooSmall(x)), ToArray(x), v => (v << 13) | (v >>> 18));

            // A shift by the element size has no effect on the operators, whose count is masked
            Check<uint>(ToArray(ZeroCount(x)), ToArray(x), v => v);

            Vector128<uint> different = DifferentValues(x, y);
            for (int i = 0; i < Vector128<uint>.Count; i++)
            {
                Assert.Equal((x[i] << 13) | (y[i] >>> 19), different[i]);
            }

            Vector128<ulong> shifted = Vector128.Create(x.AsUInt64()[0] >>> 16, x.AsUInt64()[1] >>> 16);
            Vector128<uint> sizes = DifferentElementSizes(x);
            for (int i = 0; i < Vector128<uint>.Count; i++)
            {
                Assert.Equal((x[i] << 16) | shifted.AsUInt32()[i], sizes[i]);
            }
        }
    }
}
