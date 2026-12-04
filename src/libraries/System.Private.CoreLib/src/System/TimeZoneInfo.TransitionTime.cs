// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.

using System.Diagnostics.CodeAnalysis;
using System.Runtime.Serialization;

namespace System
{
    public sealed partial class TimeZoneInfo
    {
        [Serializable]
        public readonly struct TransitionTime : IEquatable<TransitionTime>, ISerializable, IDeserializationCallback
        {
            // All state is packed into a single ulong:
            //
            //   bits  0..35  offset from midnight of the transition day, in milliseconds (signed)
            //   bits 36..39  month (1-12)
            //   bit  40      isFixedDateRule
            //   bits 41..45  day (1-31)                        - fixed date rules only
            //   bits 41..43  week (1-5)                        - floating date rules only
            //   bits 44..46  day of week (0-6)                 - floating date rules only
            //
            // The offset may lie outside [0, 1 day) to support TZ rules such as "M3.4.4/26"
            // (26 hours after midnight of the 4th Thursday of March) or "M3.5.0/-1".
            // TimeOfDay exposes the offset normalized into [0, 1 day).
            // 36 bits also hold the offsets of zero-based day-of-year rules (see MaxDayOfYearOffsetTicks).
            //
            // default(TransitionTime) is all zero bits (month 0), which is never a valid rule.
            private readonly ulong _transitionData;

            private const int OffsetBits = 36;
            private const int MonthBits = 4;
            private const int DayBits = 5;
            private const int WeekBits = 3;
            private const int DayOfWeekBits = 3;

            private const int MonthShift = OffsetBits;                     // 36
            private const int FixedDateRuleShift = MonthShift + MonthBits; // 40
            private const int DayShift = FixedDateRuleShift + 1;           // 41
            private const int WeekShift = FixedDateRuleShift + 1;          // 41 (shares bits with Day)
            private const int DayOfWeekShift = WeekShift + WeekBits;       // 44

            private const ulong OffsetMask = (1UL << OffsetBits) - 1;
            private const ulong MonthMask = ((1UL << MonthBits) - 1) << MonthShift;
            private const ulong FixedDateRuleBit = 1UL << FixedDateRuleShift;
            private const ulong DayMask = ((1UL << DayBits) - 1) << DayShift;
            private const ulong WeekMask = ((1UL << WeekBits) - 1) << WeekShift;
            private const ulong DayOfWeekMask = ((1UL << DayOfWeekBits) - 1) << DayOfWeekShift;

            // TZ rule transition times have the POSIX format [+|-]hh[:mm[:ss]], where mm and ss range from 00 to 59.
            // RFC 9636 (TZif version 3+; formerly RFC 8536) extends the hours part from 0..24 to -167..167, so the
            // largest valid magnitude is 167:59:59 (inclusive).
            // See https://www.rfc-editor.org/rfc/rfc9636.html#section-3.3.2
            internal const long MaxOffsetTicks = (167 * TimeSpan.TicksPerHour) + (59 * TimeSpan.TicksPerMinute) + (59 * TimeSpan.TicksPerSecond);

            // TZ rule dates of the form "n" are a zero-based day of the year (0..365) that counts February 29 in leap years,
            // so no month and day describe them in every year. They are represented as a fixed date rule on January 1 whose
            // offset adds n days to the transition time, which can exceed MaxOffsetTicks by up to 365 days.
            // See https://www.rfc-editor.org/rfc/rfc9636.html#section-3.3.1
            internal const long MaxDayOfYearOffsetTicks = (365 * TimeSpan.TicksPerDay) + MaxOffsetTicks;

            /// <summary>
            /// Offset milliseconds (low <see cref="OffsetBits"/> bits of _transitionData), sign-extended.
            /// </summary>
            private long OffsetMilliseconds => (long)(_transitionData << (64 - OffsetBits)) >> (64 - OffsetBits);

            /// <summary>
            /// Gets the time of day at which the transition occurs, normalized into the range [00:00:00, 24:00:00).
            /// </summary>
            /// <remarks>
            /// Only the time component is meaningful (the date component is always January 1, 0001).
            /// If <see cref="Offset"/> is negative or one day or longer, the transition occurs on an earlier or later day
            /// than the one identified by the date rule, and this value gives only the time of day on that day.
            /// </remarks>
            public DateTime TimeOfDay => ToTimeOfDay(OffsetMilliseconds * TimeSpan.TicksPerMillisecond);

            /// <summary>
            /// Gets the offset of the transition from midnight of the transition day.
            /// Unlike <see cref="TimeOfDay"/>, this value may be negative or exceed one day,
            /// in which case the transition occurs on an earlier or later day.
            /// </summary>
            /// <remarks>
            /// A rule read from a TZif file that uses a zero-based day of the year (a TZ "n" date) is a fixed date rule
            /// on January 1 whose offset includes those days, so its offset can be up to 365 days longer.
            /// </remarks>
            public TimeSpan Offset => new(OffsetMilliseconds * TimeSpan.TicksPerMillisecond);

            /// <summary>
            /// Gets the month (1 through 12) in which the transition occurs.
            /// </summary>
            public int Month => (int)((_transitionData & MonthMask) >> MonthShift);

            /// <summary>
            /// Gets the week of the month (1 through 5) in which a floating date transition occurs; 5 means the last such week.
            /// </summary>
            /// <remarks>Always 1 for fixed date rules.</remarks>
            public int Week => IsFixedDateRule ? 1 : (int)((_transitionData & WeekMask) >> WeekShift);

            /// <summary>
            /// Gets the day of the month (1 through 31) on which a fixed date transition occurs.
            /// </summary>
            /// <remarks>
            /// Always 1 for floating date rules, except for <c>default(TransitionTime)</c>, which reports 0.
            /// </remarks>
            public int Day =>
                IsFixedDateRule ? (int)((_transitionData & DayMask) >> DayShift) : (_transitionData == 0 ? 0 : 1);

            /// <summary>
            /// Gets the day of the week on which a floating date transition occurs.
            /// </summary>
            /// <remarks>Always <see cref="DayOfWeek.Sunday"/> for fixed date rules.</remarks>
            public DayOfWeek DayOfWeek =>
                IsFixedDateRule ? DayOfWeek.Sunday : (DayOfWeek)((_transitionData & DayOfWeekMask) >> DayOfWeekShift);

            /// <summary>
            /// Gets a value indicating whether the transition occurs on a fixed date (<see cref="Month"/> and <see cref="Day"/>)
            /// rather than a floating date (<see cref="Week"/>, <see cref="DayOfWeek"/> and <see cref="Month"/>).
            /// </summary>
            public bool IsFixedDateRule => (_transitionData & FixedDateRuleBit) != 0;

            /// <summary>
            /// Whether the transition's offset lies outside [0, 1 day) so <see cref="TimeOfDay" /> alone can't represent it.
            /// </summary>
            internal bool HasDayShift => Offset.Ticks != TimeOfDay.Ticks;

            public override bool Equals([NotNullWhen(true)] object? obj) =>
                obj is TransitionTime time && Equals(time);

            public static bool operator ==(TransitionTime t1, TransitionTime t2) => t1.Equals(t2);

            public static bool operator !=(TransitionTime t1, TransitionTime t2) => !t1.Equals(t2);

            // Fields not used by a rule kind are never set, so the packed representation is canonical.
            public bool Equals(TransitionTime other) => _transitionData == other._transitionData;

            public override int GetHashCode() => _transitionData.GetHashCode();

            private static DateTime ToTimeOfDay(long offsetTicks)
            {
                long ticks = offsetTicks % TimeSpan.TicksPerDay;
                return new DateTime(ticks < 0 ? ticks + TimeSpan.TicksPerDay : ticks);
            }

            private TransitionTime(long offsetTicks, int month, int week, int day, DayOfWeek dayOfWeek, bool isFixedDateRule)
            {
                _transitionData = Pack(offsetTicks, month, week, day, dayOfWeek, isFixedDateRule);
            }

            /// <summary>
            /// Packs the transition time components into a single ulong.
            /// </summary>
            private static ulong Pack(long offsetTicks, int month, int week, int day, DayOfWeek dayOfWeek, bool isFixedDateRule)
            {
                ulong data = ((ulong)(offsetTicks / TimeSpan.TicksPerMillisecond) & OffsetMask) | ((ulong)month << MonthShift);
                if (isFixedDateRule)
                {
                    data |= FixedDateRuleBit | ((ulong)day << DayShift);
                }
                else
                {
                    data |= ((ulong)week << WeekShift) | ((ulong)dayOfWeek << DayOfWeekShift);
                }
                return data;
            }

            public static TransitionTime CreateFixedDateRule(DateTime timeOfDay, int month, int day)
            {
                ValidateTransitionTime(timeOfDay, month, 1, day, DayOfWeek.Sunday, offset: null);
                return new TransitionTime(timeOfDay.Ticks, month, 1, day, DayOfWeek.Sunday, isFixedDateRule: true);
            }

            public static TransitionTime CreateFloatingDateRule(DateTime timeOfDay, int month, int week, DayOfWeek dayOfWeek)
            {
                ValidateTransitionTime(timeOfDay, month, week, 1, dayOfWeek, offset: null);
                return new TransitionTime(timeOfDay.Ticks, month, week, 1, dayOfWeek, isFixedDateRule: false);
            }

            /// <summary>
            /// Creates a fixed date transition that occurs <paramref name="offset"/> after midnight of the given day.
            /// The offset must be in whole milliseconds and in the range -167:59:59 through 167:59:59.
            /// </summary>
            public static TransitionTime CreateFixedDateRule(TimeSpan offset, int month, int day)
            {
                ValidateTransitionTime(timeOfDay: null, month, 1, day, DayOfWeek.Sunday, offset);
                return new TransitionTime(offset.Ticks, month, 1, day, DayOfWeek.Sunday, isFixedDateRule: true);
            }

            /// <summary>
            /// Creates a floating date transition that occurs <paramref name="offset"/> after midnight of the given day.
            /// The offset must be in whole milliseconds and in the range -167:59:59 through 167:59:59.
            /// </summary>
            public static TransitionTime CreateFloatingDateRule(TimeSpan offset, int month, int week, DayOfWeek dayOfWeek)
            {
                ValidateTransitionTime(timeOfDay: null, month, week, 1, dayOfWeek, offset);
                return new TransitionTime(offset.Ticks, month, week, 1, dayOfWeek, isFixedDateRule: false);
            }

            /// <summary>
            /// Creates the transition for a TZ "n" date: <paramref name="offset"/> after midnight of the zero-based
            /// <paramref name="dayOfYear"/> (0 through 365, counting February 29 in leap years).
            /// </summary>
            internal static TransitionTime CreateDayOfYearRule(int dayOfYear, TimeSpan offset)
            {
                if (dayOfYear is < 0 or > 365)
                {
                    throw new ArgumentOutOfRangeException(nameof(dayOfYear));
                }

                ValidateTransitionTime(timeOfDay: null, 1, 1, 1, DayOfWeek.Sunday, offset);
                return new TransitionTime((dayOfYear * TimeSpan.TicksPerDay) + offset.Ticks, 1, 1, 1, DayOfWeek.Sunday, isFixedDateRule: true);
            }

            /// <summary>
            /// Creates a fixed date transition from serialized data, which may also be a day-of-year rule (see <see cref="MaxDayOfYearOffsetTicks"/>).
            /// </summary>
            internal static TransitionTime CreateFixedDateRuleFromSerializedData(TimeSpan offset, int month, int day)
            {
                ValidateTransitionTime(timeOfDay: null, month, 1, day, DayOfWeek.Sunday, offset, GetMaxOffsetTicks(month, day, isFixedDateRule: true));
                return new TransitionTime(offset.Ticks, month, 1, day, DayOfWeek.Sunday, isFixedDateRule: true);
            }

            // Day-of-year rules are fixed date rules on January 1 with offsets of up to MaxDayOfYearOffsetTicks.
            private static long GetMaxOffsetTicks(int month, int day, bool isFixedDateRule) =>
                isFixedDateRule && month == 1 && day == 1 ? MaxDayOfYearOffsetTicks : MaxOffsetTicks;

            /// <summary>
            /// Helper function that validates a TransitionTime instance.
            /// </summary>
            private static void ValidateTransitionTime(DateTime? timeOfDay, int month, int week, int day, DayOfWeek dayOfWeek, TimeSpan? offset, long maxOffsetTicks = MaxOffsetTicks)
            {
                if (timeOfDay.HasValue && timeOfDay.Value.Kind != DateTimeKind.Unspecified)
                {
                    throw new ArgumentException(SR.Argument_DateTimeKindMustBeUnspecified, nameof(timeOfDay));
                }

                // Month range 1-12
                if (month < 1 || month > 12)
                {
                    throw new ArgumentOutOfRangeException(nameof(month), SR.ArgumentOutOfRange_MonthParam);
                }

                // Day range 1-31
                if (day < 1 || day > 31)
                {
                    throw new ArgumentOutOfRangeException(nameof(day), SR.ArgumentOutOfRange_DayParam);
                }

                // Week range 1-5
                if (week < 1 || week > 5)
                {
                    throw new ArgumentOutOfRangeException(nameof(week), SR.ArgumentOutOfRange_Week);
                }

                // DayOfWeek range 0-6
                if ((int)dayOfWeek < 0 || (int)dayOfWeek > 6)
                {
                    throw new ArgumentOutOfRangeException(nameof(dayOfWeek), SR.ArgumentOutOfRange_DayOfWeek);
                }

                // Exactly one of timeOfDay or offset is provided.
                if (timeOfDay is not null
                    && (timeOfDay.Value.Ticks >= TimeSpan.TicksPerDay
                        || (ulong)timeOfDay.Value.Ticks % TimeSpan.TicksPerMillisecond != 0))
                {
                    throw new ArgumentException(SR.Argument_DateTimeHasTicks, nameof(timeOfDay));
                }

                if (offset is not null)
                {
                    if (offset.Value.Ticks < -MaxOffsetTicks || offset.Value.Ticks > maxOffsetTicks)
                    {
                        throw new ArgumentOutOfRangeException(nameof(offset), SR.ArgumentOutOfRange_TransitionTimeOffset);
                    }

                    if (offset.Value.Ticks % TimeSpan.TicksPerMillisecond != 0)
                    {
                        throw new ArgumentException(SR.Argument_TransitionTimeOffsetHasTicks, nameof(offset));
                    }
                }
            }

            void IDeserializationCallback.OnDeserialization(object? sender)
            {
                // Validation is performed in the deserialization constructor, before the values are packed
                // (packing would otherwise silently truncate out-of-range values).
            }

            void ISerializable.GetObjectData(SerializationInfo info, StreamingContext context)
            {
                ArgumentNullException.ThrowIfNull(info);

                // Only write Offset when it carries information TimeOfDay can't
                // Hence payloads for ordinary rules (i.e. most DST rules) are unchanged and remain readable by older runtimes.
                // Payloads for rules with offsets outside [0, 1 day) are not readable by older runtimes,
                // but it is better to have a deserialization error than silently truncate the offset to TimeOfDay.
                if (Offset.Ticks != TimeOfDay.Ticks)
                {
                    info.AddValue("Offset", Offset); // Do not rename (binary serialization)
                }
                else
                {
                    info.AddValue("TimeOfDay", TimeOfDay); // Do not rename (binary serialization)
                }

                info.AddValue("Month", (byte)Month); // Do not rename (binary serialization)
                info.AddValue("Week", (byte)Week); // Do not rename (binary serialization)
                info.AddValue("Day", (byte)Day); // Do not rename (binary serialization)
                info.AddValue("DayOfWeek", DayOfWeek); // Do not rename (binary serialization)
                info.AddValue("IsFixedDateRule", IsFixedDateRule); // Do not rename (binary serialization)
            }

            private TransitionTime(SerializationInfo info, StreamingContext context)
            {
                ArgumentNullException.ThrowIfNull(info);

                // Offset was added after the original format hence absent from payloads written by older runtimes
                // It is only written when it carries information TimeOfDay can't (rare),
                // so most payloads (and all written by older runtimes) will carry TimeOfDay instead of Offset
                // Hence exactly one of TimeOfDay and Offset will be present in the payload
                DateTime? timeOfDay = (DateTime?)info.GetValueNoThrow("TimeOfDay", typeof(DateTime)); // Do not rename (binary serialization)
                TimeSpan? offset = timeOfDay.HasValue ? null : (TimeSpan?)info.GetValue("Offset", typeof(TimeSpan)); // Do not rename (binary serialization)

                byte month = (byte)info.GetValue("Month", typeof(byte))!; // Do not rename (binary serialization)
                byte week = (byte)info.GetValue("Week", typeof(byte))!; // Do not rename (binary serialization)
                byte day = (byte)info.GetValue("Day", typeof(byte))!; // Do not rename (binary serialization)
                DayOfWeek dayOfWeek = (DayOfWeek)info.GetValue("DayOfWeek", typeof(DayOfWeek))!; // Do not rename (binary serialization)
                bool isFixedDateRule = (bool)info.GetValue("IsFixedDateRule", typeof(bool))!; // Do not rename (binary serialization)

                // On Unix, adjustment rules built from explicit TZif transitions (NoDaylightTransitions) carry
                // empty/default TransitionTimes; only the final rule from the TZif footer has real ones.
                // Only validate if this isn't an empty/default instance.
                if (timeOfDay == default(DateTime) && offset is null
                    && month == 0 && week == 0 && day == 0 && dayOfWeek == default && !isFixedDateRule)
                {
                    _transitionData = 0;
                    return;
                }

                try
                {
                    ValidateTransitionTime(timeOfDay, month, week, day, dayOfWeek, offset, GetMaxOffsetTicks(month, day, isFixedDateRule));
                }
                catch (ArgumentException e)
                {
                    throw new SerializationException(SR.Serialization_InvalidData, e);
                }

                long offsetTicks = offset?.Ticks ?? timeOfDay!.Value.Ticks;
                _transitionData = Pack(offsetTicks, month, week, day, dayOfWeek, isFixedDateRule);
            }
        }
    }
}
