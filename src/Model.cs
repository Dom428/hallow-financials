// Hallow Financials - what's inside the encrypted vault. Every class keeps members it doesn't know (IExtensibleDataObject), so a
// newer version's extra data survives a save by this one. Amounts are decimals, signed from the account's point of view:
// negative = money out (a purchase, a bill, a card charge), positive = money in (pay, a refund, a card payment received).
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Runtime.Serialization;

namespace HallowFinancials
{
    public static class AccountTypes
    {
        public static readonly string[] All = { "checking", "savings", "credit", "cash", "loan", "investment", "custom" };
        public static string Label(string t)
        {
            switch (t)
            {
                case "checking": return "Checking"; case "savings": return "Savings"; case "credit": return "Credit card"; case "cash": return "Cash";
                case "loan": return "Loan"; case "investment": return "Investment (balance only)"; default: return "Custom";
            }
        }
        public static bool Liability(string t) { return t == "credit" || t == "loan"; }
        // money you can spend from: the cash-flow forecast starts from these
        public static bool Cash(string t) { return t == "checking" || t == "savings" || t == "cash"; }
        public static string Icon(string t)
        {
            switch (t) { case "credit": return "credit-card"; case "cash": return "money-bill"; case "loan": return "building-columns"; case "investment": return "arrow-trend-up"; case "savings": return "piggy-bank"; default: return "wallet"; }
        }
    }

    [DataContract] public class Account : IExtensibleDataObject
    {
        public ExtensionDataObject ExtensionData { get; set; }
        [DataMember] public string Id = Guid.NewGuid().ToString("N");
        [DataMember] public string Name = "";
        [DataMember] public string Type = "checking";
        [DataMember] public string Currency = "USD";
        [DataMember] public decimal StartBalance;                 // the balance on StartDate (owed = negative)
        [DataMember] public string StartDate = "";                // yyyy-MM-dd; transactions before it don't change the balance
        [DataMember] public string Bank = "";                     // the bank's name as you typed it (or SimpleFIN's org name)
        [DataMember] public string Mask = "";                     // the last 4 of the account number from an OFX file (never the full number)
        [DataMember] public string SimpleFinId;                   // linked SimpleFIN account
        [DataMember] public bool Closed;
        [DataMember] public List<Checkpoint> Checkpoints = new List<Checkpoint>();   // known balances (statement / OFX / SimpleFIN)
        [OnDeserialized] void Fix(StreamingContext c) { if (Name == null) Name = ""; if (string.IsNullOrEmpty(Type)) Type = "checking"; if (string.IsNullOrEmpty(Currency)) Currency = "USD"; if (StartDate == null) StartDate = ""; if (Bank == null) Bank = ""; if (Mask == null) Mask = ""; if (Checkpoints == null) Checkpoints = new List<Checkpoint>(); }
    }
    [DataContract] public class Checkpoint : IExtensibleDataObject
    {
        public ExtensionDataObject ExtensionData { get; set; }
        [DataMember] public string Date = "";      // yyyy-MM-dd (the balance at the end of that day)
        [DataMember] public decimal Balance;
        [DataMember] public string Source = "";    // ofx, csv, simplefin, manual
    }

    [DataContract] public class Txn : IExtensibleDataObject
    {
        public ExtensionDataObject ExtensionData { get; set; }
        [DataMember] public string Id = Guid.NewGuid().ToString("N");
        [DataMember] public string AccountId = "";
        [DataMember] public string Date = "";                 // yyyy-MM-dd
        [DataMember] public decimal Amount;
        [DataMember] public string Description = "";          // as the bank wrote it
        [DataMember] public string Memo = "";
        [DataMember] public string FitId = "";                // OFX FITID or "sfin:<id>" - the duplicate check's first test
        [DataMember] public string Category = "";             // category id ("" = not sorted yet)
        [DataMember] public string CatSource = "";            // rule, learned, manual, transfer, import
        [DataMember] public string TransferId;                // both sides of a transfer between your own accounts share this
        [DataMember] public string ImportId = "";             // which import brought it in
        [DataMember] public string Note = "";
        // 1.5: a split - the parts (each in its own category) add up to Amount; null = not split. Category then holds the biggest part's
        // category (what older versions show), CatSource is "split" so rules, learning and transfer pairing leave it alone (Splits.cs).
        [DataMember(EmitDefaultValue = false)] public List<SplitPart> Splits;
        // 1.6: receipts kept with it (Receipts.cs; the files are beside the vault); null = none
        [DataMember(EmitDefaultValue = false)] public List<ReceiptRef> Receipts;
        // 1.6, never stored: set only on a copy converted to the home currency (Rates.InHome) - the real amount and its currency
        public decimal? Original; public string OriginalCurrency;
        [OnDeserialized] void Fix(StreamingContext c)
        {
            foreach (var f in new[] { "AccountId", "Date", "Description", "Memo", "FitId", "Category", "CatSource", "ImportId", "Note" }) { var p = GetType().GetField(f); if (p.GetValue(this) == null) p.SetValue(this, ""); }
            if (Splits != null) { Splits.RemoveAll(x => x == null); if (Splits.Count == 0) Splits = null; }
            if (Receipts != null) { Receipts.RemoveAll(x => x == null); if (Receipts.Count == 0) Receipts = null; }
        }
        public DateTime When { get { return Dates.Parse(Date); } }
        public string Month { get { return Date.Length >= 7 ? Date.Substring(0, 7) : ""; } }
        public bool IsSplit { get { return Splits != null && Splits.Count > 1; } }
        public bool IsTransfer { get { return TransferId != null || (!IsSplit && Category == "transfers"); } }
    }

    // 1.5: one part of a split transaction (signed like the transaction: a part of a purchase is negative)
    [DataContract] public class SplitPart : IExtensibleDataObject
    {
        public ExtensionDataObject ExtensionData { get; set; }
        [DataMember] public string Category = "";
        [DataMember] public decimal Amount;
        [DataMember] public string Note = "";
        [OnDeserialized] void Fix(StreamingContext c) { if (Category == null) Category = ""; if (Note == null) Note = ""; }
    }

    [DataContract] public class Category : IExtensibleDataObject
    {
        public ExtensionDataObject ExtensionData { get; set; }
        [DataMember] public string Id = "";
        [DataMember] public string Name = "";
        [DataMember] public string Kind = "spend";      // spend, income, transfer
        [DataMember] public string Icon = "tag";
        [DataMember] public bool Gaming;                // counted in the Gamer view
    }

    // a rule: description contains / matches a regex / amount range -> category. Learned ones come from your corrections.
    [DataContract] public class Rule : IExtensibleDataObject
    {
        public ExtensionDataObject ExtensionData { get; set; }
        [DataMember] public string Id = Guid.NewGuid().ToString("N");
        [DataMember] public string Kind = "contains";   // contains, regex, amount
        [DataMember] public string Text = "";
        [DataMember] public decimal? Min, Max;          // amount range (signed); with contains / regex it narrows them further
        [DataMember] public string AccountId;           // only this account (null = any)
        [DataMember] public string Category = "";
        [DataMember] public bool Learned;               // made from "always categorise like this?"
        [DataMember] public bool BuiltIn;               // one of the starting rules (you can delete them)
        [DataMember] public string Created = "";
    }

    [DataContract] public class Bill : IExtensibleDataObject
    {
        public ExtensionDataObject ExtensionData { get; set; }
        [DataMember] public string Id = Guid.NewGuid().ToString("N");
        [DataMember] public string Name = "";
        [DataMember] public decimal? Amount;            // expected (optional) - a positive number, it's paid out
        [DataMember] public string Currency = "";
        [DataMember] public string NextDue = "";        // yyyy-MM-dd
        [DataMember] public string Repeat = "monthly";  // once, weekly, monthly, quarterly, yearly
        [DataMember] public int RemindDays = 3;
        [DataMember] public string Category = "bills";
        [DataMember] public string Merchant = "";       // the merchant key it was made from (subscriptions) - matches payments
        [DataMember] public string LastPaid = "";       // yyyy-MM-dd of the last matching payment seen in your transactions
        [DataMember] public bool Paused;
        // 1.5: twice a month - the two days of the month (31 = the last day; a day past a month's end means its last day), e.g. { 1, 15 } or
        // { 15, 31 }. Repeat stays "monthly" so older versions and older phones still see it once a month rather than going wrong. null = not.
        [DataMember(EmitDefaultValue = false)] public int[] Days;
        // 1.5: when a date lands on a weekend (or, with Holidays, a US bank holiday): "" = keep it, "before" = the working day before (the
        // Friday), "after" = the working day after (the Monday). NextDue stays the plain date; Bills.Occurrences moves it.
        [DataMember(EmitDefaultValue = false)] public string Weekend;
        [DataMember(EmitDefaultValue = false)] public bool Holidays;
        public bool Semi { get { return Days != null && Days.Length == 2; } }
        public bool Income;   // not stored: true for the entries of FinData.Incomes (FinData.Fix sets it)
    }

    [DataContract] public class Budget : IExtensibleDataObject
    {
        public ExtensionDataObject ExtensionData { get; set; }
        [DataMember] public string Category = "";
        [DataMember] public decimal Monthly;
        [DataMember] public bool Rollover;              // leftovers carry into the next month (overspending doesn't)
        [DataMember] public string Since = "";          // yyyy-MM: the first month it counts from
    }

    // a remembered CSV layout, per bank (matched by the file's header row)
    [DataContract] public class CsvMapping : IExtensibleDataObject
    {
        public ExtensionDataObject ExtensionData { get; set; }
        [DataMember] public string Name = "";             // "Example Bank checking"
        [DataMember] public string Signature = "";        // the normalised header row
        [DataMember] public char Delimiter = ',';
        [DataMember] public bool HasHeader = true;
        [DataMember] public int Date = -1, Description = -1, Amount = -1, Debit = -1, Credit = -1, Balance = -1, Memo = -1;
        [DataMember] public string DateFormat = "";       // "" = detect
        [DataMember] public bool DecimalComma;
        [DataMember] public bool Flip;                    // the bank writes purchases as positive numbers
        [DataMember] public string AccountId;             // the account it was last imported into
        [DataMember(EmitDefaultValue = false)] public int? Category, Split;   // 1.5: a category column (names), the export's Split column (null = none)
    }

    [DataContract] public class ImportRecord : IExtensibleDataObject
    {
        public ExtensionDataObject ExtensionData { get; set; }
        [DataMember] public string Id = Guid.NewGuid().ToString("N");
        [DataMember] public string When = "";             // ISO time
        [DataMember] public string Kind = "";             // csv, ofx, qfx, simplefin
        [DataMember] public string AccountId = "";
        [DataMember] public int Added, Duplicates;
    }

    [DataContract] public class SimpleFinState : IExtensibleDataObject
    {
        public ExtensionDataObject ExtensionData { get; set; }
        [DataMember] public string AccessUrl;             // https://user:pass@host/path - only ever inside the encrypted vault
        [DataMember] public string LastSync = "";         // ISO time
        [DataMember] public string LastError = "";
    }

    [DataContract] public class FinData : IExtensibleDataObject
    {
        public ExtensionDataObject ExtensionData { get; set; }
        [DataMember] public int Format = 1;
        [DataMember] public string HomeCurrency = "USD";
        [DataMember] public List<Account> Accounts = new List<Account>();
        [DataMember] public List<Txn> Txns = new List<Txn>();
        [DataMember] public List<Category> Categories = new List<Category>();
        [DataMember] public List<Rule> Rules = new List<Rule>();
        [DataMember] public List<Bill> Bills = new List<Bill>();
        [DataMember] public List<Budget> Budgets = new List<Budget>();
        [DataMember] public List<CsvMapping> Mappings = new List<CsvMapping>();
        [DataMember] public List<ImportRecord> Imports = new List<ImportRecord>();
        [DataMember] public List<string> CancelledSubs = new List<string>();    // merchant keys you marked as cancelled (no more nagging)
        [DataMember] public List<string> IgnoredSubs = new List<string>();      // "not a subscription"
        [DataMember] public List<string> NoLearn = new List<string>();          // merchants you said "just this one" to
        [DataMember] public SimpleFinState SimpleFin;
        [DataMember] public bool ForecastEveryday = true;                       // the forecast includes average everyday spending
        [DataMember] public List<PhoneDevice> Phones = new List<PhoneDevice>(); // 1.3: phones that send expenses, and what happened to them (PhoneExpenses.cs)
        // 1.5: expected money in (pay) on a schedule - kept apart from Bills, so older versions (which would read them as bills paid out) skip them
        [DataMember(EmitDefaultValue = false)] public List<Bill> Incomes = new List<Bill>();
        // 1.6: your own exchange rates (Rates.cs), and receipt files nothing refers to any more (Receipts.Sweep deletes them after 15 days)
        [DataMember(EmitDefaultValue = false)] public List<RateEntry> Rates = new List<RateEntry>();
        [DataMember(EmitDefaultValue = false)] public List<ReceiptGone> ReceiptsGone = new List<ReceiptGone>();

        public void Fix()
        {
            if (Accounts == null) Accounts = new List<Account>(); if (Txns == null) Txns = new List<Txn>(); if (Categories == null) Categories = new List<Category>();
            if (Rules == null) Rules = new List<Rule>(); if (Bills == null) Bills = new List<Bill>(); if (Budgets == null) Budgets = new List<Budget>();
            if (Mappings == null) Mappings = new List<CsvMapping>(); if (Imports == null) Imports = new List<ImportRecord>();
            if (CancelledSubs == null) CancelledSubs = new List<string>(); if (IgnoredSubs == null) IgnoredSubs = new List<string>(); if (NoLearn == null) NoLearn = new List<string>();
            if (Phones == null) Phones = new List<PhoneDevice>();
            if (Incomes == null) Incomes = new List<Bill>();
            foreach (var b in Incomes) b.Income = true;
            if (Rates == null) Rates = new List<RateEntry>(); Rates.RemoveAll(r => r == null);
            if (ReceiptsGone == null) ReceiptsGone = new List<ReceiptGone>(); ReceiptsGone.RemoveAll(r => r == null);
            if (string.IsNullOrEmpty(HomeCurrency)) HomeCurrency = "USD";
            foreach (var d in Categorizer.DefaultCategories()) if (!Categories.Any(c => c.Id == d.Id)) Categories.Add(d);
        }
        public static FinData NewDefault()
        {
            var d = new FinData(); d.Fix();
            d.Rules.AddRange(Categorizer.DefaultRules());
            return d;
        }
        // a deep copy (for an encrypted backup written in the background while you keep working)
        public FinData Clone()
        {
            var ser = new System.Runtime.Serialization.Json.DataContractJsonSerializer(typeof(FinData));
            using (var ms = new System.IO.MemoryStream()) { ser.WriteObject(ms, this); ms.Position = 0; var c = (FinData)ser.ReadObject(ms); c.Fix(); return c; }
        }
        public Account AccountById(string id) { return Accounts.FirstOrDefault(a => a.Id == id); }
        public Category Cat(string id) { return Categories.FirstOrDefault(c => c.Id == id); }
        public string CatName(string id) { var c = Cat(id); return c == null ? (string.IsNullOrEmpty(id) ? "Uncategorised" : id) : c.Name; }
    }

    public static class Dates
    {
        public static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
        public static DateTime Parse(string s) { DateTime d; return DateTime.TryParseExact(s ?? "", "yyyy-MM-dd", Inv, DateTimeStyles.None, out d) ? d : DateTime.MinValue; }
        public static string Str(DateTime d) { return d.ToString("yyyy-MM-dd", Inv); }
        public static string MonthKey(DateTime d) { return d.ToString("yyyy-MM", Inv); }
        public static DateTime MonthStart(string key) { DateTime d; return DateTime.TryParseExact(key + "-01", "yyyy-MM-dd", Inv, DateTimeStyles.None, out d) ? d : DateTime.MinValue; }
        public static string MonthLabel(string key) { var d = MonthStart(key); return d == DateTime.MinValue ? key : d.ToString("MMM yyyy", Inv); }
        public static string ShortMonth(string key) { var d = MonthStart(key); return d == DateTime.MinValue ? key : d.ToString("MMM", Inv); }
        public static string Nice(string iso) { var d = Parse(iso); return d == DateTime.MinValue ? iso : d.ToString("d MMM yyyy", Inv); }
        public static List<string> LastMonths(DateTime today, int n) { var l = new List<string>(); for (int i = n - 1; i >= 0; i--) l.Add(MonthKey(new DateTime(today.Year, today.Month, 1).AddMonths(-i))); return l; }
    }

    // money as text: the currency's symbol where it's common, otherwise its code; always two decimals, grouping with commas
    public static class Money
    {
        public static string Symbol(string cur)
        {
            switch ((cur ?? "").ToUpperInvariant())
            {
                case "USD": case "CAD": case "AUD": case "NZD": case "MXN": return "$";
                case "EUR": return "\u20AC"; case "GBP": return "\u00A3"; case "JPY": case "CNY": return "\u00A5"; case "INR": return "\u20B9"; case "KRW": return "\u20A9";
                default: return null;
            }
        }
        public static string Fmt(decimal v, string cur, bool sign = false)
        {
            var s = Symbol(cur); var a = Math.Abs(v).ToString("#,##0.00", CultureInfo.InvariantCulture);
            var neg = v < 0 ? "-" : sign && v > 0 ? "+" : "";
            return s != null ? neg + s + a : neg + a + " " + (cur ?? "").ToUpperInvariant();
        }
        // short form for chart labels: $1.2k, $950
        public static string Short(decimal v, string cur)
        {
            var s = Symbol(cur) ?? ""; var a = Math.Abs(v); var neg = v < 0 ? "-" : "";
            string n = a >= 1000000 ? (a / 1000000m).ToString("0.#", CultureInfo.InvariantCulture) + "M" : a >= 10000 ? (a / 1000m).ToString("0", CultureInfo.InvariantCulture) + "k" : a >= 1000 ? (a / 1000m).ToString("0.#", CultureInfo.InvariantCulture) + "k" : a.ToString("0", CultureInfo.InvariantCulture);
            return neg + s + n + (s == "" ? " " + (cur ?? "") : "");
        }
        // what a person types: "1,234.56", "-12.5", "(30.00)", "12,50" (decimal comma), "$ 9.99"
        public static bool TryParse(string text, bool decimalComma, out decimal v)
        {
            v = 0; var t = (text ?? "").Trim(); if (t.Length == 0) return false;
            bool neg = false;
            if (t.StartsWith("(") && t.EndsWith(")")) { neg = true; t = t.Substring(1, t.Length - 2); }
            if (t.EndsWith("-")) { neg = true; t = t.Substring(0, t.Length - 1); }
            var up = t.ToUpperInvariant();
            if (up.EndsWith(" DR") || up.EndsWith("DR")) { neg = true; t = t.Substring(0, t.Length - 2); } else if (up.EndsWith(" CR") || up.EndsWith("CR")) t = t.Substring(0, t.Length - 2);
            var sb = new System.Text.StringBuilder();
            foreach (var ch in t) { if (char.IsDigit(ch) || ch == '.' || ch == ',' || ch == '-' || ch == '+') sb.Append(ch); }
            var s = sb.ToString(); if (s.Length == 0) return false;
            if (s.StartsWith("-")) { neg = !neg; s = s.Substring(1); } else if (s.StartsWith("+")) s = s.Substring(1);
            if (decimalComma) s = s.Replace(".", "").Replace(",", ".");
            else s = s.Replace(",", "");
            if (!decimal.TryParse(s, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out v)) return false;
            if (neg) v = -v;
            return true;
        }
    }
}
