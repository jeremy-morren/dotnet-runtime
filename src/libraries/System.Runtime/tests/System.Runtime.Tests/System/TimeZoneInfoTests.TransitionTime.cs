// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.

using System.Buffers.Binary;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Formatters.Binary;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.DotNet.RemoteExecutor;
using Xunit;

namespace System.Tests
{
    public static partial class TimeZoneInfoTests
    {
        // RFC 9636 section 3.3.2: TZ rule times are [+|-]hh[:mm[:ss]] with -167 <= hh <= 167, so the largest magnitude is 167:59:59.
        private const long MaxValidOffsetTicks = (167 * TimeSpan.TicksPerHour) + (59 * TimeSpan.TicksPerMinute) + (59 * TimeSpan.TicksPerSecond);

        public static TheoryData<long, long> TransitionTimeOffsetData => new TheoryData<long, long>
        {
            // offset ticks, expected TimeOfDay ticks
            { 0, 0 },
            { TimeSpan.FromHours(2).Ticks, TimeSpan.FromHours(2).Ticks },
            { TimeSpan.FromHours(24).Ticks, 0 },                                        // Africa/Cairo "/24"
            { TimeSpan.FromHours(26).Ticks, TimeSpan.FromHours(2).Ticks },              // Asia/Jerusalem "/26"
            { TimeSpan.FromHours(50).Ticks, TimeSpan.FromHours(2).Ticks },              // Asia/Gaza "/50"
            { TimeSpan.FromHours(-1).Ticks, TimeSpan.FromHours(23).Ticks },             // America/Nuuk "/-1"
            { new TimeSpan(-2, -30, 0).Ticks, new TimeSpan(21, 30, 0).Ticks },
            { MaxValidOffsetTicks, new TimeSpan(23, 59, 59).Ticks },                    // +167:59:59, the RFC 9636 maximum
            { -MaxValidOffsetTicks, TimeSpan.TicksPerSecond },                           // -167:59:59, the RFC 9636 minimum
        };

        [Theory]
        [MemberData(nameof(TransitionTimeOffsetData))]
        public static void TransitionTime_FixedDateRule_WithOffset(long offsetTicks, long expectedTimeOfDayTicks)
        {
            TimeZoneInfo.TransitionTime t = TimeZoneInfo.TransitionTime.CreateFixedDateRule(new TimeSpan(offsetTicks), 10, 31);

            Assert.True(t.IsFixedDateRule);
            Assert.Equal(new TimeSpan(offsetTicks), t.Offset);
            Assert.Equal(new DateTime(expectedTimeOfDayTicks), t.TimeOfDay);
            Assert.Equal(DateTimeKind.Unspecified, t.TimeOfDay.Kind);
            Assert.Equal(10, t.Month);
            Assert.Equal(31, t.Day);
            Assert.Equal(1, t.Week);
            Assert.Equal(DayOfWeek.Sunday, t.DayOfWeek);
        }

        [Theory]
        [MemberData(nameof(TransitionTimeOffsetData))]
        public static void TransitionTime_FloatingDateRule_WithOffset(long offsetTicks, long expectedTimeOfDayTicks)
        {
            TimeZoneInfo.TransitionTime t = TimeZoneInfo.TransitionTime.CreateFloatingDateRule(new TimeSpan(offsetTicks), 3, 4, DayOfWeek.Thursday);

            Assert.False(t.IsFixedDateRule);
            Assert.Equal(new TimeSpan(offsetTicks), t.Offset);
            Assert.Equal(new DateTime(expectedTimeOfDayTicks), t.TimeOfDay);
            Assert.Equal(3, t.Month);
            Assert.Equal(4, t.Week);
            Assert.Equal(DayOfWeek.Thursday, t.DayOfWeek);
            Assert.Equal(1, t.Day);
        }

        [Theory]
        [InlineData(1, 1)]
        [InlineData(12, 31)]
        public static void TransitionTime_FixedDateRule_AllFieldsRoundTrip(int month, int day)
        {
            DateTime timeOfDay = new DateTime(1, 1, 1, 23, 59, 59, 999);
            TimeZoneInfo.TransitionTime t = TimeZoneInfo.TransitionTime.CreateFixedDateRule(timeOfDay, month, day);

            Assert.Equal(timeOfDay, t.TimeOfDay);
            Assert.Equal(timeOfDay.TimeOfDay, t.Offset);
            Assert.Equal(month, t.Month);
            Assert.Equal(day, t.Day);
        }

        [Theory]
        [InlineData(1, 1, DayOfWeek.Sunday)]
        [InlineData(12, 5, DayOfWeek.Saturday)]
        public static void TransitionTime_FloatingDateRule_AllFieldsRoundTrip(int month, int week, DayOfWeek dayOfWeek)
        {
            DateTime timeOfDay = new DateTime(1, 1, 1, 0, 0, 0, 1);
            TimeZoneInfo.TransitionTime t = TimeZoneInfo.TransitionTime.CreateFloatingDateRule(timeOfDay, month, week, dayOfWeek);

            Assert.Equal(timeOfDay, t.TimeOfDay);
            Assert.Equal(timeOfDay.TimeOfDay, t.Offset);
            Assert.Equal(month, t.Month);
            Assert.Equal(week, t.Week);
            Assert.Equal(dayOfWeek, t.DayOfWeek);
        }

        [Fact]
        public static void TransitionTime_Default()
        {
            TimeZoneInfo.TransitionTime t = default;

            Assert.Equal(0, t.Month);
            Assert.Equal(0, t.Week);
            Assert.Equal(0, t.Day);
            Assert.Equal(DayOfWeek.Sunday, t.DayOfWeek);
            Assert.False(t.IsFixedDateRule);
            Assert.Equal(DateTime.MinValue, t.TimeOfDay);
            Assert.Equal(TimeSpan.Zero, t.Offset);
            Assert.Equal(default(TimeZoneInfo.TransitionTime), t);
        }

        [Fact]
        public static void TransitionTime_Equality_TakesOffsetIntoAccount()
        {
            TimeZoneInfo.TransitionTime twoAm = TimeZoneInfo.TransitionTime.CreateFloatingDateRule(new DateTime(1, 1, 1, 2, 0, 0), 3, 4, DayOfWeek.Thursday);
            TimeZoneInfo.TransitionTime twoAmOffset = TimeZoneInfo.TransitionTime.CreateFloatingDateRule(TimeSpan.FromHours(2), 3, 4, DayOfWeek.Thursday);
            TimeZoneInfo.TransitionTime twentySixHours = TimeZoneInfo.TransitionTime.CreateFloatingDateRule(TimeSpan.FromHours(26), 3, 4, DayOfWeek.Thursday);

            // Same normalized TimeOfDay, but different days.
            Assert.Equal(twoAm.TimeOfDay, twentySixHours.TimeOfDay);

            Assert.True(twoAm == twoAmOffset);
            Assert.True(twoAm.Equals(twoAmOffset));
            Assert.True(twoAm.Equals((object)twoAmOffset));
            Assert.Equal(twoAm.GetHashCode(), twoAmOffset.GetHashCode());

            Assert.True(twoAm != twentySixHours);
            Assert.False(twoAm.Equals(twentySixHours));
            Assert.False(twoAm.Equals((object)twentySixHours));
        }

        [Fact]
        public static void TransitionTime_Equality_FixedAndFloatingDiffer()
        {
            TimeZoneInfo.TransitionTime fixedRule = TimeZoneInfo.TransitionTime.CreateFixedDateRule(TimeSpan.Zero, 1, 1);
            TimeZoneInfo.TransitionTime floatingRule = TimeZoneInfo.TransitionTime.CreateFloatingDateRule(TimeSpan.Zero, 1, 1, DayOfWeek.Sunday);

            // The public properties of these two rules are identical; only IsFixedDateRule differs.
            Assert.Equal(fixedRule.Week, floatingRule.Week);
            Assert.Equal(fixedRule.Day, floatingRule.Day);
            Assert.Equal(fixedRule.DayOfWeek, floatingRule.DayOfWeek);
            Assert.NotEqual(fixedRule, floatingRule);
        }

        [Theory]
        [InlineData(MaxValidOffsetTicks + TimeSpan.TicksPerMillisecond)]
        [InlineData(-MaxValidOffsetTicks - TimeSpan.TicksPerMillisecond)]
        [InlineData(168 * TimeSpan.TicksPerHour)]
        [InlineData(-168 * TimeSpan.TicksPerHour)]
        [InlineData(7 * TimeSpan.TicksPerDay)]
        [InlineData(-7 * TimeSpan.TicksPerDay)]
        [InlineData(long.MaxValue)]
        [InlineData(long.MinValue)]
        public static void TransitionTime_Offset_OutOfRange_Throws(long offsetTicks)
        {
            AssertExtensions.Throws<ArgumentOutOfRangeException>("offset", () => TimeZoneInfo.TransitionTime.CreateFixedDateRule(new TimeSpan(offsetTicks), 1, 1));
            AssertExtensions.Throws<ArgumentOutOfRangeException>("offset", () => TimeZoneInfo.TransitionTime.CreateFloatingDateRule(new TimeSpan(offsetTicks), 1, 1, DayOfWeek.Sunday));
        }

        [Theory]
        [InlineData(MaxValidOffsetTicks)]
        [InlineData(-MaxValidOffsetTicks)]
        [InlineData(MaxValidOffsetTicks - TimeSpan.TicksPerMillisecond)]
        public static void TransitionTime_Offset_Boundary_Accepted(long offsetTicks)
        {
            Assert.Equal(new TimeSpan(offsetTicks), TimeZoneInfo.TransitionTime.CreateFixedDateRule(new TimeSpan(offsetTicks), 1, 1).Offset);
            Assert.Equal(new TimeSpan(offsetTicks), TimeZoneInfo.TransitionTime.CreateFloatingDateRule(new TimeSpan(offsetTicks), 1, 1, DayOfWeek.Sunday).Offset);
        }

        [Theory]
        [InlineData(1)]
        [InlineData(-1)]
        [InlineData(TimeSpan.TicksPerHour + 1)]
        public static void TransitionTime_Offset_SubMillisecond_Throws(long offsetTicks)
        {
            AssertExtensions.Throws<ArgumentException>("offset", () => TimeZoneInfo.TransitionTime.CreateFixedDateRule(new TimeSpan(offsetTicks), 1, 1));
            AssertExtensions.Throws<ArgumentException>("offset", () => TimeZoneInfo.TransitionTime.CreateFloatingDateRule(new TimeSpan(offsetTicks), 1, 1, DayOfWeek.Sunday));
        }

        [Fact]
        public static void TransitionTime_Offset_InvalidDateComponents_Throws()
        {
            AssertExtensions.Throws<ArgumentOutOfRangeException>("month", () => TimeZoneInfo.TransitionTime.CreateFixedDateRule(TimeSpan.Zero, 0, 1));
            AssertExtensions.Throws<ArgumentOutOfRangeException>("month", () => TimeZoneInfo.TransitionTime.CreateFixedDateRule(TimeSpan.Zero, 13, 1));
            AssertExtensions.Throws<ArgumentOutOfRangeException>("day", () => TimeZoneInfo.TransitionTime.CreateFixedDateRule(TimeSpan.Zero, 1, 0));
            AssertExtensions.Throws<ArgumentOutOfRangeException>("day", () => TimeZoneInfo.TransitionTime.CreateFixedDateRule(TimeSpan.Zero, 1, 32));
            AssertExtensions.Throws<ArgumentOutOfRangeException>("week", () => TimeZoneInfo.TransitionTime.CreateFloatingDateRule(TimeSpan.Zero, 1, 0, DayOfWeek.Sunday));
            AssertExtensions.Throws<ArgumentOutOfRangeException>("week", () => TimeZoneInfo.TransitionTime.CreateFloatingDateRule(TimeSpan.Zero, 1, 6, DayOfWeek.Sunday));
            AssertExtensions.Throws<ArgumentOutOfRangeException>("dayOfWeek", () => TimeZoneInfo.TransitionTime.CreateFloatingDateRule(TimeSpan.Zero, 1, 1, (DayOfWeek)7));
            AssertExtensions.Throws<ArgumentOutOfRangeException>("dayOfWeek", () => TimeZoneInfo.TransitionTime.CreateFloatingDateRule(TimeSpan.Zero, 1, 1, (DayOfWeek)(-1)));
        }

        [Fact]
        public static void TransitionTime_DateTime_ValidationOrderUnchanged()
        {
            // An invalid month is reported before a time of day with sub-millisecond ticks, as before.
            AssertExtensions.Throws<ArgumentOutOfRangeException>("month", () => TimeZoneInfo.TransitionTime.CreateFixedDateRule(new DateTime(1), 0, 1));
            // An invalid kind is reported before an invalid month.
            AssertExtensions.Throws<ArgumentException>("timeOfDay", () => TimeZoneInfo.TransitionTime.CreateFixedDateRule(new DateTime(0, DateTimeKind.Utc), 0, 1));
            AssertExtensions.Throws<ArgumentException>("timeOfDay", () => TimeZoneInfo.TransitionTime.CreateFixedDateRule(new DateTime(1), 1, 1));
            AssertExtensions.Throws<ArgumentException>("timeOfDay", () => TimeZoneInfo.TransitionTime.CreateFixedDateRule(new DateTime(1, 1, 2), 1, 1));
        }

        private static SerializationInfo GetObjectData(TimeZoneInfo.TransitionTime t)
        {
            var info = new SerializationInfo(typeof(TimeZoneInfo.TransitionTime), new FormatterConverter());
            ((ISerializable)t).GetObjectData(info, default);
            return info;
        }

        private static bool ContainsEntry(SerializationInfo info, string name)
        {
            foreach (SerializationEntry entry in info)
            {
                if (entry.Name == name)
                {
                    return true;
                }
            }
            return false;
        }

        public static IEnumerable<object[]> NormalTransitionTimes()
        {
            // Offsets in [0, 1 day): representable by TimeOfDay, built through both factories.
            yield return new object[] { TimeZoneInfo.TransitionTime.CreateFloatingDateRule(new DateTime(1, 1, 1, 2, 0, 0), 3, 5, DayOfWeek.Sunday) };
            yield return new object[] { TimeZoneInfo.TransitionTime.CreateFixedDateRule(new DateTime(1, 1, 1, 23, 59, 59, 999), 12, 31) };
            yield return new object[] { TimeZoneInfo.TransitionTime.CreateFloatingDateRule(TimeSpan.FromHours(2), 3, 5, DayOfWeek.Sunday) };
            yield return new object[] { TimeZoneInfo.TransitionTime.CreateFixedDateRule(TimeSpan.Zero, 1, 1) };
            yield return new object[] { TimeZoneInfo.TransitionTime.CreateFixedDateRule(TimeSpan.FromDays(1) - TimeSpan.FromMilliseconds(1), 6, 15) };
        }

        public static IEnumerable<object[]> ShiftedTransitionTimes()
        {
            // Offsets outside [0, 1 day): not representable by TimeOfDay.
            yield return new object[] { TimeZoneInfo.TransitionTime.CreateFloatingDateRule(TimeSpan.FromHours(26), 3, 4, DayOfWeek.Thursday) };
            yield return new object[] { TimeZoneInfo.TransitionTime.CreateFloatingDateRule(TimeSpan.FromHours(-1), 3, 5, DayOfWeek.Sunday) };
            yield return new object[] { TimeZoneInfo.TransitionTime.CreateFixedDateRule(TimeSpan.FromHours(24), 10, 31) };
            yield return new object[] { TimeZoneInfo.TransitionTime.CreateFixedDateRule(TimeSpan.FromMilliseconds(-1), 1, 1) };
            yield return new object[] { TimeZoneInfo.TransitionTime.CreateFloatingDateRule(new TimeSpan(167, 59, 59), 3, 4, DayOfWeek.Thursday) };
            yield return new object[] { TimeZoneInfo.TransitionTime.CreateFloatingDateRule(-new TimeSpan(167, 59, 59), 3, 4, DayOfWeek.Thursday) };
        }

        [Theory]
        [MemberData(nameof(NormalTransitionTimes))]
        public static void TransitionTime_GetObjectData_Normal_WritesTimeOfDayNotOffset(TimeZoneInfo.TransitionTime t)
        {
            SerializationInfo info = GetObjectData(t);

            Assert.Equal(6, info.MemberCount);
            Assert.True(ContainsEntry(info, "TimeOfDay"));
            Assert.False(ContainsEntry(info, "Offset"));
            Assert.Equal(t.TimeOfDay, info.GetDateTime("TimeOfDay"));
            Assert.Equal((byte)t.Month, info.GetByte("Month"));
            Assert.Equal((byte)t.Week, info.GetByte("Week"));
            Assert.Equal((byte)t.Day, info.GetByte("Day"));
            Assert.Equal(t.DayOfWeek, (DayOfWeek)info.GetValue("DayOfWeek", typeof(DayOfWeek))!);
            Assert.Equal(t.IsFixedDateRule, info.GetBoolean("IsFixedDateRule"));
        }

        [Theory]
        [MemberData(nameof(ShiftedTransitionTimes))]
        public static void TransitionTime_GetObjectData_Shifted_WritesOffsetNotTimeOfDay(TimeZoneInfo.TransitionTime t)
        {
            SerializationInfo info = GetObjectData(t);

            Assert.Equal(6, info.MemberCount);
            Assert.True(ContainsEntry(info, "Offset"));
            Assert.False(ContainsEntry(info, "TimeOfDay"));
            Assert.Equal(t.Offset, (TimeSpan)info.GetValue("Offset", typeof(TimeSpan))!);
        }

        [Fact]
        public static void TransitionTime_GetObjectData_Default_WritesDefaultTimeOfDay()
        {
            SerializationInfo info = GetObjectData(default);

            Assert.Equal(6, info.MemberCount);
            Assert.False(ContainsEntry(info, "Offset"));
            Assert.Equal(default(DateTime), info.GetDateTime("TimeOfDay"));
            Assert.Equal((byte)0, info.GetByte("Month"));
            Assert.Equal((byte)0, info.GetByte("Week"));
            Assert.Equal((byte)0, info.GetByte("Day"));
            Assert.False(info.GetBoolean("IsFixedDateRule"));
        }

        private static TimeZoneInfo.TransitionTime DeserializeTransitionTime(SerializationInfo info)
        {
            ConstructorInfo ctor = typeof(TimeZoneInfo.TransitionTime).GetConstructor(
                BindingFlags.Instance | BindingFlags.NonPublic, [typeof(SerializationInfo), typeof(StreamingContext)])!;
            try
            {
                return (TimeZoneInfo.TransitionTime)ctor.Invoke([info, default(StreamingContext)]);
            }
            catch (TargetInvocationException e)
            {
                throw e.InnerException!;
            }
        }

        // The exact members an older runtime's GetObjectData wrote: TimeOfDay plus the date components, never Offset.
        private static SerializationInfo CreateLegacySerializationInfo(DateTime timeOfDay, byte month, byte week, byte day, DayOfWeek dayOfWeek, bool isFixedDateRule)
        {
            var info = new SerializationInfo(typeof(TimeZoneInfo.TransitionTime), new FormatterConverter());
            info.AddValue("TimeOfDay", timeOfDay);
            info.AddValue("Month", month);
            info.AddValue("Week", week);
            info.AddValue("Day", day);
            info.AddValue("DayOfWeek", dayOfWeek);
            info.AddValue("IsFixedDateRule", isFixedDateRule);
            return info;
        }

        [ConditionalTheory(typeof(PlatformDetection), nameof(PlatformDetection.IsNotNativeAot))]
        [MemberData(nameof(NormalTransitionTimes))]
        [MemberData(nameof(ShiftedTransitionTimes))]
        public static void TransitionTime_GetObjectData_Deserialize_RoundTrips(TimeZoneInfo.TransitionTime t)
        {
            TimeZoneInfo.TransitionTime roundTripped = DeserializeTransitionTime(GetObjectData(t));

            Assert.Equal(t, roundTripped);
            Assert.Equal(t.Offset, roundTripped.Offset);
            Assert.Equal(t.TimeOfDay, roundTripped.TimeOfDay);
        }

        [ConditionalFact(typeof(PlatformDetection), nameof(PlatformDetection.IsNotNativeAot))]
        public static void TransitionTime_GetObjectData_Deserialize_DefaultRoundTripsToDefault()
        {
            Assert.Equal(default(TimeZoneInfo.TransitionTime), DeserializeTransitionTime(GetObjectData(default)));
        }

        [ConditionalFact(typeof(PlatformDetection), nameof(PlatformDetection.IsNotNativeAot))]
        public static void TransitionTime_Deserialize_LegacyPayload()
        {
            SerializationInfo info = CreateLegacySerializationInfo(new DateTime(1, 1, 1, 2, 0, 0), 3, 1, 15, DayOfWeek.Sunday, isFixedDateRule: true);

            TimeZoneInfo.TransitionTime t = DeserializeTransitionTime(info);

            Assert.Equal(TimeZoneInfo.TransitionTime.CreateFixedDateRule(new DateTime(1, 1, 1, 2, 0, 0), 3, 15), t);
            Assert.Equal(TimeSpan.FromHours(2), t.Offset);
        }

        [ConditionalFact(typeof(PlatformDetection), nameof(PlatformDetection.IsNotNativeAot))]
        public static void TransitionTime_Deserialize_DefaultPayload()
        {
            // default(DateTime) TimeOfDay, no Offset and all-zero date components: the empty instance, as written by
            // older runtimes for the default TransitionTimes of Unix NoDaylightTransitions rules.
            SerializationInfo info = CreateLegacySerializationInfo(default, 0, 0, 0, DayOfWeek.Sunday, isFixedDateRule: false);

            Assert.Equal(default(TimeZoneInfo.TransitionTime), DeserializeTransitionTime(info));
        }

        // BinaryFormatter payload for TransitionTime.CreateFixedDateRule(new DateTime(1, 1, 1, 2, 0, 0), 3, 15), written by .NET Core 2.0.
        private const string LegacyTransitionTimeBinaryFormatterPayload =
            "AAEAAAD/////AQAAAAAAAAAEAQAAACJTeXN0ZW0uVGltZVpvbmVJbmZvK1RyYW5zaXRpb25UaW1lBgAAAAlUaW1lT2ZEYXkFTW9udGgEV2VlawNEYXkJRGF5T2ZXZWVrD0lzRml4ZWREYXRlUnVsZQAAAAADAA0CAgIQU3lzdGVtLkRheU9mV2VlawEA0IjDEAAAAAMBDwT+////EFN5c3RlbS5EYXlPZldlZWsBAAAAB3ZhbHVlX18ACAAAAAABCw==";

#pragma warning disable SYSLIB0011 // BinaryFormatter serialization is obsolete
        [ConditionalFact(typeof(PlatformDetection), nameof(PlatformDetection.IsBinaryFormatterSupported))]
        public static void TransitionTime_BinaryFormatter_ReadsLegacyPayload()
        {
            using var stream = new MemoryStream(Convert.FromBase64String(LegacyTransitionTimeBinaryFormatterPayload));
            var t = (TimeZoneInfo.TransitionTime)new BinaryFormatter().Deserialize(stream);

            Assert.Equal(TimeZoneInfo.TransitionTime.CreateFixedDateRule(new DateTime(1, 1, 1, 2, 0, 0), 3, 15), t);
            Assert.Equal(TimeSpan.FromHours(2), t.Offset);
        }

        // BinaryFormatter payloads written by .NET Framework 4.8.1 for a net472 application. Unlike .NET Core, .NET Framework writes
        // TransitionTime under TimeZoneInfo's TypeForwardedFrom assembly (System.Core, Version=3.5.0.0). DataContractSerializer
        // payloads from .NET Framework are identical to .NET 10's, so the DcsNet10 payloads below cover .NET Framework as well.
        private const string NetFrameworkFloatingBinaryFormatterPayload =
            "AAEAAAD/////AQAAAAAAAAAMAgAAAE5TeXN0ZW0uQ29yZSwgVmVyc2lvbj0zLjUuMC4wLCBDdWx0dXJlPU5ldXRyYWwsIFB1YmxpY0tleVRva2VuPWI3N2E1YzU2MTkzNGUwODkFAQAAACJTeXN0ZW0uVGltZVpvbmVJbmZvK1RyYW5zaXRpb25UaW1lBgAAAAlUaW1lT2ZEYXkFTW9udGgEV2VlawNEYXkJRGF5T2ZXZWVrD0lzRml4ZWREYXRlUnVsZQAAAAADAA0CAgIQU3lzdGVtLkRheU9mV2VlawECAAAAANCIwxAAAAADBQEE/f///xBTeXN0ZW0uRGF5T2ZXZWVrAQAAAAd2YWx1ZV9fAAgAAAAAAAs=";

        private const string NetFrameworkFixedBinaryFormatterPayload =
            "AAEAAAD/////AQAAAAAAAAAMAgAAAE5TeXN0ZW0uQ29yZSwgVmVyc2lvbj0zLjUuMC4wLCBDdWx0dXJlPU5ldXRyYWwsIFB1YmxpY0tleVRva2VuPWI3N2E1YzU2MTkzNGUwODkFAQAAACJTeXN0ZW0uVGltZVpvbmVJbmZvK1RyYW5zaXRpb25UaW1lBgAAAAlUaW1lT2ZEYXkFTW9udGgEV2VlawNEYXkJRGF5T2ZXZWVrD0lzRml4ZWREYXRlUnVsZQAAAAADAA0CAgIQU3lzdGVtLkRheU9mV2VlawECAAAAAFilyMAAAAAKAQ8E/f///xBTeXN0ZW0uRGF5T2ZXZWVrAQAAAAd2YWx1ZV9fAAgAAAAAAQs=";

        private const string NetFrameworkDefaultBinaryFormatterPayload =
            "AAEAAAD/////AQAAAAAAAAAMAgAAAE5TeXN0ZW0uQ29yZSwgVmVyc2lvbj0zLjUuMC4wLCBDdWx0dXJlPU5ldXRyYWwsIFB1YmxpY0tleVRva2VuPWI3N2E1YzU2MTkzNGUwODkFAQAAACJTeXN0ZW0uVGltZVpvbmVJbmZvK1RyYW5zaXRpb25UaW1lBgAAAAlUaW1lT2ZEYXkFTW9udGgEV2VlawNEYXkJRGF5T2ZXZWVrD0lzRml4ZWREYXRlUnVsZQAAAAADAA0CAgIQU3lzdGVtLkRheU9mV2VlawECAAAAAAAAAAAAAAAAAAAE/f///xBTeXN0ZW0uRGF5T2ZXZWVrAQAAAAd2YWx1ZV9fAAgAAAAAAAs=";

        public static IEnumerable<object[]> NetFrameworkBinaryFormatterPayloads()
        {
            yield return [NetFrameworkFloatingBinaryFormatterPayload, TimeZoneInfo.TransitionTime.CreateFloatingDateRule(new DateTime(1, 1, 1, 2, 0, 0), 3, 5, DayOfWeek.Sunday), TimeSpan.FromHours(2)];
            yield return [NetFrameworkFixedBinaryFormatterPayload, TimeZoneInfo.TransitionTime.CreateFixedDateRule(new DateTime(1, 1, 1, 23, 0, 0), 10, 15), TimeSpan.FromHours(23)];
            yield return [NetFrameworkDefaultBinaryFormatterPayload, default(TimeZoneInfo.TransitionTime), TimeSpan.Zero];
        }

        [ConditionalTheory(typeof(PlatformDetection), nameof(PlatformDetection.IsBinaryFormatterSupported))]
        [MemberData(nameof(NetFrameworkBinaryFormatterPayloads))]
        public static void TransitionTime_BinaryFormatter_ReadsNetFrameworkPayload(string payload, TimeZoneInfo.TransitionTime expected, TimeSpan expectedOffset)
        {
            using var stream = new MemoryStream(Convert.FromBase64String(payload));
            var t = (TimeZoneInfo.TransitionTime)new BinaryFormatter().Deserialize(stream);

            Assert.Equal(expected, t);
            Assert.Equal(expectedOffset, t.Offset);
        }

        [ConditionalTheory(typeof(PlatformDetection), nameof(PlatformDetection.IsBinaryFormatterSupported))]
        [MemberData(nameof(TransitionTimeOffsetData))]
        public static void TransitionTime_BinaryFormatter_RoundTrips(long offsetTicks, long expectedTimeOfDayTicks)
        {
            _ = expectedTimeOfDayTicks;
            TimeZoneInfo.TransitionTime original = TimeZoneInfo.TransitionTime.CreateFloatingDateRule(new TimeSpan(offsetTicks), 3, 4, DayOfWeek.Thursday);

            var formatter = new BinaryFormatter();
            using var stream = new MemoryStream();
            formatter.Serialize(stream, original);
            stream.Position = 0;

            Assert.Equal(original, (TimeZoneInfo.TransitionTime)formatter.Deserialize(stream));
        }
        [ConditionalFact(typeof(PlatformDetection), nameof(PlatformDetection.IsBinaryFormatterSupported))]
        public static void TransitionTime_BinaryFormatter_DefaultRoundTripsToDefault()
        {
            var formatter = new BinaryFormatter();
            using var stream = new MemoryStream();
            formatter.Serialize(stream, default(TimeZoneInfo.TransitionTime));
            stream.Position = 0;

            Assert.Equal(default(TimeZoneInfo.TransitionTime), (TimeZoneInfo.TransitionTime)formatter.Deserialize(stream));
        }
#pragma warning restore SYSLIB0011

        private static TimeZoneInfo CreateZoneWithShiftedTransitions()
        {
            // Modeled on Asia/Jerusalem: "IST-2IDT,M3.4.4/26,M10.5.0".
            TimeZoneInfo.AdjustmentRule rule = TimeZoneInfo.AdjustmentRule.CreateAdjustmentRule(
                new DateTime(2040, 1, 1),
                DateTime.MaxValue.Date,
                TimeSpan.FromHours(1),
                TimeZoneInfo.TransitionTime.CreateFloatingDateRule(TimeSpan.FromHours(26), 3, 4, DayOfWeek.Thursday),
                TimeZoneInfo.TransitionTime.CreateFloatingDateRule(TimeSpan.FromHours(-1), 10, 5, DayOfWeek.Sunday));

            return TimeZoneInfo.CreateCustomTimeZone("Shifted", TimeSpan.FromHours(2), "Shifted", "Shifted Standard", "Shifted Daylight", [rule]);
        }

        [Fact]
        public static void TransitionTime_ToSerializedString_PreservesOffsets()
        {
            TimeZoneInfo zone = CreateZoneWithShiftedTransitions();

            string serialized = zone.ToSerializedString();
            Assert.Contains(";!2;", serialized);

            TimeZoneInfo deserialized = TimeZoneInfo.FromSerializedString(serialized);
            TimeZoneInfo.AdjustmentRule rule = Assert.Single(deserialized.GetAdjustmentRules());

            Assert.Equal(TimeSpan.FromHours(26), rule.DaylightTransitionStart.Offset);
            Assert.Equal(TimeSpan.FromHours(-1), rule.DaylightTransitionEnd.Offset);
            Assert.Equal(zone.GetAdjustmentRules()[0], rule);
            Assert.True(zone.HasSameRules(deserialized));
            Assert.Equal(serialized, deserialized.ToSerializedString());
        }

        [Fact]
        public static void TransitionTime_ToSerializedString_NoShift_NoVersion2Trailer()
        {
            TimeZoneInfo.AdjustmentRule rule = TimeZoneInfo.AdjustmentRule.CreateAdjustmentRule(
                new DateTime(2040, 1, 1),
                DateTime.MaxValue.Date,
                TimeSpan.FromHours(1),
                TimeZoneInfo.TransitionTime.CreateFloatingDateRule(TimeSpan.FromHours(2), 3, 5, DayOfWeek.Sunday),
                TimeZoneInfo.TransitionTime.CreateFloatingDateRule(TimeSpan.FromHours(3), 10, 5, DayOfWeek.Sunday));
            TimeZoneInfo zone = TimeZoneInfo.CreateCustomTimeZone("NoShift", TimeSpan.FromHours(1), "NoShift", "S", "D", [rule]);

            Assert.DoesNotContain(";!2;", zone.ToSerializedString());
        }

        private static TimeZoneInfo CreateShiftedZone(string id, TimeSpan baseOffset, TimeZoneInfo.TransitionTime start, TimeZoneInfo.TransitionTime end)
        {
            TimeZoneInfo.AdjustmentRule rule = TimeZoneInfo.AdjustmentRule.CreateAdjustmentRule(
                new DateTime(2030, 1, 1), DateTime.MaxValue.Date, TimeSpan.FromHours(1), start, end);
            return TimeZoneInfo.CreateCustomTimeZone(id, baseOffset, id, id + " Standard", id + " Daylight", [rule]);
        }

        // Africa/Cairo: "EET-2EEST,M4.5.5/0,M10.5.4/24" - DST ends at 24:00 on the last Thursday of October.
        private static TimeZoneInfo CairoLikeZone => CreateShiftedZone("CairoLike", TimeSpan.FromHours(2),
            TimeZoneInfo.TransitionTime.CreateFloatingDateRule(TimeSpan.Zero, 4, 5, DayOfWeek.Friday),
            TimeZoneInfo.TransitionTime.CreateFloatingDateRule(TimeSpan.FromHours(24), 10, 5, DayOfWeek.Thursday));

        // America/Nuuk: "<-02>2<-01>,M3.5.0/-1,M10.5.0/0" - DST starts at 23:00 on the Saturday before the last Sunday of March.
        private static TimeZoneInfo NuukLikeZone => CreateShiftedZone("NuukLike", TimeSpan.FromHours(-2),
            TimeZoneInfo.TransitionTime.CreateFloatingDateRule(TimeSpan.FromHours(-1), 3, 5, DayOfWeek.Sunday),
            TimeZoneInfo.TransitionTime.CreateFloatingDateRule(TimeSpan.Zero, 10, 5, DayOfWeek.Sunday));

        // Asia/Jerusalem: "IST-2IDT,M3.4.4/26,M10.5.0" - DST starts at 02:00 on the Friday after the 4th Thursday of March,
        // which is not always the last Friday.
        private static TimeZoneInfo JerusalemLikeZone => CreateShiftedZone("JerusalemLike", TimeSpan.FromHours(2),
            TimeZoneInfo.TransitionTime.CreateFloatingDateRule(TimeSpan.FromHours(26), 3, 4, DayOfWeek.Thursday),
            TimeZoneInfo.TransitionTime.CreateFloatingDateRule(TimeSpan.FromHours(2), 10, 5, DayOfWeek.Sunday));

        public static TheoryData<string, string, int> ShiftedTransitionUtcOffsetData => new TheoryData<string, string, int>
        {
            // zone, UTC instant, expected offset in minutes

            // Cairo 2038: last Thursday of October is the 28th; DST ends Oct 29 00:00 local (+03) = Oct 28 21:00Z.
            { "Cairo", "2038-10-27T21:30:00Z", 180 },
            { "Cairo", "2038-10-28T10:00:00Z", 180 },
            { "Cairo", "2038-10-28T20:59:59Z", 180 },
            { "Cairo", "2038-10-28T21:00:00Z", 120 },
            // Cairo 2041: last Thursday of October is the 31st; DST ends Nov 1 00:00 local - the shift crosses into November.
            { "Cairo", "2041-10-31T20:59:59Z", 180 },
            { "Cairo", "2041-10-31T21:00:00Z", 120 },
            // Cairo 2038 start: last Friday of April is the 30th, 00:00 local (+02) = Apr 29 22:00Z.
            { "Cairo", "2038-04-29T21:59:59Z", 120 },
            { "Cairo", "2038-04-29T22:00:00Z", 180 },

            // Nuuk 2040: last Sunday of March is the 25th; DST starts Sat Mar 24 23:00 local (-02) = Mar 25 01:00Z.
            { "Nuuk", "2040-03-25T00:59:59Z", -120 },
            { "Nuuk", "2040-03-25T01:00:00Z", -60 },
            { "Nuuk", "2040-03-25T12:00:00Z", -60 },
            // Nuuk 2040 end: last Sunday of October is the 28th, 00:00 local (-01) = Oct 28 01:00Z.
            { "Nuuk", "2040-10-28T00:59:59Z", -60 },
            { "Nuuk", "2040-10-28T01:00:00Z", -120 },

            // Jerusalem 2040: 4th Thursday of March is the 22nd, so DST starts Fri Mar 23 02:00 local (+02) = Mar 23 00:00Z,
            // a week before the last Friday (Mar 30).
            { "Jerusalem", "2040-03-22T23:59:59Z", 120 },
            { "Jerusalem", "2040-03-23T00:00:00Z", 180 },
            { "Jerusalem", "2040-03-29T12:00:00Z", 180 },
            // Jerusalem 2041: 4th Thursday of March is the 28th; DST starts Fri Mar 29 = the last Friday.
            { "Jerusalem", "2041-03-28T23:59:59Z", 120 },
            { "Jerusalem", "2041-03-29T00:00:00Z", 180 },
        };

        private static TimeZoneInfo GetShiftedZone(string name) => name switch
        {
            "Cairo" => CairoLikeZone,
            "Nuuk" => NuukLikeZone,
            "Jerusalem" => JerusalemLikeZone,
            _ => throw new ArgumentOutOfRangeException(nameof(name)),
        };

        [Theory]
        [MemberData(nameof(ShiftedTransitionUtcOffsetData))]
        public static void ShiftedTransition_GetUtcOffset(string zoneName, string utcInstant, int expectedOffsetMinutes)
        {
            TimeZoneInfo zone = GetShiftedZone(zoneName);
            DateTime utc = DateTime.Parse(utcInstant, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal);

            Assert.Equal(TimeSpan.FromMinutes(expectedOffsetMinutes), zone.GetUtcOffset(utc));
            Assert.Equal(expectedOffsetMinutes != (int)zone.BaseUtcOffset.TotalMinutes, zone.IsDaylightSavingTime(utc));
        }

        [Fact]
        public static void ShiftedTransition_InvalidAndAmbiguousLocalTimes()
        {
            // Nuuk 2040: the gap is Saturday Mar 24 23:00-24:00 local, not Sunday.
            TimeZoneInfo nuuk = NuukLikeZone;
            Assert.True(nuuk.IsInvalidTime(new DateTime(2040, 3, 24, 23, 30, 0)));
            Assert.False(nuuk.IsInvalidTime(new DateTime(2040, 3, 25, 23, 30, 0)));

            // Cairo 2038: the overlap is Thursday Oct 28 23:00-24:00 local, not Wednesday.
            TimeZoneInfo cairo = CairoLikeZone;
            Assert.True(cairo.IsAmbiguousTime(new DateTime(2038, 10, 28, 23, 30, 0)));
            Assert.False(cairo.IsAmbiguousTime(new DateTime(2038, 10, 27, 23, 30, 0)));
        }

        [Fact]
        public static void ShiftedTransition_ConvertTime_RoundTrips()
        {
            TimeZoneInfo cairo = CairoLikeZone;
            // 22:00 local on Thursday Oct 31 is still daylight time; 23:00-24:00 is the ambiguous fall-back hour.
            DateTime utc = new DateTime(2041, 10, 31, 19, 0, 0, DateTimeKind.Utc);

            DateTime local = TimeZoneInfo.ConvertTimeFromUtc(utc, cairo);
            Assert.Equal(new DateTime(2041, 10, 31, 22, 0, 0), local);
            Assert.Equal(utc, TimeZoneInfo.ConvertTimeToUtc(local, cairo));
            Assert.True(cairo.IsAmbiguousTime(new DateTime(2041, 10, 31, 23, 30, 0)));
        }

        [Fact]
        public static void ShiftedTransition_January1WithOffset_IsNotStartOfYearMarker()
        {
            // Jan 1 at 00:00 is the Windows marker for "the year starts in daylight time". Jan 1 + 24h is Jan 2 00:00
            // and must not be treated as that marker even though its TimeOfDay is midnight.
            TimeZoneInfo zone = CreateShiftedZone("Jan2Start", TimeSpan.Zero,
                TimeZoneInfo.TransitionTime.CreateFixedDateRule(TimeSpan.FromHours(24), 1, 1),
                TimeZoneInfo.TransitionTime.CreateFixedDateRule(TimeSpan.Zero, 6, 1));

            Assert.Equal(TimeSpan.Zero, zone.GetUtcOffset(new DateTime(2040, 1, 1, 12, 0, 0, DateTimeKind.Utc)));
            Assert.Equal(TimeSpan.FromHours(1), zone.GetUtcOffset(new DateTime(2040, 1, 2, 12, 0, 0, DateTimeKind.Utc)));

            TimeZoneInfo marker = CreateShiftedZone("Jan1Marker", TimeSpan.Zero,
                TimeZoneInfo.TransitionTime.CreateFixedDateRule(TimeSpan.Zero, 1, 1),
                TimeZoneInfo.TransitionTime.CreateFixedDateRule(TimeSpan.Zero, 6, 1));

            Assert.Equal(TimeSpan.FromHours(1), marker.GetUtcOffset(new DateTime(2040, 1, 1, 12, 0, 0, DateTimeKind.Utc)));
        }

        [Fact]
        public static void ShiftedTransition_UnshiftedRulesBehaveAsBefore()
        {
            // Same rule built through both factories must produce identical results.
            TimeZoneInfo viaDateTime = CreateShiftedZone("ViaDateTime", TimeSpan.FromHours(1),
                TimeZoneInfo.TransitionTime.CreateFloatingDateRule(new DateTime(1, 1, 1, 2, 0, 0), 3, 5, DayOfWeek.Sunday),
                TimeZoneInfo.TransitionTime.CreateFloatingDateRule(new DateTime(1, 1, 1, 3, 0, 0), 10, 5, DayOfWeek.Sunday));
            TimeZoneInfo viaOffset = CreateShiftedZone("ViaOffset", TimeSpan.FromHours(1),
                TimeZoneInfo.TransitionTime.CreateFloatingDateRule(TimeSpan.FromHours(2), 3, 5, DayOfWeek.Sunday),
                TimeZoneInfo.TransitionTime.CreateFloatingDateRule(TimeSpan.FromHours(3), 10, 5, DayOfWeek.Sunday));

            for (DateTime utc = new DateTime(2040, 1, 1, 0, 0, 0, DateTimeKind.Utc); utc.Year == 2040; utc = utc.AddMinutes(30))
            {
                Assert.Equal(viaDateTime.GetUtcOffset(utc), viaOffset.GetUtcOffset(utc));
            }
        }

        [Fact]
        public static void ShiftedTransition_StartFromPreviousRuleYear_UsesEffectiveDate()
        {
            // TZ rule "STD0DST,J365/48,J152/0": the previous year's December 31 + 48h starts daylight time on January 2.
            TimeZoneInfo zone = CreateShiftedZone("CrossYearStart", TimeSpan.Zero,
                TimeZoneInfo.TransitionTime.CreateFixedDateRule(TimeSpan.FromHours(48), 12, 31),
                TimeZoneInfo.TransitionTime.CreateFixedDateRule(TimeSpan.Zero, 6, 1));
            DateTime startUtc = new DateTime(2040, 1, 2, 0, 0, 0, DateTimeKind.Utc);

            Assert.Equal(TimeSpan.Zero, zone.GetUtcOffset(startUtc.AddTicks(-1)));
            Assert.Equal(TimeSpan.FromHours(1), zone.GetUtcOffset(startUtc));
        }

        [Fact]
        public static void ShiftedTransition_TwoStartsInOneYear()
        {
            // TZ rule "STD0DST,M12.5.0/48,M6.1.0/2": the last Sundays of December 2051 and 2052 are December 31 and 29, so
            // daylight saving time starts twice in 2052, on January 2 and December 31, with standard time from June 2.
            TimeZoneInfo zone = CreateShiftedZone("TwoStarts", TimeSpan.Zero,
                TimeZoneInfo.TransitionTime.CreateFloatingDateRule(TimeSpan.FromHours(48), 12, 5, DayOfWeek.Sunday),
                TimeZoneInfo.TransitionTime.CreateFloatingDateRule(TimeSpan.FromHours(2), 6, 1, DayOfWeek.Sunday));
            DateTime firstStartUtc = new DateTime(2052, 1, 2, 0, 0, 0, DateTimeKind.Utc);
            DateTime endUtc = new DateTime(2052, 6, 2, 1, 0, 0, DateTimeKind.Utc);
            DateTime secondStartUtc = new DateTime(2052, 12, 31, 0, 0, 0, DateTimeKind.Utc);

            Assert.Equal(TimeSpan.Zero, zone.GetUtcOffset(new DateTime(2052, 1, 1, 12, 0, 0, DateTimeKind.Utc)));
            Assert.Equal(TimeSpan.Zero, zone.GetUtcOffset(firstStartUtc.AddTicks(-1)));
            Assert.Equal(TimeSpan.FromHours(1), zone.GetUtcOffset(firstStartUtc));
            Assert.Equal(TimeSpan.FromHours(1), zone.GetUtcOffset(endUtc.AddTicks(-1)));
            Assert.Equal(TimeSpan.Zero, zone.GetUtcOffset(endUtc));
            Assert.Equal(TimeSpan.Zero, zone.GetUtcOffset(secondStartUtc.AddTicks(-1)));
            Assert.Equal(TimeSpan.FromHours(1), zone.GetUtcOffset(secondStartUtc));
            Assert.Equal(TimeSpan.FromHours(1), zone.GetUtcOffset(new DateTime(2053, 1, 1, 12, 0, 0, DateTimeKind.Utc)));

            // Local time: the hour skipped at the first start, and the hour repeated at the end.
            Assert.True(zone.IsInvalidTime(new DateTime(2052, 1, 2, 0, 30, 0)));
            Assert.False(zone.IsInvalidTime(new DateTime(2052, 1, 1, 23, 30, 0)));
            Assert.True(zone.IsAmbiguousTime(new DateTime(2052, 6, 2, 1, 30, 0)));
        }

        [Fact]
        public static void ShiftedTransition_EndShortlyAfterMaxValue_TakesEffectAtUtcInstant()
        {
            // TZ rule "STD-2DST,M3.1.0/2,J365/25": daylight saving time ends on January 1 at 01:00 daylight time (+03:00).
            // For 9999 that is after DateTime.MaxValue in local time, but 9999-12-31T22:00:00Z in UTC.
            TimeZoneInfo zone = CreateShiftedZone("EndAfterMaxValue", TimeSpan.FromHours(2),
                TimeZoneInfo.TransitionTime.CreateFloatingDateRule(TimeSpan.FromHours(2), 3, 1, DayOfWeek.Sunday),
                TimeZoneInfo.TransitionTime.CreateFixedDateRule(TimeSpan.FromHours(25), 12, 31));
            DateTime endUtc = new DateTime(9999, 12, 31, 22, 0, 0, DateTimeKind.Utc);

            Assert.Equal(TimeSpan.FromHours(3), zone.GetUtcOffset(endUtc.AddTicks(-1)));
            Assert.Equal(TimeSpan.FromHours(2), zone.GetUtcOffset(endUtc));
            Assert.Equal(TimeSpan.FromHours(2), zone.GetUtcOffset(new DateTime(9999, 12, 31, 23, 0, 0, DateTimeKind.Utc)));

            // The same transition in an ordinary year.
            DateTime endUtc2040 = new DateTime(2040, 12, 31, 22, 0, 0, DateTimeKind.Utc);
            Assert.Equal(TimeSpan.FromHours(3), zone.GetUtcOffset(endUtc2040.AddTicks(-1)));
            Assert.Equal(TimeSpan.FromHours(2), zone.GetUtcOffset(endUtc2040));
        }

        // RFC 9636 section 3.3.1: daylight saving time all year starts January 1 at 00:00 and ends December 31 at 24:00 plus the daylight delta.
        [Theory]
        [InlineData(-5 * 60, 60, 25 * 60)]  // "EST5EDT,0/0,J365/25"
        [InlineData(-3 * 60, -60, 23 * 60)] // "XXX3EDT4,0/0,J365/23": negative daylight delta
        public static void YearRoundDaylightTime_HasNoStandardTime(int baseOffsetMinutes, int daylightDeltaMinutes, int endOffsetMinutes)
        {
            TimeZoneInfo.AdjustmentRule rule = TimeZoneInfo.AdjustmentRule.CreateAdjustmentRule(
                new DateTime(2030, 1, 1),
                DateTime.MaxValue.Date,
                TimeSpan.FromMinutes(daylightDeltaMinutes),
                TimeZoneInfo.TransitionTime.CreateFixedDateRule(TimeSpan.Zero, 1, 1),
                TimeZoneInfo.TransitionTime.CreateFixedDateRule(TimeSpan.FromMinutes(endOffsetMinutes), 12, 31));
            TimeZoneInfo zone = TimeZoneInfo.CreateCustomTimeZone("YearRound", TimeSpan.FromMinutes(baseOffsetMinutes), "YearRound", "S", "D", [rule]);
            TimeSpan expected = TimeSpan.FromMinutes(baseOffsetMinutes + daylightDeltaMinutes);

            for (DateTime utc = new DateTime(2040, 12, 30, 0, 0, 0, DateTimeKind.Utc); utc < new DateTime(2041, 1, 3, 0, 0, 0, DateTimeKind.Utc); utc = utc.AddMinutes(30))
            {
                Assert.True(expected == zone.GetUtcOffset(utc), $"{utc:o}: expected {expected}, got {zone.GetUtcOffset(utc)}");
            }

            Assert.Equal(expected, zone.GetUtcOffset(new DateTime(2041, 7, 1, 0, 0, 0, DateTimeKind.Utc)));
        }

        [Fact]
        public static void ShiftedTransition_EndBeyondMaxValue_DoesNotEndDaylightTimeEarly()
        {
            // Daylight time from June 1 9999 ends on January 2 10000, after DateTime.MaxValue, so it lasts to the end of the range.
            TimeZoneInfo zone = CreateShiftedZone("EndBeyondMaxValue", TimeSpan.FromHours(2),
                TimeZoneInfo.TransitionTime.CreateFixedDateRule(TimeSpan.Zero, 6, 1),
                TimeZoneInfo.TransitionTime.CreateFixedDateRule(TimeSpan.FromHours(48), 12, 31));
            DateTime utc = new DateTime(9999, 12, 31, 22, 0, 0, DateTimeKind.Utc);

            Assert.Equal(TimeSpan.FromHours(3), zone.GetUtcOffset(utc));
        }

        // RFC 9636 section 3.3.1: daylight time all year starts January 1 at 00:00 and ends December 31 at 24:00 plus the daylight delta.
        [ConditionalTheory(typeof(TimeZoneInfoTests), nameof(CanRunPosixTransitionOffsetTest))]
        [PlatformSpecific(TestPlatforms.AnyUnix)]
        [InlineData("EST5EDT,0/0,J365/25", -4 * 60)]
        [InlineData("XXX3EDT4,0/0,J365/23", -4 * 60)]
        public static void PosixRule_YearRoundDaylightTime_HasNoStandardTime(string posixRule, int expectedOffsetMinutes)
        {
            string zoneFilePath = WriteTZifFile(posixRule, januaryIsDaylight: true);

            try
            {
                ProcessStartInfo psi = new ProcessStartInfo() { UseShellExecute = false };
                psi.Environment.Add("TZ", zoneFilePath);

                RemoteExecutor.Invoke((expectedOffsetMinutesArg) =>
                {
                    TimeSpan expected = TimeSpan.FromMinutes(int.Parse(expectedOffsetMinutesArg));
                    TimeZoneInfo local = TimeZoneInfo.Local;

                    // Hourly across the 2040/2041 boundary, plus mid-year.
                    for (DateTime utc = new DateTime(2040, 12, 31, 0, 0, 0, DateTimeKind.Utc); utc < new DateTime(2041, 1, 2, 0, 0, 0, DateTimeKind.Utc); utc = utc.AddHours(1))
                    {
                        Assert.True(expected == local.GetUtcOffset(utc), $"{utc:o}: expected {expected}, got {local.GetUtcOffset(utc)}");
                    }
                    Assert.Equal(expected, local.GetUtcOffset(new DateTime(2041, 7, 1, 0, 0, 0, DateTimeKind.Utc)));
                }, expectedOffsetMinutes.ToString(CultureInfo.InvariantCulture), new RemoteInvokeOptions { StartInfo = psi }).Dispose();
            }
            finally
            {
                try { File.Delete(zoneFilePath); } catch { } // don't fail the test if we couldn't delete the file.
            }
        }

        [ConditionalFact(typeof(TimeZoneInfoTests), nameof(CanRunPosixTransitionOffsetTest))]
        [PlatformSpecific(TestPlatforms.AnyUnix)]
        public static void PosixRule_ZeroBasedDayOfYearAfterFebruary_IsApplied()
        {
            // "n" dates count from 0 and include February 29: day 100 is April 11 in 2041 and April 10 in leap year 2040.
            string zoneFilePath = WriteTZifFile("<+00>0<+01>,100/2,300/2");

            try
            {
                ProcessStartInfo psi = new ProcessStartInfo() { UseShellExecute = false };
                psi.Environment.Add("TZ", zoneFilePath);

                RemoteExecutor.Invoke(() =>
                {
                    TimeZoneInfo local = TimeZoneInfo.Local;
                    Assert.Equal(TimeSpan.Zero, local.GetUtcOffset(new DateTime(2041, 4, 11, 1, 59, 59, DateTimeKind.Utc)));
                    Assert.Equal(TimeSpan.FromHours(1), local.GetUtcOffset(new DateTime(2041, 4, 11, 2, 0, 0, DateTimeKind.Utc)));
                    Assert.Equal(TimeSpan.FromHours(1), local.GetUtcOffset(new DateTime(2041, 7, 1, 0, 0, 0, DateTimeKind.Utc)));
                    Assert.Equal(TimeSpan.Zero, local.GetUtcOffset(new DateTime(2040, 4, 10, 1, 59, 59, DateTimeKind.Utc)));
                    Assert.Equal(TimeSpan.FromHours(1), local.GetUtcOffset(new DateTime(2040, 4, 10, 2, 0, 0, DateTimeKind.Utc)));

                    // Represented as a fixed date rule on January 1 whose offset adds the days.
                    TimeZoneInfo.AdjustmentRule[] rules = local.GetAdjustmentRules();
                    TimeZoneInfo.AdjustmentRule rule = rules[rules.Length - 1];
                    Assert.True(rule.DaylightTransitionStart.IsFixedDateRule);
                    Assert.Equal(1, rule.DaylightTransitionStart.Month);
                    Assert.Equal(1, rule.DaylightTransitionStart.Day);
                    Assert.Equal(TimeSpan.FromDays(100) + TimeSpan.FromHours(2), rule.DaylightTransitionStart.Offset);
                    Assert.Equal(TimeSpan.FromDays(300) + TimeSpan.FromHours(2), rule.DaylightTransitionEnd.Offset);
                }, new RemoteInvokeOptions { StartInfo = psi }).Dispose();
            }
            finally
            {
                try { File.Delete(zoneFilePath); } catch { } // don't fail the test if we couldn't delete the file.
            }
        }

        [ConditionalFact(typeof(TimeZoneInfoTests), nameof(CanRunPosixTransitionOffsetTest))]
        [PlatformSpecific(TestPlatforms.AnyUnix)]
        public static void PosixRule_ZeroBasedDayOfYear_LeapAndCommonYearBoundaries()
        {
            // Day 59 is February 29 in a leap year and March 1 otherwise. Day 365 is December 31 in a leap year and
            // January 1 of the next year otherwise, so daylight saving time from 2041 lasts into 2042.
            string zoneFilePath = WriteTZifFile("<+00>0<+01>,59/2,365/2", januaryIsDaylight: true);

            try
            {
                ProcessStartInfo psi = new ProcessStartInfo() { UseShellExecute = false };
                psi.Environment.Add("TZ", zoneFilePath);

                RemoteExecutor.Invoke(() =>
                {
                    TimeZoneInfo local = TimeZoneInfo.Local;

                    // 2040 (leap): daylight saving time from 2039 ends on January 1 at 02:00 daylight time.
                    Assert.Equal(TimeSpan.FromHours(1), local.GetUtcOffset(new DateTime(2040, 1, 1, 0, 59, 59, DateTimeKind.Utc)));
                    Assert.Equal(TimeSpan.Zero, local.GetUtcOffset(new DateTime(2040, 1, 1, 1, 0, 0, DateTimeKind.Utc)));
                    Assert.Equal(TimeSpan.Zero, local.GetUtcOffset(new DateTime(2040, 2, 29, 1, 59, 59, DateTimeKind.Utc)));
                    Assert.Equal(TimeSpan.FromHours(1), local.GetUtcOffset(new DateTime(2040, 2, 29, 2, 0, 0, DateTimeKind.Utc)));
                    Assert.Equal(TimeSpan.FromHours(1), local.GetUtcOffset(new DateTime(2040, 12, 31, 0, 59, 59, DateTimeKind.Utc)));
                    Assert.Equal(TimeSpan.Zero, local.GetUtcOffset(new DateTime(2040, 12, 31, 1, 0, 0, DateTimeKind.Utc)));

                    // 2041 (common).
                    Assert.Equal(TimeSpan.Zero, local.GetUtcOffset(new DateTime(2041, 3, 1, 1, 59, 59, DateTimeKind.Utc)));
                    Assert.Equal(TimeSpan.FromHours(1), local.GetUtcOffset(new DateTime(2041, 3, 1, 2, 0, 0, DateTimeKind.Utc)));
                    Assert.Equal(TimeSpan.FromHours(1), local.GetUtcOffset(new DateTime(2041, 12, 31, 12, 0, 0, DateTimeKind.Utc)));
                    Assert.Equal(TimeSpan.FromHours(1), local.GetUtcOffset(new DateTime(2042, 1, 1, 0, 59, 59, DateTimeKind.Utc)));
                    Assert.Equal(TimeSpan.Zero, local.GetUtcOffset(new DateTime(2042, 1, 1, 1, 0, 0, DateTimeKind.Utc)));

                    // The rule round-trips through the serialized string and DataContractSerializer.
                    // (Serializers are created inline: helpers on TimeZoneInfoTests would run its static constructor,
                    // which fails in this child process because TZ points at the test file.)
                    TimeZoneInfo restored = TimeZoneInfo.FromSerializedString(local.ToSerializedString());
                    for (DateTime utc = new DateTime(2040, 1, 1, 0, 0, 0, DateTimeKind.Utc); utc.Year < 2043; utc = utc.AddHours(6))
                    {
                        Assert.Equal(local.GetUtcOffset(utc), restored.GetUtcOffset(utc));
                    }

                    TimeZoneInfo.AdjustmentRule[] rules = local.GetAdjustmentRules();
                    TimeZoneInfo.TransitionTime end = rules[rules.Length - 1].DaylightTransitionEnd;
                    var serializer = new DataContractSerializer(typeof(TimeZoneInfo.TransitionTime), new[] { typeof(DayOfWeek), typeof(TimeSpan) });
                    using var stream = new MemoryStream();
                    serializer.WriteObject(stream, end);
                    stream.Position = 0;
                    Assert.Equal(end, (TimeZoneInfo.TransitionTime)serializer.ReadObject(stream)!);
                }, new RemoteInvokeOptions { StartInfo = psi }).Dispose();
            }
            finally
            {
                try { File.Delete(zoneFilePath); } catch { } // don't fail the test if we couldn't delete the file.
            }
        }

        [ConditionalFact(typeof(TimeZoneInfoTests), nameof(CanRunPosixTransitionOffsetTest))]
        [PlatformSpecific(TestPlatforms.AnyUnix)]
        public static void PosixRule_NoExplicitTransitions_FooterAppliesToAllTimes()
        {
            // RFC 9636 section 3.2: with no explicit transitions, the footer applies to every timestamp.
            string zoneFilePath = WriteTZifFile("IST-2IDT,M3.4.4/26,M10.5.0", hasTransition: false);

            try
            {
                ProcessStartInfo psi = new ProcessStartInfo() { UseShellExecute = false };
                psi.Environment.Add("TZ", zoneFilePath);

                RemoteExecutor.Invoke(() =>
                {
                    TimeZoneInfo local = TimeZoneInfo.Local;
                    Assert.True(local.SupportsDaylightSavingTime);
                    Assert.Equal(TimeSpan.FromHours(2), local.BaseUtcOffset);
                    Assert.Equal(TimeSpan.FromHours(2), local.GetUtcOffset(new DateTime(1990, 1, 15, 0, 0, 0, DateTimeKind.Utc)));
                    Assert.Equal(TimeSpan.FromHours(3), local.GetUtcOffset(new DateTime(1990, 7, 1, 0, 0, 0, DateTimeKind.Utc)));
                    Assert.Equal(TimeSpan.FromHours(2), local.GetUtcOffset(new DateTime(2040, 1, 15, 0, 0, 0, DateTimeKind.Utc)));
                    Assert.Equal(TimeSpan.FromHours(3), local.GetUtcOffset(new DateTime(2040, 7, 1, 0, 0, 0, DateTimeKind.Utc)));

                    // Asia/Jerusalem in 2041: the 4th Thursday of March is the 28th, so daylight saving time starts on Friday
                    // March 29 at 02:00 standard time, 00:00Z.
                    Assert.Equal(TimeSpan.FromHours(2), local.GetUtcOffset(new DateTime(2041, 3, 28, 23, 59, 59, DateTimeKind.Utc)));
                    Assert.Equal(TimeSpan.FromHours(3), local.GetUtcOffset(new DateTime(2041, 3, 29, 0, 0, 0, DateTimeKind.Utc)));
                }, new RemoteInvokeOptions { StartInfo = psi }).Dispose();
            }
            finally
            {
                try { File.Delete(zoneFilePath); } catch { } // don't fail the test if we couldn't delete the file.
            }
        }

        [ConditionalFact(typeof(TimeZoneInfoTests), nameof(CanRunPosixTransitionOffsetTest))]
        [PlatformSpecific(TestPlatforms.AnyUnix)]
        public static void PosixRule_ShiftedTransition_GetUtcOffset()
        {
            string zoneFilePath = WriteTZifFile("EET-2EEST,M4.5.5/0,M10.5.4/24");

            try
            {
                ProcessStartInfo psi = new ProcessStartInfo() { UseShellExecute = false };
                psi.Environment.Add("TZ", zoneFilePath);

                RemoteExecutor.Invoke(() =>
                {
                    TimeZoneInfo local = TimeZoneInfo.Local;
                    Assert.Equal(TimeSpan.FromHours(3), local.GetUtcOffset(new DateTime(2041, 10, 31, 20, 59, 59, DateTimeKind.Utc)));
                    Assert.Equal(TimeSpan.FromHours(2), local.GetUtcOffset(new DateTime(2041, 10, 31, 21, 0, 0, DateTimeKind.Utc)));
                    Assert.Equal(TimeSpan.FromHours(3), local.GetUtcOffset(new DateTime(2038, 10, 28, 10, 0, 0, DateTimeKind.Utc)));
                }, new RemoteInvokeOptions { StartInfo = psi }).Dispose();
            }
            finally
            {
                try { File.Delete(zoneFilePath); } catch { } // don't fail the test if we couldn't delete the file.
            }
        }

        // Independent oracle for a floating date rule: the date identified by (month, week, dayOfWeek), plus offset.
        private static DateTime ExpectedFloatingTransition(int year, int month, int week, DayOfWeek dayOfWeek, TimeSpan offset)
        {
            var matches = new List<DateTime>();
            for (int d = 1; d <= DateTime.DaysInMonth(year, month); d++)
            {
                DateTime date = new DateTime(year, month, d);
                if (date.DayOfWeek == dayOfWeek)
                {
                    matches.Add(date);
                }
            }

            DateTime day = (week <= 4) ? matches[week - 1] : matches[matches.Count - 1];
            return day + offset;
        }

        public static IEnumerable<object[]> FloatingRuleBranchData()
        {
            foreach (int week in new[] { 1, 2, 3, 4, 5 })
            {
                foreach (DayOfWeek dayOfWeek in Enum.GetValues<DayOfWeek>())
                {
                    foreach (int offsetMinutes in new[] { 0, 2 * 60, -60, 26 * 60, 50 * 60 })
                    {
                        yield return new object[] { week, dayOfWeek, offsetMinutes };
                    }
                }
            }
        }

        [Theory]
        [MemberData(nameof(FloatingRuleBranchData))]
        public static void TransitionCalculation_FloatingRule_MatchesOracle(int week, DayOfWeek dayOfWeek, int offsetMinutes)
        {
            // Covers both the "nth week" and "last week" branches, with the day-of-week delta both negative and
            // non-negative: twelve consecutive years put the first and last day of March on every day of the week.
            TimeSpan offset = TimeSpan.FromMinutes(offsetMinutes);
            TimeZoneInfo zone = CreateShiftedZone("Oracle", TimeSpan.Zero,
                TimeZoneInfo.TransitionTime.CreateFloatingDateRule(offset, 3, week, dayOfWeek),
                TimeZoneInfo.TransitionTime.CreateFixedDateRule(TimeSpan.Zero, 11, 1));

            for (int year = 2040; year < 2052; year++)
            {
                // Base offset is zero, so the local standard-time transition instant is also the UTC instant.
                DateTime expected = DateTime.SpecifyKind(ExpectedFloatingTransition(year, 3, week, dayOfWeek, offset), DateTimeKind.Utc);

                Assert.Equal(TimeSpan.Zero, zone.GetUtcOffset(expected.AddSeconds(-1)));
                Assert.Equal(TimeSpan.FromHours(1), zone.GetUtcOffset(expected));
            }
        }

        [Theory]
        [InlineData(2040, 29)] // leap year: Feb 30 clamps to Feb 29
        [InlineData(2041, 28)] // Feb 30 clamps to Feb 28
        public static void TransitionCalculation_FixedRule_DayBeyondMonthEnd_ClampsToLastDay(int year, int expectedDay)
        {
            TimeZoneInfo zone = CreateShiftedZone("FixedClamp", TimeSpan.Zero,
                TimeZoneInfo.TransitionTime.CreateFixedDateRule(TimeSpan.FromHours(2), 2, 30),
                TimeZoneInfo.TransitionTime.CreateFixedDateRule(TimeSpan.Zero, 11, 1));

            DateTime expected = new DateTime(year, 2, expectedDay, 2, 0, 0, DateTimeKind.Utc);
            Assert.Equal(TimeSpan.Zero, zone.GetUtcOffset(expected.AddSeconds(-1)));
            Assert.Equal(TimeSpan.FromHours(1), zone.GetUtcOffset(expected));
        }

        [Fact]
        public static void TransitionCalculation_FixedRule_Day31_NotClamped()
        {
            TimeZoneInfo zone = CreateShiftedZone("FixedNoClamp", TimeSpan.Zero,
                TimeZoneInfo.TransitionTime.CreateFixedDateRule(TimeSpan.FromHours(26), 3, 31),
                TimeZoneInfo.TransitionTime.CreateFixedDateRule(TimeSpan.Zero, 11, 1));

            // Mar 31 + 26h = Apr 1 02:00.
            DateTime expected = new DateTime(2040, 4, 1, 2, 0, 0, DateTimeKind.Utc);
            Assert.Equal(TimeSpan.Zero, zone.GetUtcOffset(expected.AddSeconds(-1)));
            Assert.Equal(TimeSpan.FromHours(1), zone.GetUtcOffset(expected));
        }

        [Fact]
        public static void TransitionCalculation_ShiftBeforeDateTimeMinValue_Clamps()
        {
            // Jan 1 of year 1 minus one hour is before DateTime.MinValue; the start clamps to MinValue rather than throwing.
            TimeZoneInfo.AdjustmentRule rule = TimeZoneInfo.AdjustmentRule.CreateAdjustmentRule(
                DateTime.MinValue.Date, new DateTime(2, 12, 31), TimeSpan.FromHours(1),
                TimeZoneInfo.TransitionTime.CreateFixedDateRule(TimeSpan.FromHours(-1), 1, 1),
                TimeZoneInfo.TransitionTime.CreateFixedDateRule(TimeSpan.Zero, 6, 1));
            TimeZoneInfo zone = TimeZoneInfo.CreateCustomTimeZone("MinClamp", TimeSpan.Zero, "MinClamp", "S", "D", [rule]);

            Assert.Equal(TimeSpan.FromHours(1), zone.GetUtcOffset(new DateTime(1, 1, 1, 0, 30, 0, DateTimeKind.Utc)));
            Assert.Equal(TimeSpan.Zero, zone.GetUtcOffset(new DateTime(1, 7, 1, 0, 0, 0, DateTimeKind.Utc)));
        }

        [Fact]
        public static void TransitionCalculation_ShiftAfterDateTimeMaxValue_Clamps()
        {
            // Dec 31 of year 9999 plus 24 hours is after DateTime.MaxValue; the end clamps to MaxValue rather than throwing.
            TimeZoneInfo.AdjustmentRule rule = TimeZoneInfo.AdjustmentRule.CreateAdjustmentRule(
                new DateTime(9998, 1, 1), DateTime.MaxValue.Date, TimeSpan.FromHours(1),
                TimeZoneInfo.TransitionTime.CreateFixedDateRule(TimeSpan.Zero, 6, 1),
                TimeZoneInfo.TransitionTime.CreateFixedDateRule(TimeSpan.FromHours(24), 12, 31));
            TimeZoneInfo zone = TimeZoneInfo.CreateCustomTimeZone("MaxClamp", TimeSpan.Zero, "MaxClamp", "S", "D", [rule]);

            Assert.Equal(TimeSpan.Zero, zone.GetUtcOffset(new DateTime(9999, 5, 1, 0, 0, 0, DateTimeKind.Utc)));
            Assert.Equal(TimeSpan.FromHours(1), zone.GetUtcOffset(new DateTime(9999, 12, 31, 12, 0, 0, DateTimeKind.Utc)));
        }

        [Fact]
        public static void ShiftedTransition_January1EndWithOffset_IsNotEndOfYearMarker()
        {
            // An end transition of Jan 1 at 00:00 is the Windows marker for "the year ends in daylight time".
            // Jan 1 + 24h is Jan 2 00:00: DST (which started on Jun 1 of the previous year) runs until then.
            TimeZoneInfo zone = CreateShiftedZone("Jan2End", TimeSpan.Zero,
                TimeZoneInfo.TransitionTime.CreateFixedDateRule(TimeSpan.Zero, 6, 1),
                TimeZoneInfo.TransitionTime.CreateFixedDateRule(TimeSpan.FromHours(24), 1, 1));

            Assert.Equal(TimeSpan.FromHours(1), zone.GetUtcOffset(new DateTime(2040, 1, 1, 12, 0, 0, DateTimeKind.Utc)));
            Assert.Equal(TimeSpan.Zero, zone.GetUtcOffset(new DateTime(2040, 1, 2, 12, 0, 0, DateTimeKind.Utc)));
            Assert.Equal(TimeSpan.FromHours(1), zone.GetUtcOffset(new DateTime(2040, 6, 2, 0, 0, 0, DateTimeKind.Utc)));
        }

        [Fact]
        public static void TransitionTime_ToSerializedString_OnlyEndShifted_WritesVersion2()
        {
            TimeZoneInfo zone = CreateShiftedZone("EndShifted", TimeSpan.FromHours(-2),
                TimeZoneInfo.TransitionTime.CreateFloatingDateRule(TimeSpan.FromHours(2), 3, 5, DayOfWeek.Sunday),
                TimeZoneInfo.TransitionTime.CreateFloatingDateRule(TimeSpan.FromHours(-1), 10, 5, DayOfWeek.Sunday));

            string serialized = zone.ToSerializedString();
            Assert.Contains(";!2;", serialized);

            TimeZoneInfo.AdjustmentRule rule = Assert.Single(TimeZoneInfo.FromSerializedString(serialized).GetAdjustmentRules());
            Assert.Equal(TimeSpan.FromHours(2), rule.DaylightTransitionStart.Offset);
            Assert.Equal(TimeSpan.FromHours(-1), rule.DaylightTransitionEnd.Offset);
        }

        [Fact]
        public static void TransitionTime_ToSerializedString_ShiftedFixedRule_RoundTrips()
        {
            TimeZoneInfo zone = CreateShiftedZone("FixedShifted", TimeSpan.FromHours(1),
                TimeZoneInfo.TransitionTime.CreateFixedDateRule(TimeSpan.FromHours(26), 3, 15),
                TimeZoneInfo.TransitionTime.CreateFixedDateRule(TimeSpan.FromHours(-1), 10, 15));

            string serialized = zone.ToSerializedString();
            Assert.Contains(";!2;", serialized);
            Assert.Contains(";F;", serialized);

            TimeZoneInfo deserialized = TimeZoneInfo.FromSerializedString(serialized);
            TimeZoneInfo.AdjustmentRule rule = Assert.Single(deserialized.GetAdjustmentRules());
            Assert.Equal(TimeSpan.FromHours(26), rule.DaylightTransitionStart.Offset);
            Assert.Equal(TimeSpan.FromHours(-1), rule.DaylightTransitionEnd.Offset);
            Assert.Equal(zone.GetAdjustmentRules()[0], rule);
        }

        [Fact]
        public static void ToSerializedString_ShiftedTransitionsWithSameLegacyTime_RoundTrips()
        {
            // 02:00 and 26:00 on March 15 differ, but both project to March 15 at 02:00 in the legacy section.
            TimeZoneInfo zone = CreateShiftedZone("SameLegacyTime", TimeSpan.Zero,
                TimeZoneInfo.TransitionTime.CreateFixedDateRule(TimeSpan.FromHours(2), 3, 15),
                TimeZoneInfo.TransitionTime.CreateFixedDateRule(TimeSpan.FromHours(26), 3, 15));

            TimeZoneInfo restored = TimeZoneInfo.FromSerializedString(zone.ToSerializedString());
            TimeZoneInfo.AdjustmentRule rule = Assert.Single(restored.GetAdjustmentRules());

            Assert.Equal(TimeSpan.FromHours(2), rule.DaylightTransitionStart.Offset);
            Assert.Equal(TimeSpan.FromHours(26), rule.DaylightTransitionEnd.Offset);
        }

        // DataContractSerializer payloads written by an unmodified .NET 10 runtime (10.0.15), i.e. the format before Offset existed.
        private const string DcsNet10FloatingPayload =
            "<TimeZoneInfo.TransitionTime xmlns=\"http://schemas.datacontract.org/2004/07/System\" xmlns:i=\"http://www.w3.org/2001/XMLSchema-instance\" xmlns:x=\"http://www.w3.org/2001/XMLSchema\">" +
            "<TimeOfDay i:type=\"x:dateTime\" xmlns=\"\">0001-01-01T02:00:00</TimeOfDay>" +
            "<Month i:type=\"x:unsignedByte\" xmlns=\"\">3</Month>" +
            "<Week i:type=\"x:unsignedByte\" xmlns=\"\">5</Week>" +
            "<Day i:type=\"x:unsignedByte\" xmlns=\"\">1</Day>" +
            "<DayOfWeek i:type=\"a:DayOfWeek\" xmlns=\"\" xmlns:a=\"http://schemas.datacontract.org/2004/07/System\">Sunday</DayOfWeek>" +
            "<IsFixedDateRule i:type=\"x:boolean\" xmlns=\"\">false</IsFixedDateRule>" +
            "</TimeZoneInfo.TransitionTime>";

        private const string DcsNet10FixedPayload =
            "<TimeZoneInfo.TransitionTime xmlns=\"http://schemas.datacontract.org/2004/07/System\" xmlns:i=\"http://www.w3.org/2001/XMLSchema-instance\" xmlns:x=\"http://www.w3.org/2001/XMLSchema\">" +
            "<TimeOfDay i:type=\"x:dateTime\" xmlns=\"\">0001-01-01T23:00:00</TimeOfDay>" +
            "<Month i:type=\"x:unsignedByte\" xmlns=\"\">10</Month>" +
            "<Week i:type=\"x:unsignedByte\" xmlns=\"\">1</Week>" +
            "<Day i:type=\"x:unsignedByte\" xmlns=\"\">15</Day>" +
            "<DayOfWeek i:type=\"a:DayOfWeek\" xmlns=\"\" xmlns:a=\"http://schemas.datacontract.org/2004/07/System\">Sunday</DayOfWeek>" +
            "<IsFixedDateRule i:type=\"x:boolean\" xmlns=\"\">true</IsFixedDateRule>" +
            "</TimeZoneInfo.TransitionTime>";

        private const string DcsNet10DefaultPayload =
            "<TimeZoneInfo.TransitionTime xmlns=\"http://schemas.datacontract.org/2004/07/System\" xmlns:i=\"http://www.w3.org/2001/XMLSchema-instance\" xmlns:x=\"http://www.w3.org/2001/XMLSchema\">" +
            "<TimeOfDay i:type=\"x:dateTime\" xmlns=\"\">0001-01-01T00:00:00</TimeOfDay>" +
            "<Month i:type=\"x:unsignedByte\" xmlns=\"\">0</Month>" +
            "<Week i:type=\"x:unsignedByte\" xmlns=\"\">0</Week>" +
            "<Day i:type=\"x:unsignedByte\" xmlns=\"\">0</Day>" +
            "<DayOfWeek i:type=\"a:DayOfWeek\" xmlns=\"\" xmlns:a=\"http://schemas.datacontract.org/2004/07/System\">Sunday</DayOfWeek>" +
            "<IsFixedDateRule i:type=\"x:boolean\" xmlns=\"\">false</IsFixedDateRule>" +
            "</TimeZoneInfo.TransitionTime>";

        // ISerializable members are written with their runtime types, which DataContractSerializer must be told about.
        private static DataContractSerializer CreateTransitionTimeDcs() =>
            new DataContractSerializer(typeof(TimeZoneInfo.TransitionTime), [typeof(DayOfWeek), typeof(TimeSpan)]);

        private static string DcsWrite(TimeZoneInfo.TransitionTime value)
        {
            using var stream = new MemoryStream();
            CreateTransitionTimeDcs().WriteObject(stream, value);
            return Encoding.UTF8.GetString(stream.ToArray());
        }

        private static TimeZoneInfo.TransitionTime DcsRead(string xml)
        {
            using var stream = new MemoryStream(Encoding.UTF8.GetBytes(xml));
            return (TimeZoneInfo.TransitionTime)CreateTransitionTimeDcs().ReadObject(stream)!;
        }

        [Fact]
        public static void TransitionTime_DataContractSerializer_OldPayload_ReadByNewRuntime()
        {
            TimeZoneInfo.TransitionTime floating = DcsRead(DcsNet10FloatingPayload);
            Assert.Equal(TimeZoneInfo.TransitionTime.CreateFloatingDateRule(new DateTime(1, 1, 1, 2, 0, 0), 3, 5, DayOfWeek.Sunday), floating);
            Assert.Equal(TimeSpan.FromHours(2), floating.Offset);

            TimeZoneInfo.TransitionTime fixedRule = DcsRead(DcsNet10FixedPayload);
            Assert.Equal(TimeZoneInfo.TransitionTime.CreateFixedDateRule(new DateTime(1, 1, 1, 23, 0, 0), 10, 15), fixedRule);
            Assert.Equal(TimeSpan.FromHours(23), fixedRule.Offset);
        }

        [Fact]
        public static void TransitionTime_DataContractSerializer_UnshiftedPayload_IdenticalToOldRuntime()
        {
            // Rules without a day shift must serialize byte-for-byte as before, so older runtimes read them unchanged.
            Assert.Equal(DcsNet10FloatingPayload, DcsWrite(TimeZoneInfo.TransitionTime.CreateFloatingDateRule(new DateTime(1, 1, 1, 2, 0, 0), 3, 5, DayOfWeek.Sunday)));
            Assert.Equal(DcsNet10FixedPayload, DcsWrite(TimeZoneInfo.TransitionTime.CreateFixedDateRule(new DateTime(1, 1, 1, 23, 0, 0), 10, 15)));

            // Built through the TimeSpan factory with an in-day offset: still the old format.
            Assert.Equal(DcsNet10FloatingPayload, DcsWrite(TimeZoneInfo.TransitionTime.CreateFloatingDateRule(TimeSpan.FromHours(2), 3, 5, DayOfWeek.Sunday)));
        }

        [Theory]
        [InlineData(26 * 60, "P1DT2H")]
        [InlineData(50 * 60, "P2DT2H")]
        [InlineData(24 * 60, "P1D")]
        [InlineData(-60, "-PT1H")]
        public static void TransitionTime_DataContractSerializer_ShiftedPayload_WritesOffsetNotTimeOfDay(int offsetMinutes, string expectedDuration)
        {
            TimeZoneInfo.TransitionTime original = TimeZoneInfo.TransitionTime.CreateFloatingDateRule(TimeSpan.FromMinutes(offsetMinutes), 3, 4, DayOfWeek.Thursday);
            string xml = DcsWrite(original);

            Assert.Contains($">{expectedDuration}</Offset>", xml);
            // No TimeOfDay: an older runtime fails to read this payload rather than silently losing the day shift.
            Assert.DoesNotContain("<TimeOfDay", xml);

            TimeZoneInfo.TransitionTime roundTripped = DcsRead(xml);
            Assert.Equal(original, roundTripped);
            Assert.Equal(TimeSpan.FromMinutes(offsetMinutes), roundTripped.Offset);
        }

        [Fact]
        public static void TransitionTime_DataContractSerializer_DefaultRoundTripsToDefault()
        {
            // New runtime writes default exactly as .NET 10 did, and both payloads read back as default.
            Assert.Equal(DcsNet10DefaultPayload, DcsWrite(default));
            Assert.Equal(default(TimeZoneInfo.TransitionTime), DcsRead(DcsNet10DefaultPayload));
        }

        [Fact]
        public static void TimeZoneInfo_DataContractSerializer_ShiftedRules_RoundTrip()
        {
            TimeZoneInfo zone = CreateZoneWithShiftedTransitions();
            var serializer = new DataContractSerializer(typeof(TimeZoneInfo), [typeof(DayOfWeek), typeof(TimeSpan),
                typeof(TimeZoneInfo.AdjustmentRule), typeof(TimeZoneInfo.AdjustmentRule[]), typeof(TimeZoneInfo.TransitionTime)]);

            using var stream = new MemoryStream();
            serializer.WriteObject(stream, zone);
            stream.Position = 0;
            var deserialized = (TimeZoneInfo)serializer.ReadObject(stream)!;

            TimeZoneInfo.AdjustmentRule rule = Assert.Single(deserialized.GetAdjustmentRules());
            Assert.Equal(TimeSpan.FromHours(26), rule.DaylightTransitionStart.Offset);
            Assert.Equal(TimeSpan.FromHours(-1), rule.DaylightTransitionEnd.Offset);
            Assert.True(zone.HasSameRules(deserialized));
        }

        private static bool CanRunPosixTransitionOffsetTest => !PlatformDetection.IsLinuxBionic && RemoteExecutor.IsSupported;

        /// <summary>
        /// Writes a TZif file (RFC 9636) with the given footer and returns its path. The file has a single explicit transition,
        /// at 2000-01-01T00:00:00Z, to the footer's standard time (or its daylight saving time, when <paramref name="januaryIsDaylight"/>),
        /// so the last explicit time type agrees with the footer at that instant; or no transition, when <paramref name="hasTransition"/>
        /// is false. Both headers declare version 3 when the footer uses transition times that need it (hours above 24, or negative),
        /// and version 2 otherwise.
        /// </summary>
        private static string WriteTZifFile(string footer, bool januaryIsDaylight = false, bool hasTransition = true)
        {
            Match zone = Regex.Match(footer, @"^(<[^>]+>|[A-Za-z]+)([+-]?[0-9]+(?::[0-9]+){0,2})(<[^>]+>|[A-Za-z]+)?([+-]?[0-9]+(?::[0-9]+){0,2})?");
            Assert.True(zone.Success, footer);

            // POSIX offsets are positive west of Greenwich. Daylight saving time defaults to one hour ahead of standard time.
            int standardOffset = -ParsePosixSeconds(zone.Groups[2].Value);
            int daylightOffset = zone.Groups[4].Success ? -ParsePosixSeconds(zone.Groups[4].Value) : standardOffset + 3600;
            bool isDst = januaryIsDaylight;
            int utcOffset = isDst ? daylightOffset : standardOffset;
            byte[] abbreviation = Encoding.ASCII.GetBytes((isDst ? zone.Groups[3].Value : zone.Groups[1].Value).Trim('<', '>') + "\0");

            char version = Regex.IsMatch(footer, @"/(?:-|\+?(?:2[5-9]|[3-9][0-9]|[0-9]{3,}))") ? '3' : '2';
            int transitionCount = hasTransition ? 1 : 0;
            const long TransitionUnixTime = 946684800; // 2000-01-01T00:00:00Z

            using var stream = new MemoryStream();
            byte[] buffer = new byte[8];

            // The version 1 data block (32-bit times), then the version 2+ data block (64-bit times), with the same data.
            foreach (int timeSize in new[] { 4, 8 })
            {
                stream.Write("TZif"u8);
                stream.WriteByte((byte)version);
                stream.Write(new byte[15]);
                foreach (int count in new[] { 0, 0, 0, transitionCount, 1, abbreviation.Length }) // isut, isstd, leap, time, type, char
                {
                    WriteInt32(count);
                }

                if (hasTransition)
                {
                    if (timeSize == 4)
                    {
                        WriteInt32((int)TransitionUnixTime);
                    }
                    else
                    {
                        BinaryPrimitives.WriteInt64BigEndian(buffer, TransitionUnixTime);
                        stream.Write(buffer, 0, 8);
                    }

                    stream.WriteByte(0); // transition type index
                }

                WriteInt32(utcOffset);
                stream.WriteByte(isDst ? (byte)1 : (byte)0);
                stream.WriteByte(0); // designation index
                stream.Write(abbreviation);
            }

            stream.WriteByte((byte)'\n');
            stream.Write(Encoding.ASCII.GetBytes(footer));
            stream.WriteByte((byte)'\n');

            string path = Path.GetTempPath() + Path.GetRandomFileName();
            File.WriteAllBytes(path, stream.ToArray());
            return path;

            void WriteInt32(int value)
            {
                BinaryPrimitives.WriteInt32BigEndian(buffer, value);
                stream.Write(buffer, 0, 4);
            }

            static int ParsePosixSeconds(string value)
            {
                int sign = value.StartsWith('-') ? -1 : 1;
                int[] parts = Array.ConvertAll(value.TrimStart('+', '-').Split(':'), part => int.Parse(part, CultureInfo.InvariantCulture));
                return sign * ((parts[0] * 3600) + (parts.Length > 1 ? parts[1] * 60 : 0) + (parts.Length > 2 ? parts[2] : 0));
            }
        }

        [ConditionalTheory(typeof(TimeZoneInfoTests), nameof(CanRunPosixTransitionOffsetTest))]
        [PlatformSpecific(TestPlatforms.AnyUnix)]
        [InlineData("IST-2IDT,M3.4.4/26,M10.5.0", 26 * 60, 2 * 60)]                       // Asia/Jerusalem
        [InlineData("EET-2EEST,M3.4.4/50,M10.4.4/50", 50 * 60, 50 * 60)]                  // Asia/Gaza
        [InlineData("EET-2EEST,M4.5.5/0,M10.5.4/24", 0, 24 * 60)]                         // Africa/Cairo
        [InlineData("<-04>4<-03>,M9.1.6/24,M4.1.6/24", 24 * 60, 24 * 60, true)]           // America/Santiago
        [InlineData("<-02>2<-01>,M3.5.0/-1,M10.5.0/0", -60, 0)]                           // America/Nuuk
        [InlineData("<-02>2<-01>,M3.5.0/-2:30,M10.5.0", -150, 2 * 60)]
        [InlineData("<+00>0<+01>,M3.5.0,M10.5.0/3", 2 * 60, 3 * 60)]                      // default start time
        [InlineData("<+00>0<+01>,M3.5.0/26:30,M10.5.0", (26 * 60) + 30, 2 * 60)]          // hh:mm with hh > 23
        [InlineData("<+00>0<+01>,M3.5.0/167:59,M10.5.0/-167:59", (167 * 60) + 59, -((167 * 60) + 59))] // within RFC 9636 bounds
        [InlineData("<+00>0<+01>,M3.5.0/168,M10.5.0", 0, 2 * 60)]                         // beyond 167:59:59: time of day only
        [InlineData("<+00>0<+01>,M3.5.0/170,M10.5.0", 2 * 60, 2 * 60)]                    // beyond +167h: time of day only
        [InlineData("<+00>0<+01>,M3.5.0/-170,M10.5.0", 22 * 60, 2 * 60)]                  // beyond -167h: time of day only
        public static void PosixRule_PreservesTransitionOffset(string posixRule, int expectedStartMinutes, int expectedEndMinutes, bool januaryIsDaylight = false)
        {
            string zoneFilePath = WriteTZifFile(posixRule, januaryIsDaylight);

            try
            {
                ProcessStartInfo psi = new ProcessStartInfo() { UseShellExecute = false };
                psi.Environment.Add("TZ", zoneFilePath);

                RemoteExecutor.Invoke((startMinutes, endMinutes) =>
                {
                    TimeSpan expectedStart = TimeSpan.FromMinutes(int.Parse(startMinutes));
                    TimeSpan expectedEnd = TimeSpan.FromMinutes(int.Parse(endMinutes));

                    TimeZoneInfo.AdjustmentRule[] rules = TimeZoneInfo.Local.GetAdjustmentRules();
                    TimeZoneInfo.AdjustmentRule rule = rules[rules.Length - 1];

                    Assert.Equal(expectedStart, rule.DaylightTransitionStart.Offset);
                    Assert.Equal(expectedEnd, rule.DaylightTransitionEnd.Offset);

                    // TimeOfDay remains the offset normalized into [0, 1 day).
                    // (Computed inline: a local function would be emitted on TimeZoneInfoTests, and running its
                    // static constructor in this child process fails because TZ points at the test file.)
                    long startTicks = expectedStart.Ticks % TimeSpan.TicksPerDay;
                    long endTicks = expectedEnd.Ticks % TimeSpan.TicksPerDay;
                    Assert.Equal(new TimeSpan((startTicks < 0) ? (startTicks + TimeSpan.TicksPerDay) : startTicks), rule.DaylightTransitionStart.TimeOfDay.TimeOfDay);
                    Assert.Equal(new TimeSpan((endTicks < 0) ? (endTicks + TimeSpan.TicksPerDay) : endTicks), rule.DaylightTransitionEnd.TimeOfDay.TimeOfDay);
                }, expectedStartMinutes.ToString(), expectedEndMinutes.ToString(), new RemoteInvokeOptions { StartInfo = psi }).Dispose();
            }
            finally
            {
                try { File.Delete(zoneFilePath); } catch { } // don't fail the test if we couldn't delete the file.
            }
        }
    }
}
