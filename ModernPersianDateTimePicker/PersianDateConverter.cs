using System;
using System.Globalization;
using System.Text;

namespace ModernPersianDateTimePicker
{
    /// <summary>Converts and formats dates using the .NET PersianCalendar.</summary>
    public static class PersianDateConverter
    {
        private static readonly PersianCalendar Calendar = new PersianCalendar();
        private static readonly string[] MonthNames =
        {
            "فروردین", "اردیبهشت", "خرداد", "تیر", "مرداد", "شهریور",
            "مهر", "آبان", "آذر", "دی", "بهمن", "اسفند"
        };
        private static readonly string[] DayNames =
        {
            "شنبه", "یکشنبه", "دوشنبه", "سه‌شنبه", "چهارشنبه", "پنجشنبه", "جمعه"
        };

        public static DateTime ToGregorian(int year, int month, int day,
            int hour = 0, int minute = 0, int second = 0)
        {
            var date = Calendar.ToDateTime(year, month, day, hour, minute, second, 0);
            return DateTime.SpecifyKind(date, DateTimeKind.Unspecified);
        }

        public static (int Year, int Month, int Day) FromGregorian(DateTime value)
        {
            return (Calendar.GetYear(value), Calendar.GetMonth(value), Calendar.GetDayOfMonth(value));
        }

        public static string FormatDate(DateTime value, bool persianDigits = true, string separator = "/")
        {
            var p = FromGregorian(value);
            return Digits(string.Format("{0:0000}{3}{1:00}{3}{2:00}", p.Year, p.Month, p.Day, separator), persianDigits);
        }

        public static string FormatDateTime(DateTime value, bool persianDigits = true, bool showSeconds = false)
        {
            var format = showSeconds ? "HH:mm:ss" : "HH:mm";
            return FormatDate(value, persianDigits) + " " + Digits(value.ToString(format, CultureInfo.InvariantCulture), persianDigits);
        }

        public static string GetMonthName(int month)
        {
            if (month < 1 || month > 12) throw new ArgumentOutOfRangeException(nameof(month));
            return MonthNames[month - 1];
        }

        public static string GetDayName(DayOfWeek day)
        {
            // Persian week starts Saturday.
            return DayNames[((int)day + 1) % 7];
        }

        public static int DaysInMonth(int year, int month) => Calendar.GetDaysInMonth(year, month);

        public static int GetYear(DateTime value) => Calendar.GetYear(value);
        public static int GetMonth(DateTime value) => Calendar.GetMonth(value);
        public static int GetDay(DateTime value) => Calendar.GetDayOfMonth(value);

        public static string Digits(string input, bool persian)
        {
            if (input == null) return null;
            var sb = new StringBuilder(input.Length);
            foreach (char c in input)
            {
                if (persian && c >= '0' && c <= '9') sb.Append((char)('\u06F0' + c - '0'));
                else if (!persian && c >= '\u06F0' && c <= '\u06F9') sb.Append((char)('0' + c - '\u06F0'));
                else if (!persian && c >= '\u0660' && c <= '\u0669') sb.Append((char)('0' + c - '\u0660'));
                else sb.Append(c);
            }
            return sb.ToString();
        }

        public static string NormalizeDigits(string input) => Digits(input, false);

        public static bool TryParse(string text, out DateTime value)
        {
            value = default(DateTime);
            if (string.IsNullOrWhiteSpace(text)) return false;

            string[] dateAndTime = text.Trim().Split(new[] { ' ', 'T' }, StringSplitOptions.RemoveEmptyEntries);
            string[] parts = NormalizeDigits(dateAndTime[0]).Split('/', '-', '.');
            if (parts.Length != 3 ||
                !int.TryParse(parts[0], out int y) ||
                !int.TryParse(parts[1], out int m) ||
                !int.TryParse(parts[2], out int d)) return false;

            int h = 0, min = 0, sec = 0;
            if (dateAndTime.Length > 1)
            {
                string[] time = NormalizeDigits(dateAndTime[1]).Split(':');
                if (time.Length < 2 || !int.TryParse(time[0], out h) || !int.TryParse(time[1], out min)) return false;
                if (time.Length > 2 && !int.TryParse(time[2], out sec)) return false;
            }

            try { value = ToGregorian(y, m, d, h, min, sec); return true; }
            catch (ArgumentOutOfRangeException) { return false; }
        }
    }
}
