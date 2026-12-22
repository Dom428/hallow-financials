// Hallow Financials 1.5 - pay and bill dates: twice a month (the 1st and 15th, the 15th and the last day, or any two days) and the
// weekend rule - a date that lands on a Saturday or Sunday (and, if you want, a US bank holiday) can move to the working day before (the
// Friday) or after (the Monday). Bills.Occurrences, the forecast, the calendar and the upcoming lists all go through here.
using System;
using System.Collections.Generic;
using System.Linq;

namespace HallowFinancials
{
    public static class WorkDays
    {
        public static bool IsWeekend(DateTime d) { return d.DayOfWeek == DayOfWeek.Saturday || d.DayOfWeek == DayOfWeek.Sunday; }
        // the days US banks (the Federal Reserve) are closed for a holiday: one on a Sunday is kept the Monday after; one on a Saturday isn't
        // moved (the banks open the Friday before)
        public static bool IsUsBankHoliday(DateTime d)
        {
            d = d.Date; int y = d.Year;
            foreach (var h in Fixed(y)) { if (d == h) return true; if (h.DayOfWeek == DayOfWeek.Sunday && d == h.AddDays(1)) return true; }
            return d == Nth(y, 1, DayOfWeek.Monday, 3) || d == Nth(y, 2, DayOfWeek.Monday, 3) || d == Last(y, 5, DayOfWeek.Monday) || d == Nth(y, 9, DayOfWeek.Monday, 1)
                || d == Nth(y, 10, DayOfWeek.Monday, 2) || d == Nth(y, 11, DayOfWeek.Thursday, 4);
        }
        static IEnumerable<DateTime> Fixed(int y)
        {
            yield return new DateTime(y, 1, 1); if (y >= 2021) yield return new DateTime(y, 6, 19);
            yield return new DateTime(y, 7, 4); yield return new DateTime(y, 11, 11); yield return new DateTime(y, 12, 25);
        }
        static DateTime Nth(int y, int m, DayOfWeek w, int n) { var d = new DateTime(y, m, 1); while (d.DayOfWeek != w) d = d.AddDays(1); return d.AddDays(7 * (n - 1)); }
        static DateTime Last(int y, int m, DayOfWeek w) { var d = new DateTime(y, m, DateTime.DaysInMonth(y, m)); while (d.DayOfWeek != w) d = d.AddDays(-1); return d; }
        public static bool Closed(DateTime d, bool holidays) { return IsWeekend(d) || (holidays && IsUsBankHoliday(d)); }
        // rule: "" / null = keep the date, "before" = the working day before, "after" = the working day after
        public static DateTime Adjust(DateTime d, string rule, bool holidays)
        {
            if (rule != "before" && rule != "after") return d;
            int step = rule == "before" ? -1 : 1, guard = 0;
            while (Closed(d, holidays) && guard++ < 10) d = d.AddDays(step);
            return d;
        }
        public static string RuleLabel(string rule, bool holidays)
        {
            var on = holidays ? "a weekend or bank holiday" : "a weekend";
            return rule == "before" ? "the working day before if it's " + on : rule == "after" ? "the working day after if it's " + on : "";
        }
    }

    public static class TwiceMonthly
    {
        public const int LastDay = 31;
        // day 31 (or any day past the month's end) = the month's last day
        public static DateTime DayIn(int year, int month, int day) { return new DateTime(year, month, Math.Max(1, Math.Min(day, DateTime.DaysInMonth(year, month)))); }
        // the plain (not yet moved for a weekend) dates of a twice-a-month schedule, in order
        public static IEnumerable<DateTime> Plain(int[] days, DateTime from)
        {
            var ds = days.OrderBy(x => x).ToArray();
            var m = new DateTime(from.Year, from.Month, 1);
            for (int i = 0; i < 1200; i++, m = m.AddMonths(1))
                foreach (var day in ds.Select(x => DayIn(m.Year, m.Month, x)).Distinct())
                    if (day >= from.Date) yield return day;
        }
        // the plain date after d
        public static DateTime After(int[] days, DateTime d) { return Plain(days, d.Date.AddDays(1)).First(); }
        public static DateTime OnOrAfter(int[] days, DateTime d) { return Plain(days, d.Date).First(); }
        public static string Ordinal(int n)
        {
            if (n >= LastDay) return "last day";
            var s = (n % 100 >= 11 && n % 100 <= 13) ? "th" : n % 10 == 1 ? "st" : n % 10 == 2 ? "nd" : n % 10 == 3 ? "rd" : "th";
            return n + s;
        }
        public static string Label(int[] days)
        {
            var ds = days.OrderBy(x => x).ToArray();
            return "twice a month (" + (ds[0] >= LastDay ? "the last day" : "the " + Ordinal(ds[0])) + " and " + (ds[1] >= LastDay ? "the last day" : "the " + Ordinal(ds[1])) + ")";
        }
        public static bool Valid(int[] days) { return days != null && days.Length == 2 && days.All(x => x >= 1 && x <= LastDay) && days[0] != days[1]; }
    }
}
