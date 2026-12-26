// Hallow Financials - the numbers: balances, net worth over time, spending by category and month, month vs last month, top merchants,
// budgets (with leftovers rolling over), the subscription finder, bills, the cash-flow forecast (an ESTIMATE) and the Gamer view.
// It only shows numbers and trends - it never recommends buying, selling or doing anything with your money.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace HallowFinancials
{
    public static class Balances
    {
        // the balance at the end of a day: from the nearest known balance (statement / SimpleFIN) and the transactions in between,
        // or the starting balance and everything since its date
        public static decimal At(FinData d, Account a, DateTime day)
        {
            var key = Dates.Str(day);
            var txns = d.Txns.Where(t => t.AccountId == a.Id);
            var before = a.Checkpoints.Where(c => string.CompareOrdinal(c.Date, key) <= 0).OrderBy(c => c.Date).LastOrDefault();
            if (before != null) return before.Balance + txns.Where(t => string.CompareOrdinal(t.Date, before.Date) > 0 && string.CompareOrdinal(t.Date, key) <= 0).Sum(t => t.Amount);
            if (HasStart(a) && string.CompareOrdinal(key, a.StartDate) < 0) return 0;   // the account wasn't tracked yet
            var after = a.Checkpoints.OrderBy(c => c.Date).FirstOrDefault();             // every known balance is later: work back from the first
            if (after != null) return after.Balance - txns.Where(t => string.CompareOrdinal(t.Date, key) > 0 && string.CompareOrdinal(t.Date, after.Date) <= 0).Sum(t => t.Amount);
            return a.StartBalance + txns.Where(t => (!HasStart(a) || string.CompareOrdinal(t.Date, a.StartDate) >= 0) && string.CompareOrdinal(t.Date, key) <= 0).Sum(t => t.Amount);
        }
        static bool HasStart(Account a) { return !string.IsNullOrEmpty(a.StartDate); }
        public static decimal Now(FinData d, Account a) { return At(d, a, DateTime.Today.AddYears(50)); }
        // 1.6: in the home currency - converted (at your rate as it is now, for any day) for an account in another currency; null without a rate
        public static decimal? InHome(FinData d, Account a, DateTime day) { return Rates.ToHome(d, At(d, a, day), a.Currency); }
    }

    public static class NetWorth
    {
        public class Point { public DateTime Day; public decimal Assets, Debts; public decimal Total { get { return Assets + Debts; } } }
        // month ends (and today) in the home currency. 1.6: accounts in a currency you typed a rate for are converted (Rates.cs - no rates are
        // fetched; earlier months use the same rate); the others are left out - see Others. convert = false: home-currency accounts only
        public static List<Point> Series(FinData d, DateTime today, int months, bool convert = true)
        {
            var list = new List<Point>(); var accts = d.Accounts.Where(a => convert ? Rates.Counts(d, a) : Same(a.Currency, d.HomeCurrency)).ToList();
            for (int i = months - 1; i >= 0; i--)
            {
                var day = i == 0 ? today : new DateTime(today.Year, today.Month, 1).AddMonths(-i + 1).AddDays(-1);
                var p = new Point { Day = day };
                foreach (var a in accts) { var b = Balances.InHome(d, a, day) ?? 0; if (b >= 0) p.Assets += b; else p.Debts += b; }
                list.Add(p);
            }
            // months before any account was tracked would only show zeros: start at the first month with something in it (keep at least 2 points)
            while (list.Count > 2 && list[0].Assets == 0 && list[0].Debts == 0 && list[1].Assets == 0 && list[1].Debts == 0) list.RemoveAt(0);
            return list;
        }
        // open accounts that aren't in any total: another currency, and no rate typed for it
        public static List<Account> Others(FinData d) { return d.Accounts.Where(a => !a.Closed && !Rates.Counts(d, a)).ToList(); }
        public static bool Same(string a, string b) { return string.Equals(a ?? "", b ?? "", StringComparison.OrdinalIgnoreCase); }
    }

    public static class Spending
    {
        // what counts as spending: money out (refunds in a spending category net against it), not a transfer, not income, home currency
        // (1.6: or a currency with a rate - those come out as converted copies, Rates.InHome)
        // 1.5: a split counts part by part, each in its own category (Splits.Expand hands out one view per part)
        public static IEnumerable<Txn> Countable(FinData d) { return Splits.Expand(d.Txns).Where(IsCountable(d)).Select(Rates.InHome(d)); }
        public static Func<Txn, bool> IsCountable(FinData d)
        {
            var home = new HashSet<string>(d.Accounts.Where(a => Rates.Counts(d, a)).Select(a => a.Id));
            var kinds = d.Categories.ToDictionary(c => c.Id, c => c.Kind);
            return t => home.Contains(t.AccountId) && !t.IsTransfer && Kind(kinds, t) == "spend" && !(t.Amount > 0 && string.IsNullOrEmpty(t.Category));
        }
        static string Kind(Dictionary<string, string> k, Txn t) { string v; return k.TryGetValue(t.Category ?? "", out v) ? v : "spend"; }
        public static IEnumerable<Txn> Income(FinData d) { return Splits.Expand(d.Txns).Where(IsIncome(d)).Select(Rates.InHome(d)); }
        public static Func<Txn, bool> IsIncome(FinData d)
        {
            var home = new HashSet<string>(d.Accounts.Where(a => Rates.Counts(d, a)).Select(a => a.Id));
            return t => home.Contains(t.AccountId) && !t.IsTransfer && (t.Category == "income" || (t.Amount > 0 && string.IsNullOrEmpty(t.Category)));
        }
        // category -> spent (positive number) in a month
        public static Dictionary<string, decimal> ByCategory(FinData d, string month)
        {
            return Countable(d).Where(t => t.Month == month).GroupBy(t => t.Category ?? "").ToDictionary(g => g.Key, g => -g.Sum(t => t.Amount));
        }
        public static decimal Total(FinData d, string month) { return Countable(d).Where(t => t.Month == month).Sum(t => -t.Amount); }
        public static decimal IncomeTotal(FinData d, string month) { return Income(d).Where(t => t.Month == month).Sum(t => t.Amount); }
        public class Change { public string Category; public decimal This, Last; public decimal Diff { get { return This - Last; } } }
        public static List<Change> MonthVsLast(FinData d, string month)
        {
            var last = Dates.MonthKey(Dates.MonthStart(month).AddMonths(-1));
            var a = ByCategory(d, month); var b = ByCategory(d, last);
            return a.Keys.Union(b.Keys).Select(k => new Change { Category = k, This = a.ContainsKey(k) ? a[k] : 0, Last = b.ContainsKey(k) ? b[k] : 0 })
                .Where(c => c.This != 0 || c.Last != 0).OrderByDescending(c => Math.Abs(c.Diff)).ToList();
        }
        public class Merchant { public string Key, Name; public decimal Spent; public int Count; public string Category; }
        public static List<Merchant> Top(FinData d, DateTime from, DateTime to, int n)
        {
            string f = Dates.Str(from), t2 = Dates.Str(to);
            return Countable(d).Where(t => string.CompareOrdinal(t.Date, f) >= 0 && string.CompareOrdinal(t.Date, t2) <= 0)
                .GroupBy(t => Categorizer.MerchantKey(t.Description)).Select(g => new Merchant { Key = g.Key, Name = Categorizer.MerchantName(g.Key), Spent = -g.Sum(x => x.Amount), Count = g.Count(),
                    Category = g.GroupBy(x => x.Category).OrderByDescending(x => x.Count()).First().Key })
                .Where(m => m.Spent > 0).OrderByDescending(m => m.Spent).Take(n).ToList();
        }
    }

    public static class Budgets
    {
        public class Status { public Budget Budget; public decimal Available, Spent, Carried; public decimal Left { get { return Available - Spent; } } public double Fraction { get { return Available <= 0 ? (Spent > 0 ? 1.5 : 0) : (double)(Spent / Available); } } }
        // this month's available = the monthly amount + (with rollover) what was left over in earlier months since the budget began;
        // an overspent month carries nothing (it doesn't eat into the next one)
        public static Status For(FinData d, Budget b, string month)
        {
            var since = string.IsNullOrEmpty(b.Since) ? month : b.Since;
            decimal carry = 0;
            if (b.Rollover)
                for (var m = Dates.MonthStart(since); string.CompareOrdinal(Dates.MonthKey(m), month) < 0 && m != DateTime.MinValue; m = m.AddMonths(1))
                {
                    var key = Dates.MonthKey(m);
                    var spent = Spent(d, b.Category, key);
                    carry = Math.Max(0, b.Monthly + carry - spent);
                }
            return new Status { Budget = b, Carried = carry, Available = b.Monthly + carry, Spent = Spent(d, b.Category, month) };
        }
        public static decimal Spent(FinData d, string category, string month) { return Spending.Countable(d).Where(t => t.Category == category && t.Month == month).Sum(t => -t.Amount); }
    }

    // ================= the subscription finder
    public static class Recurring
    {
        public class Found
        {
            public string Key, Name, Category; public decimal Amount; public int IntervalDays; public string Every; public DateTime Last, Next;
            public int Count; public decimal Yearly; public bool Cancelled, Stopped, Income, Gaming, BillLike;
            public int[] Days; public string Weekend = ""; public bool Holidays;   // 1.5: twice a month (IntervalDays = Semi)
            public decimal? Original; public string OriginalCurrency;             // 1.6: the last payment as charged, when Amount is converted (Rates.cs)
            public bool Semi { get { return Days != null; } }
        }
        public const int Semi = 15;   // 1.5: IntervalDays of a twice-a-month one
        // the same merchant, a similar amount (within 20% of the usual), at a regular interval (weekly, fortnightly, monthly, quarterly,
        // yearly - with a few days' slack), at least 3 times (2 for yearly). Transfers aren't subscriptions.
        public static List<Found> Find(FinData d, DateTime today, bool income = false)
        {
            var list = new List<Found>();
            var txns = d.Txns.Where(t => !t.IsTransfer && (income ? t.Amount > 0 : t.Amount < 0)).Select(Rates.InHome(d)).ToList();   // 1.6: amounts of accounts with a rate converted
            foreach (var g in txns.GroupBy(t => Categorizer.MerchantKey(t.Description)))
            {
                if (string.IsNullOrEmpty(g.Key)) continue;
                var items = g.OrderBy(t => t.Date).ToList();
                // keep the payments near the usual amount (a one-off big purchase at the same shop doesn't break the pattern)
                var median = Median(items.Select(t => Math.Abs(t.Amount)).ToList());
                var near = items.Where(t => Math.Abs(Math.Abs(t.Amount) - median) <= median * 0.2m + 0.01m).ToList();
                var f = Detect(near, today); if (f == null) continue;
                f.Key = g.Key; f.Name = Categorizer.MerchantName(g.Key); f.Income = income;
                var lastTxn = near[near.Count - 1]; if (lastTxn.Original.HasValue) { f.Original = Math.Abs(lastTxn.Original.Value); f.OriginalCurrency = lastTxn.OriginalCurrency; }
                f.Category = near.GroupBy(t => t.Category).OrderByDescending(x => x.Count()).First().Key;
                f.Cancelled = d.CancelledSubs.Contains(g.Key);
                f.Gaming = Gamer.Classify(near[near.Count - 1].Description) != null;
                f.BillLike = d.Bills.Any(b => b.Merchant == g.Key || Categorizer.MerchantKey(b.Name) == g.Key) || BillCats.Contains(f.Category ?? "");
                if (d.IgnoredSubs.Contains(g.Key)) continue;
                list.Add(f);
            }
            return list.OrderByDescending(x => x.Yearly).ToList();
        }
        static readonly int[][] Periods = { new[] { 7, 2 }, new[] { 14, 3 }, new[] { 30, 4 }, new[] { 91, 10 }, new[] { 182, 14 }, new[] { 365, 16 } };
        public static Found Detect(List<Txn> items, DateTime today)
        {
            if (items.Count < 2) return null;
            var dates = items.Select(t => t.When).Distinct().OrderBy(x => x).ToList();
            if (dates.Count < 2) return null;
            var gaps = new List<double>(); for (int i = 1; i < dates.Count; i++) gaps.Add((dates[i] - dates[i - 1]).TotalDays);
            var mg = Median(gaps.Select(x => (decimal)x).ToList());
            // 1.5: twice a month (the 1st and 15th...) before "every 2 weeks", which it would otherwise be read as (and drift by a day or two)
            if (mg >= 12 && mg <= 18) { var tw = DetectTwice(items, dates, gaps, today); if (tw != null) return tw; }
            foreach (var p in Periods)
            {
                int period = p[0], slack = p[1];
                if (Math.Abs((double)mg - period) > slack) continue;
                // most gaps must fit the period (one missed payment = a double gap, allowed once)
                int fit = gaps.Count(x => Math.Abs(x - period) <= slack), dbl = gaps.Count(x => Math.Abs(x - 2 * period) <= slack * 2);
                int need = period >= 365 ? 1 : 2;
                if (fit < need || fit + dbl < gaps.Count - (gaps.Count >= 6 ? 1 : 0)) return null;
                if (period < 365 && dates.Count < (period >= 91 ? 4 : 3)) return null;
                // a subscription costs about the same each time: the last payments within 25% of each other (fuel or groceries vary more)
                var lastAmts = items.Skip(Math.Max(0, items.Count - 6)).Select(t => Math.Abs(t.Amount)).ToList();
                if (lastAmts.Min() <= 0 || lastAmts.Max() / lastAmts.Min() > 1.25m) return null;
                var last = dates[dates.Count - 1];
                // stopped: no payment for well over two periods
                bool stale = (today - last).TotalDays > period * 2 + slack * 2;
                var amt = Math.Abs(items[items.Count - 1].Amount);
                var next = period == 30 ? last.AddMonths(1) : period == 91 ? last.AddMonths(3) : period == 182 ? last.AddMonths(6) : period == 365 ? last.AddYears(1) : last.AddDays(period);
                while (next < today.Date) next = period == 30 ? next.AddMonths(1) : period == 91 ? next.AddMonths(3) : period == 182 ? next.AddMonths(6) : period == 365 ? next.AddYears(1) : next.AddDays(period);
                return new Found { Amount = amt, IntervalDays = period, Every = Word(period), Last = last, Next = next, Count = items.Count, Yearly = Math.Round(amt * PerYear(period), 2), Stopped = stale };
            }
            return null;
        }
        // 1.5: the same two days each month (allowing for a weekend moving it to the Friday before or the Monday after), at least 6 payments
        // over 3 months, at most one missed. The days tried: the ones seen, plus the 1st, the 15th and the last day.
        static Found DetectTwice(List<Txn> items, List<DateTime> dates, List<double> gaps, DateTime today)
        {
            if (dates.Count < 6 || gaps.Any(g => g < 8 || g > 35) || gaps.Count(g => g > 22) > 1) return null;
            var lastAmts = items.Skip(Math.Max(0, items.Count - 6)).Select(t => Math.Abs(t.Amount)).ToList();
            if (lastAmts.Min() <= 0 || lastAmts.Max() / lastAmts.Min() > 1.25m) return null;
            var seen = new HashSet<DateTime>(dates);
            var cands = dates.GroupBy(x => x.Day).Where(g => g.Count() >= 2).Select(g => g.Key).Concat(new[] { 1, 15, TwiceMonthly.LastDay }).Distinct().OrderBy(x => x).ToList();
            DateTime first = dates[0], last = dates[dates.Count - 1];
            int[] best = null; string bestRule = null; bool bestHol = false; int bestHit = -1, bestMiss = int.MaxValue;
            foreach (var a in cands) foreach (var b in cands)
                {
                    if (b <= a || b - a < 8) continue;
                    var days = new[] { a, b };
                    foreach (var rule in new[] { "", "before", "after" }) foreach (var hol in new[] { false, true })
                        {
                            if (rule == "" && hol) continue;
                            var exp = TwiceMonthly.Plain(days, first.AddDays(-5)).Select(x => WorkDays.Adjust(x, rule, hol)).TakeWhile(x => x <= last.AddDays(5)).Where(x => x >= first && x <= last).ToList();
                            int hit = exp.Count(seen.Contains), miss = exp.Count - hit;
                            if (hit < dates.Count - (dates.Count >= 10 ? 1 : 0) || miss > 1) continue;
                            if (hit > bestHit || (hit == bestHit && miss < bestMiss)) { best = days; bestRule = rule; bestHol = hol; bestHit = hit; bestMiss = miss; }
                        }
                }
            if (best == null) return null;
            var amt = Math.Abs(items[items.Count - 1].Amount);
            var next = TwiceMonthly.Plain(best, today.Date.AddDays(-5)).Select(x => WorkDays.Adjust(x, bestRule, bestHol)).First(x => x >= today.Date);
            return new Found { Amount = amt, IntervalDays = Semi, Every = "twice a month", Days = best, Weekend = bestRule, Holidays = bestHol, Last = last, Next = next, Count = items.Count,
                Yearly = Math.Round(amt * 24, 2), Stopped = (today - last).TotalDays > 40 };
        }
        // 1.5: the expected dates of a found one after `after` up to `to`
        public static IEnumerable<DateTime> Expected(Found s, DateTime after, DateTime to)
        {
            if (s.Semi) { foreach (var x in TwiceMonthly.Plain(s.Days, s.Next.AddDays(-5)).Select(x => WorkDays.Adjust(x, s.Weekend, s.Holidays)).TakeWhile(x => x <= to)) if (x > after && x >= s.Next) yield return x; yield break; }
            for (var n = s.Next; n <= to; n = Step(n, s.IntervalDays)) if (n > after) yield return n;
        }
        public static DateTime Step(DateTime d, int period) { return period == 30 ? d.AddMonths(1) : period == 91 ? d.AddMonths(3) : period == 182 ? d.AddMonths(6) : period == 365 ? d.AddYears(1) : d.AddDays(period); }
        public static readonly string[] BillCats = { "rent", "utilities", "insurance", "bills", "fees" };
        public static decimal PerYear(int period) { switch (period) { case 7: return 52; case 14: return 26; case Semi: return 24; case 30: return 12; case 91: return 4; case 182: return 2; case 365: return 1; default: return 365m / period; } }
        public static string Word(int period) { switch (period) { case 7: return "weekly"; case 14: return "every 2 weeks"; case 30: return "monthly"; case 91: return "quarterly"; case 182: return "twice a year"; default: return "yearly"; } }
        static decimal Median(List<decimal> v) { if (v.Count == 0) return 0; v = v.OrderBy(x => x).ToList(); int m = v.Count / 2; return v.Count % 2 == 1 ? v[m] : (v[m - 1] + v[m]) / 2; }
    }

    // ================= bills
    public static class Bills
    {
        public static DateTime Advance(DateTime d, string repeat)
        {
            switch (repeat) { case "weekly": return d.AddDays(7); case "quarterly": return d.AddMonths(3); case "yearly": return d.AddYears(1); case "monthly": return d.AddMonths(1); default: return d; }
        }
        // 1.5: the plain date after d for this bill - twice a month goes to its next day of the two
        public static DateTime Advance(Bill b, DateTime d)
        {
            if (b.Semi && TwiceMonthly.Valid(b.Days)) return TwiceMonthly.After(b.Days, d);
            return Advance(d, b.Repeat);
        }
        static bool Once(Bill b) { return b.Repeat == "once" || string.IsNullOrEmpty(b.Repeat); }
        // 1.5: a plain date moved by the bill's weekend rule
        public static DateTime Moved(Bill b, DateTime d) { return WorkDays.Adjust(d, b.Weekend, b.Holidays); }
        // the due dates of a bill from `from` up to `to` (1.5: twice a month, and moved off weekends by its rule)
        public static IEnumerable<DateTime> Occurrences(Bill b, DateTime from, DateTime to)
        {
            var d = Dates.Parse(b.NextDue); if (d == DateTime.MinValue || b.Paused) yield break;
            int guard = 0;
            while (d <= to.AddDays(7) && guard++ < 1000)
            {
                var m = Moved(b, d);
                if (m >= from && m <= to) yield return m;
                if (Once(b)) yield break;
                var n = Advance(b, d); if (n <= d) yield break;   // an unknown repeat never loops
                d = n;
            }
        }
        // 1.5: what the bill's repeat says, in words
        public static string RepeatLabel(Bill b)
        {
            var r = b.Semi && TwiceMonthly.Valid(b.Days) ? TwiceMonthly.Label(b.Days) : Once(b) ? "once" : b.Repeat == "quarterly" ? "every 3 months" : b.Repeat;
            return r;
        }
        public static string RuleLabel(Bill b) { return WorkDays.RuleLabel(b.Weekend, b.Holidays); }
        // bills and scheduled pay together (the calendar and the upcoming lists)
        public static IEnumerable<Bill> All(FinData d) { return d.Bills.Concat(d.Incomes); }
        // moves each repeating bill's next due date past today; a payment seen in your transactions (same merchant, near the date)
        // marks it paid. Reminders only - nothing is ever paid by the app. 1.5: scheduled pay too (a payment in = "last paid").
        public static void Roll(FinData d, DateTime today)
        {
            foreach (var b in All(d).ToList())
            {
                var due = Dates.Parse(b.NextDue); if (due == DateTime.MinValue) continue;
                if (!string.IsNullOrEmpty(b.Merchant))
                {
                    var paid = d.Txns.Where(t => (b.Income ? t.Amount > 0 : t.Amount < 0) && Categorizer.MerchantKey(t.Description) == b.Merchant).OrderBy(t => t.Date).LastOrDefault();
                    if (paid != null && string.CompareOrdinal(paid.Date, b.LastPaid ?? "") > 0) b.LastPaid = paid.Date;
                }
                if (Once(b)) continue;
                int guard = 0;
                while (Moved(b, due) < today.Date && guard++ < 500) { var n = Advance(b, due); if (n <= due) break; due = n; }
                b.NextDue = Dates.Str(due);
            }
        }
        // 1.5: the next date (moved for a weekend) on or after today, MinValue if none
        public static DateTime Next(Bill b, DateTime today) { return Occurrences(b, today.Date, today.Date.AddDays(800)).FirstOrDefault(); }
        public static List<Bill> DueSoon(FinData d, DateTime today, int days)
        {
            return d.Bills.Where(b => !b.Paused && Occurrences(b, today.Date, today.Date.AddDays(days)).Any()).OrderBy(b => b.NextDue).ToList();
        }
        // for the settings file: each bill's next due date and reminder days - no names, no amounts
        public static List<FinSettings.Reminder> Schedule(FinData d, DateTime today)
        {
            return d.Bills.Where(b => !b.Paused).Select(b => new { b, n = Occurrences(b, today.Date, today.Date.AddDays(400)).FirstOrDefault() })
                .Where(x => x.n != DateTime.MinValue).Select(x => new FinSettings.Reminder { Id = x.b.Id, Due = Dates.Str(x.n), Days = Math.Max(0, Math.Min(30, x.b.RemindDays)) }).ToList();
        }
        // from the saved schedule (works while locked): how many bills are due in the next `days`
        public static int CountDue(List<FinSettings.Reminder> schedule, DateTime today, int days)
        {
            return (schedule ?? new List<FinSettings.Reminder>()).Count(r => { var d = Dates.Parse(r.Due); return d != DateTime.MinValue && d >= today.Date && d <= today.Date.AddDays(days); });
        }
        // reminders that should go out now (each bill occurrence once)
        public static List<FinSettings.Reminder> ToRemind(FinSettings s, DateTime today)
        {
            return s.Upcoming.Where(r => { var d = Dates.Parse(r.Due); return d != DateTime.MinValue && d >= today.Date && (d - today.Date).TotalDays <= r.Days && !s.Notified.Contains(r.Id + "|" + r.Due); }).ToList();
        }
    }

    // ================= the cash-flow forecast (an estimate)
    public static class Forecast
    {
        public class Event { public DateTime Day; public string Name; public decimal Amount; public string Kind; public bool Converted; }
        public class Result { public decimal Start; public List<decimal> Daily = new List<decimal>(); public List<Event> Events = new List<Event>(); public decimal Everyday; public decimal Low; public DateTime LowDay; }
        // 1.6: the accounts it starts from: open cash accounts in the home currency or one with a rate (converted)
        public static List<Account> CashAccounts(FinData d) { return d.Accounts.Where(a => !a.Closed && AccountTypes.Cash(a.Type) && Rates.Counts(d, a)).ToList(); }
        public static decimal Cash(FinData d, DateTime day) { return CashAccounts(d).Sum(a => Balances.InHome(d, a, day) ?? 0); }
        // starts from what's in your checking, savings and cash accounts today (home currency); adds expected income (recurring pay),
        // bills, recurring charges not already covered by a bill, and - optionally - your average everyday spending of the last 90 days
        public static Result Run(FinData d, DateTime today, int days)
        {
            var r = new Result(); today = today.Date;
            r.Start = Cash(d, today);
            var end = today.AddDays(days);
            foreach (var b in d.Bills.Where(b => !b.Paused && b.Amount.HasValue))
                foreach (var o in Bills.Occurrences(b, today.AddDays(1), end)) r.Events.Add(new Event { Day = o, Name = b.Name, Amount = -Math.Abs(Rates.BillAmount(d, b)), Kind = "bill", Converted = Rates.IsConverted(d, b) });
            // 1.5: scheduled pay (twice a month, weekend rule) - and found pay from the same payer isn't counted twice
            foreach (var b in d.Incomes.Where(b => !b.Paused && b.Amount.HasValue))
                foreach (var o in Bills.Occurrences(b, today.AddDays(1), end)) r.Events.Add(new Event { Day = o, Name = b.Name, Amount = Math.Abs(Rates.BillAmount(d, b)), Kind = "pay", Converted = Rates.IsConverted(d, b) });
            var billMerchants = new HashSet<string>(d.Bills.Where(b => !string.IsNullOrEmpty(b.Merchant)).Select(b => b.Merchant));
            var billNames = new HashSet<string>(d.Bills.Select(b => Categorizer.MerchantKey(b.Name)));
            var payKeys = new HashSet<string>(d.Incomes.Where(b => !string.IsNullOrEmpty(b.Merchant)).Select(b => b.Merchant).Concat(d.Incomes.Select(b => Categorizer.MerchantKey(b.Name))));
            foreach (var s in Recurring.Find(d, today).Where(s => !s.Cancelled && !s.Stopped && !billMerchants.Contains(s.Key) && !billNames.Contains(s.Key)))
                foreach (var n in Recurring.Expected(s, today, end)) r.Events.Add(new Event { Day = n, Name = s.Name, Amount = -s.Amount, Kind = "recurring", Converted = s.Original.HasValue });
            foreach (var s in Recurring.Find(d, today, true).Where(s => !s.Cancelled && !s.Stopped && !payKeys.Contains(s.Key)))
                foreach (var n in Recurring.Expected(s, today, end)) r.Events.Add(new Event { Day = n, Name = s.Name, Amount = s.Amount, Kind = "income", Converted = s.Original.HasValue });
            if (d.ForecastEveryday) r.Everyday = Everyday(d, today);
            r.Events = r.Events.OrderBy(e => e.Day).ToList();
            decimal bal = r.Start; r.Low = bal; r.LowDay = today;
            for (int i = 1; i <= days; i++)
            {
                var day = today.AddDays(i);
                bal += r.Events.Where(e => e.Day == day).Sum(e => e.Amount) - r.Everyday;
                r.Daily.Add(Math.Round(bal, 2));
                if (bal < r.Low) { r.Low = bal; r.LowDay = day; }
            }
            return r;
        }
        // average daily spending of the last 90 days that isn't a recurring charge or a bill (from any account - card spending gets paid from cash)
        public static decimal Everyday(FinData d, DateTime today)
        {
            var from = Dates.Str(today.AddDays(-90)); var to = Dates.Str(today);
            var rec = new HashSet<string>(Recurring.Find(d, today).Select(s => s.Key));
            foreach (var b in d.Bills) { if (!string.IsNullOrEmpty(b.Merchant)) rec.Add(b.Merchant); rec.Add(Categorizer.MerchantKey(b.Name)); }
            var spent = Spending.Countable(d).Where(t => string.CompareOrdinal(t.Date, from) > 0 && string.CompareOrdinal(t.Date, to) <= 0 && !rec.Contains(Categorizer.MerchantKey(t.Description))).Sum(t => -t.Amount);
            var first = d.Txns.Count == 0 ? today : d.Txns.Min(t => t.When);
            var span = Math.Max(1, Math.Min(90, (today - first).TotalDays));
            return Math.Round(Math.Max(0, spent) / (decimal)span, 2);
        }
    }

    // ================= the Gamer view
    public static class Gamer
    {
        public class Hit { public string Platform, Kind; }   // Kind: Store, Subscription, In-game currency, Skins
        static readonly string[][] Patterns = {
            // subscriptions first (they'd also match the store names)
            new[] { "game ?pass|xbox ?live|xbox game pass", "Xbox", "Subscription" }, new[] { "ps ?plus|playstation ?plus|playstation\\s*now", "PlayStation", "Subscription" },
            new[] { "nitro|discord", "Discord", "Subscription" }, new[] { "nintendo switch online|nso membership", "Nintendo", "Subscription" },
            new[] { "ea play|ea \\*play", "EA", "Subscription" }, new[] { "ubisoft ?\\+|ubisoft plus", "Ubisoft", "Subscription" }, new[] { "humble choice", "Humble", "Subscription" },
            new[] { "twitch", "Twitch", "Subscription" }, new[] { "apple arcade", "Apple", "Subscription" }, new[] { "geforce now|nvidia cloud", "NVIDIA", "Subscription" },
            // in-game currency
            new[] { "v-?bucks|fortnite", "Epic", "In-game currency" }, new[] { "robux|roblox", "Roblox", "In-game currency" },
            new[] { "riot points|valorant points|riot games", "Riot", "In-game currency" }, new[] { "cod points|call of duty|activision", "Activision", "In-game currency" },
            new[] { "fifa points|fc points|ea sports fc", "EA", "In-game currency" }, new[] { "minecoins|minecraft", "Minecraft", "In-game currency" },
            new[] { "genshin|hoyoverse|mihoyo|cognosphere", "HoYoverse", "In-game currency" }, new[] { "supercell", "Supercell", "In-game currency" },
            new[] { "garena|midasbuy|coda ?shop|codashop|razer gold", "Top-up", "In-game currency" }, new[] { "delta force|tencent games|level infinite", "Tencent", "In-game currency" },
            // skins
            new[] { "skinport|csfloat|buff163|dmarket|bitskins|skinbaron", "Skins", "Skins" },
            // stores
            new[] { "steam|valve", "Steam", "Store" }, new[] { "epic games|epicgames", "Epic", "Store" }, new[] { "playstation|psn|sony interactive", "PlayStation", "Store" },
            new[] { "xbox|microsoft\\*xbox", "Xbox", "Store" }, new[] { "nintendo", "Nintendo", "Store" }, new[] { "gog\\.com|gog sp", "GOG", "Store" },
            new[] { "humble", "Humble", "Store" }, new[] { "itch\\.io|itchio", "itch.io", "Store" }, new[] { "battle\\.net|blizzard", "Blizzard", "Store" },
            new[] { "ea \\*|ea\\.com|origin\\.com|electronic arts", "EA", "Store" }, new[] { "ubisoft", "Ubisoft", "Store" }, new[] { "rockstar", "Rockstar", "Store" },
            new[] { "g2a|eneba|cdkeys|green man gaming|fanatical|kinguin", "Key store", "Store" } };
        static readonly List<Tuple<Regex, string, string>> compiled = Patterns.Select(p => Tuple.Create(new Regex(p[0], RegexOptions.IgnoreCase | RegexOptions.CultureInvariant), p[1], p[2])).ToList();
        public static Hit Classify(string description)
        {
            var s = description ?? "";
            foreach (var c in compiled) if (c.Item1.IsMatch(s)) return new Hit { Platform = c.Item2, Kind = c.Item3 };
            return null;
        }
        public class Row { public Txn Txn; public Hit Hit; }
        // gaming spending: matched by merchant patterns, or put in a gaming category by you; refunds net against it
        public static List<Row> Rows(FinData d)
        {
            var gamingCats = new HashSet<string>(d.Categories.Where(c => c.Gaming).Select(c => c.Id));
            // 1.5: a part of a split counts only when its own category is a gaming one (the store name alone would pull in every part)
            return Spending.Countable(d).Select(t => new Row { Txn = t, Hit = Splits.IsPartView(t) ? (gamingCats.Contains(t.Category) ? Classify(t.Description + " " + t.Memo) ?? new Hit { Platform = "Other", Kind = "Store" } : null)
                : Classify(t.Description + " " + t.Memo) ?? (gamingCats.Contains(t.Category) ? new Hit { Platform = "Other", Kind = "Store" } : null) })
                .Where(r => r.Hit != null).ToList();
        }
        public static Dictionary<string, decimal> ByMonth(List<Row> rows) { return rows.GroupBy(r => r.Txn.Month).ToDictionary(g => g.Key, g => -g.Sum(r => r.Txn.Amount)); }
        public static Dictionary<string, decimal> ByYear(List<Row> rows) { return rows.GroupBy(r => r.Txn.Date.Substring(0, 4)).ToDictionary(g => g.Key, g => -g.Sum(r => r.Txn.Amount)); }
        public static Dictionary<string, decimal> ByKind(List<Row> rows, string year) { return rows.Where(r => year == null || r.Txn.Date.StartsWith(year)).GroupBy(r => r.Hit.Kind).ToDictionary(g => g.Key, g => -g.Sum(r => r.Txn.Amount)); }
        public static Dictionary<string, decimal> ByPlatform(List<Row> rows, string year) { return rows.Where(r => year == null || r.Txn.Date.StartsWith(year)).GroupBy(r => r.Hit.Platform).ToDictionary(g => g.Key, g => -g.Sum(r => r.Txn.Amount)); }
    }
}
