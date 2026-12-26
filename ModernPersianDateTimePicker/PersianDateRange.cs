using System;

namespace ModernPersianDateTimePicker
{
    /// <summary>A half-open Gregorian range suitable for SQL datetime/datetime2 filtering.</summary>
    public sealed class PersianDateRange
    {
        public DateTime StartInclusive { get; }
        public DateTime EndExclusive { get; }

        public PersianDateRange(DateTime startInclusive, DateTime endExclusive)
        {
            if (endExclusive < startInclusive) throw new ArgumentException("End must be on or after start.");
            StartInclusive = startInclusive;
            EndExclusive = endExclusive;
        }

        public static PersianDateRange ForCalendarDays(DateTime from, DateTime to)
        {
            var start = from.Date;
            var end = to.Date.AddDays(1);
            if (end < start) throw new ArgumentException("The end date must not precede the start date.");
            return new PersianDateRange(start, end);
        }

        public static PersianDateRange ForExactTimes(DateTime from, DateTime to)
        {
            if (to < from) throw new ArgumentException("The end date/time must not precede the start.");
            return new PersianDateRange(from, to);
        }
    }
}
