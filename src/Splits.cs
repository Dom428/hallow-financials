// Hallow Financials 1.5 - split transactions: one purchase across several categories (groceries and household at the same shop). The
// parts are kept on the transaction (Txn.Splits) and must add up to its amount exactly. Everything that counts by category - budgets,
// Insights, the charts, the Gamer view, the category filter, the CSV export - sees each part in its own category (Expand); balances,
// duplicates, transfers and the subscription finder see the one transaction the bank sent. Each change keeps what was there before, so
// it can be undone.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace HallowFinancials
{
    public static class Splits
    {
        public const int MaxParts = 20;
        public const string Source = "split";   // Txn.CatSource of a split (and of the part views Expand hands out)

        // each part as a transaction of its own (a view: same id, date, account and description, the part's amount and category); a
        // transaction that isn't split is handed out as it is
        public static IEnumerable<Txn> Parts(Txn t)
        {
            if (!t.IsSplit) { yield return t; yield break; }
            foreach (var p in t.Splits) yield return View(t, p);
        }
        public static IEnumerable<Txn> Expand(IEnumerable<Txn> txns) { return txns.SelectMany(Parts); }
        static Txn View(Txn t, SplitPart p)
        {
            return new Txn { Id = t.Id, AccountId = t.AccountId, Date = t.Date, Amount = p.Amount, Description = t.Description, Memo = t.Memo, FitId = t.FitId, Category = p.Category ?? "",
                CatSource = Source, TransferId = null, ImportId = t.ImportId, Note = string.IsNullOrEmpty(p.Note) ? t.Note : p.Note };
        }
        public static bool IsPartView(Txn t) { return t.CatSource == Source && !t.IsSplit; }

        public static bool InCategory(Txn t, string cat) { return t.IsSplit ? t.Splits.Any(p => (p.Category ?? "") == cat) : (t.Category ?? "") == cat; }
        // how much of a transaction is in a category (all of it, none of it, or its parts there)
        public static decimal AmountIn(Txn t, string cat) { return t.IsSplit ? t.Splits.Where(p => (p.Category ?? "") == cat).Sum(p => p.Amount) : (t.Category ?? "") == cat ? t.Amount : 0; }
        // what the transaction's Category shows for a split: the biggest part's (older versions and older phones show that one)
        public static string Biggest(List<SplitPart> parts) { var b = parts.OrderByDescending(p => Math.Abs(p.Amount)).FirstOrDefault(); return b == null ? "" : b.Category ?? ""; }

        // ---- the editor: amounts are typed as how much of the transaction goes to each part (a positive number, whichever way the money
        // went); a minus means that part goes the other way (a return inside a purchase). Empty = not filled in yet.
        public static decimal Signed(decimal total, decimal typed) { return total < 0 ? -typed : typed; }
        public static decimal Typed(decimal total, decimal signedPart) { return total < 0 ? -signedPart : signedPart; }
        // what's still to be put in a part, as the editor shows it (0 = it adds up; negative = the parts are more than the transaction)
        public static decimal Remainder(decimal total, IEnumerable<string> typed)
        {
            decimal sum = 0, v; foreach (var s in typed) if (Money.TryParse(s, false, out v)) sum += Math.Round(v, 2);
            return Math.Abs(total) - sum;
        }
        // rows of { category id, typed amount, note } -> the parts, or null and why not
        public static List<SplitPart> FromTyped(decimal total, IList<string[]> rows, out string error)
        {
            error = null; var parts = new List<SplitPart>();
            foreach (var r in rows)
            {
                var text = (r[1] ?? "").Trim(); var note = r.Length > 2 ? (r[2] ?? "").Trim() : "";
                if (text.Length == 0 && note.Length == 0 && string.IsNullOrEmpty(r[0])) continue;   // an empty row is left out
                decimal v;
                if (!Money.TryParse(text, false, out v)) { error = "Type an amount for each part."; return null; }
                v = Math.Round(v, 2);
                if (v == 0) { error = "A part can't be zero - remove it instead."; return null; }
                parts.Add(new SplitPart { Category = r[0] ?? "", Amount = Signed(total, v), Note = note.Length > 200 ? note.Substring(0, 200) : note });
            }
            error = Check(total, parts);
            return error == null ? parts : null;
        }
        // null = fine
        public static string Check(decimal total, List<SplitPart> parts)
        {
            if (parts == null || parts.Count < 2) return "A split needs at least two parts.";
            if (parts.Count > MaxParts) return "At most " + MaxParts + " parts.";
            if (parts.Any(p => p.Amount == 0)) return "A part can't be zero - remove it instead.";
            if (parts.Any(p => decimal.Round(p.Amount, 2) != p.Amount)) return "Amounts have at most two decimals.";
            var left = total - parts.Sum(p => p.Amount);
            if (left != 0) return left * Math.Sign(total == 0 ? 1 : total) > 0 ? Money.Fmt(Math.Abs(left), null).Trim() + " still to put in a part." : "The parts are " + Money.Fmt(Math.Abs(left), null).Trim() + " more than the transaction.";
            return null;
        }

        // ---- changes, each with what it takes to undo it
        public class Undo
        {
            public Txn Txn; public List<SplitPart> Splits; public string Category = "", CatSource = ""; public string What;
        }
        static Undo Snapshot(Txn t, string what) { return new Undo { Txn = t, Splits = Copy(t.Splits), Category = t.Category, CatSource = t.CatSource, What = what }; }
        static List<SplitPart> Copy(List<SplitPart> l) { return l == null ? null : l.Select(p => new SplitPart { Category = p.Category ?? "", Amount = p.Amount, Note = p.Note ?? "" }).ToList(); }
        // throws InvalidOperationException with the reason when it can't be split like that
        public static Undo Set(FinData d, Txn t, List<SplitPart> parts)
        {
            if (t.TransferId != null) throw new InvalidOperationException("A transfer between your own accounts can't be split - pick another category for it first.");
            var e = Check(t.Amount, parts); if (e != null) throw new InvalidOperationException(e);
            var u = Snapshot(t, "split");
            t.Splits = Copy(parts); t.Category = Biggest(t.Splits); t.CatSource = Source;
            return u;
        }
        // back to one category (the biggest part's unless you pick one)
        public static Undo Clear(Txn t, string category = null)
        {
            var u = Snapshot(t, "unsplit");
            var cat = category ?? (t.IsSplit ? Biggest(t.Splits) : t.Category);
            t.Splits = null; t.Category = cat ?? ""; t.CatSource = (cat ?? "") == "" ? "" : "manual";
            return u;
        }
        // false when the transaction has gone since (its import was undone, say)
        public static bool Restore(FinData d, Undo u)
        {
            if (u == null || u.Txn == null || !d.Txns.Contains(u.Txn)) return false;
            u.Txn.Splits = Copy(u.Splits); u.Txn.Category = u.Category ?? ""; u.Txn.CatSource = u.CatSource ?? "";
            return true;
        }

        // ---- import: category names from a file (the CSV export writes names) -> ids; unknown names stay uncategorised
        public static string CategoryId(FinData d, string nameOrId)
        {
            var s = (nameOrId ?? "").Trim(); if (s.Length == 0) return "";
            var c = d.Categories.FirstOrDefault(x => string.Equals(x.Name, s, StringComparison.OrdinalIgnoreCase)) ?? d.Categories.FirstOrDefault(x => string.Equals(x.Id, s, StringComparison.OrdinalIgnoreCase));
            return c == null ? "" : c.Id;
        }
        public static string Describe(FinData d, Txn t)
        {
            if (!t.IsSplit) return d.CatName(t.Category);
            var a = d.AccountById(t.AccountId); var cur = a == null ? d.HomeCurrency : a.Currency;
            return string.Join(", ", t.Splits.Select(p => d.CatName(p.Category) + " " + Money.Fmt(Splits.Typed(t.Amount, p.Amount), cur)));
        }
    }
}
