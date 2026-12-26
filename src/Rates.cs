// Hallow Financials 1.6 - your own exchange rates: one typed rate per currency ("1 EUR = 1.0834 USD"), with the date you set it. Nothing is
// ever fetched. Accounts in a currency with a rate then count in the totals, always marked as converted with the rate and its date; without
// a rate everything is as it was before 1.6 (listed with their own balance, not added). The amounts themselves are never changed:
// converting hands out copies (Txn.Original says what the real amount was). Decimal arithmetic, each amount rounded to cents once
// (Math.Round(x, 2), as everywhere in the app), so the categories always add up to the total.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Runtime.Serialization;

namespace HallowFinancials
{
    [DataContract] public class RateEntry : IExtensibleDataObject
    {
        public ExtensionDataObject ExtensionData { get; set; }
        [DataMember] public string Currency = "";   // EUR
        [DataMember] public string Home = "";       // the home currency it was typed for (after a change of home currency it simply doesn't count)
        [DataMember] public decimal Rate;           // home currency for 1 of Currency
        [DataMember] public string Date = "";       // yyyy-MM-dd, the day you say it's from
        [OnDeserialized] void Fix(StreamingContext c) { if (Currency == null) Currency = ""; if (Home == null) Home = ""; if (Date == null) Date = ""; }
    }

    public static class Rates
    {
        public const int OldDays = 90;
        public const decimal Min = 0.000001m, Max = 1000000m;

        public static bool IsHome(FinData d, string cur) { return NetWorth.Same(cur, d.HomeCurrency); }
        // the rate for a currency, null when there's none (or it's the home currency itself)
        public static RateEntry For(FinData d, string cur)
        {
            if (string.IsNullOrEmpty(cur) || IsHome(d, cur)) return null;
            return d.Rates.LastOrDefault(r => NetWorth.Same(r.Currency, cur) && NetWorth.Same(r.Home, d.HomeCurrency) && r.Rate >= Min && r.Rate <= Max);
        }
        public static decimal Convert(decimal v, RateEntry r) { return Math.Round(v * r.Rate, 2); }
        // an amount in the home currency; null = another currency without a rate
        public static decimal? ToHome(FinData d, decimal v, string cur)
        {
            if (string.IsNullOrEmpty(cur) || IsHome(d, cur)) return v;
            var r = For(d, cur); return r == null ? (decimal?)null : Convert(v, r);
        }
        // does this account count in totals: the home currency, or a currency with a rate
        public static bool Counts(FinData d, Account a) { return IsHome(d, a.Currency) || For(d, a.Currency) != null; }
        // open accounts that count only because of a rate
        public static List<Account> Converted(FinData d) { return d.Accounts.Where(a => !a.Closed && For(d, a.Currency) != null).ToList(); }

        // transactions in the home currency: the ones of an account with a rate as converted copies (each part of a split on its own, the
        // whole = its parts), every other one handed out as it is
        public static Func<Txn, Txn> InHome(FinData d)
        {
            var by = new Dictionary<string, KeyValuePair<string, RateEntry>>();
            foreach (var a in d.Accounts) { var r = For(d, a.Currency); if (r != null) by[a.Id] = new KeyValuePair<string, RateEntry>(a.Currency.ToUpperInvariant(), r); }
            if (by.Count == 0) return t => t;
            return t =>
            {
                KeyValuePair<string, RateEntry> x; if (!by.TryGetValue(t.AccountId ?? "", out x)) return t;
                var v = new Txn { Id = t.Id, AccountId = t.AccountId, Date = t.Date, Description = t.Description, Memo = t.Memo, FitId = t.FitId, Category = t.Category, CatSource = t.CatSource, TransferId = t.TransferId, ImportId = t.ImportId, Note = t.Note,
                    Original = t.Amount, OriginalCurrency = x.Key };
                if (t.Splits != null) v.Splits = t.Splits.Select(p => new SplitPart { Category = p.Category, Note = p.Note, Amount = Convert(p.Amount, x.Value) }).ToList();
                v.Amount = t.IsSplit ? v.Splits.Sum(p => p.Amount) : Convert(t.Amount, x.Value);
                return v;
            };
        }
        // what a bill (or pay) adds to a sum: converted when its currency has a rate, otherwise the number typed (as before 1.6)
        public static decimal BillAmount(FinData d, Bill b) { return b.Amount.HasValue ? ToHome(d, b.Amount.Value, b.Currency) ?? b.Amount.Value : 0; }
        public static bool IsConverted(FinData d, Bill b) { return b.Amount.HasValue && For(d, b.Currency) != null; }

        // ---- typing one
        // "1.0834", "1,0834" (a decimal comma); anything that could be read two ways is refused rather than guessed
        public static bool TryParse(string text, out decimal rate, out string error)
        {
            rate = 0; error = null; var t = (text ?? "").Trim();
            if (t.Length == 0) { error = "Type the rate."; return false; }
            if (t.Contains(",") && t.Contains(".") || t.Count(ch => ch == ',') > 1) { error = "Write the rate with one decimal point, like 1.0834."; return false; }
            t = t.Replace(',', '.');
            if (!decimal.TryParse(t, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out rate)) { rate = 0; error = "That isn't a rate - write a number like 1.0834."; return false; }
            if (rate < Min || rate > Max) { rate = 0; error = "A rate is more than zero (and at most 1,000,000)."; return false; }
            return true;
        }
        // null = set
        public static string Set(FinData d, string cur, string rateText, string dateText, DateTime today)
        {
            cur = (cur ?? "").Trim().ToUpperInvariant();
            if (cur.Length != 3 || cur.Any(ch => ch < 'A' || ch > 'Z')) return "Currency is a 3-letter code like USD, EUR or GBP.";
            if (IsHome(d, cur)) return "That's your home currency - it needs no rate.";
            decimal v; string e; if (!TryParse(rateText, out v, out e)) return e;
            var day = Dates.Parse((dateText ?? "").Trim());
            if (day == DateTime.MinValue) return "Write the date as yyyy-mm-dd.";
            if (day > today.Date) return "The date is in the future - put the day the rate is from.";
            Remove(d, cur);
            d.Rates.Add(new RateEntry { Currency = cur, Home = d.HomeCurrency.ToUpperInvariant(), Rate = v, Date = Dates.Str(day) });
            return null;
        }
        public static bool Remove(FinData d, string cur) { return d.Rates.RemoveAll(r => NetWorth.Same(r.Currency, cur) && NetWorth.Same(r.Home, d.HomeCurrency)) > 0; }

        // ---- words
        // the currencies there could be a rate for: your accounts', your bills', and any that has one
        public static List<string> Currencies(FinData d)
        {
            return d.Accounts.Where(a => !a.Closed).Select(a => a.Currency).Concat(Bills.All(d).Select(b => b.Currency)).Concat(d.Rates.Where(r => NetWorth.Same(r.Home, d.HomeCurrency)).Select(r => r.Currency))
                .Where(x => !string.IsNullOrEmpty(x) && !IsHome(d, x)).Select(x => x.ToUpperInvariant()).Distinct().OrderBy(x => x, StringComparer.Ordinal).ToList();
        }
        // the rates that change a total now
        public static List<RateEntry> InUse(FinData d)
        {
            return Currencies(d).Where(x => d.Accounts.Any(a => NetWorth.Same(a.Currency, x)) || Bills.All(d).Any(b => b.Amount.HasValue && NetWorth.Same(b.Currency, x))).Select(x => For(d, x)).Where(r => r != null).ToList();
        }
        public static string Num(decimal rate) { return rate.ToString("0.############", CultureInfo.InvariantCulture); }
        public static string Label(RateEntry r) { return "1 " + r.Currency.ToUpperInvariant() + " = " + Num(r.Rate) + " " + r.Home.ToUpperInvariant() + " (set " + Dates.Nice(r.Date) + ")"; }
        // "Converted at your own rate: 1 EUR = 1.0834 USD (set 3 Dec 2026)." - null when nothing is converted
        public static string Note(FinData d)
        {
            var l = InUse(d); if (l.Count == 0) return null;
            return "Converted at your own rate" + (l.Count == 1 ? "" : "s") + ": " + string.Join(", ", l.Select(Label)) + ".";
        }
        public static int Age(RateEntry r, DateTime today) { var x = Dates.Parse(r.Date); return x == DateTime.MinValue ? int.MaxValue : (int)(today.Date - x).TotalDays; }
        // the gentle hint about rates older than 90 days - null when there are none
        public static string OldNote(FinData d, DateTime today)
        {
            var old = InUse(d).Where(r => Age(r, today) > OldDays).ToList(); if (old.Count == 0) return null;
            return "Your " + string.Join(" and ", old.Select(r => r.Currency.ToUpperInvariant() + " rate" + (Age(r, today) == int.MaxValue ? " has no date" : " is " + Age(r, today) + " days old"))) + " - you can type a newer one in Settings > Exchange rates.";
        }
    }
}
