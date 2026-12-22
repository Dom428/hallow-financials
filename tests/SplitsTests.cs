// Hallow Financials 1.5 unit tests - split transactions and twice-a-month pay / bills with the weekend rule. Made-up data only; the
// vault round trip happens in the temporary test folder (HALLOW_FIN_TESTDIR), like the other tests.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace HallowFinancials.Tests
{
    public static partial class Run
    {
        static SplitPart P(string cat, decimal amt, string note = "") { return new SplitPart { Category = cat, Amount = amt, Note = note }; }

        // ================= 1.5: split transactions
        static void SplitTests()
        {
            var d = FinData.NewDefault(); var chk = new Account { Name = "Chk", StartBalance = 1000m, StartDate = "2026-01-01" }; d.Accounts.Add(chk);
            var other = new Account { Name = "Sav", Type = "savings", StartDate = "2026-01-01" }; d.Accounts.Add(other);
            var g = T(d, chk, "2026-03-10", -100m, "GREEN LEAF MARKET #0421"); Categorizer.Apply(d, d.Txns);
            Check("a grocery run starts in one category", g.Category == "groceries" && !g.IsSplit);
            var u = Splits.Set(d, g, new List<SplitPart> { P("groceries", -60m), P("shopping", -25m, "Kitchen towels"), P("health", -15m, "Vitamins") });
            Check("split into three: the biggest part's category shows, rules leave it alone", g.IsSplit && g.Category == "groceries" && g.CatSource == "split");
            var by = Spending.ByCategory(d, "2026-03");
            Check("spending by category counts each part in its own category", by["groceries"] == 60m && by["shopping"] == 25m && by["health"] == 15m && Spending.Total(d, "2026-03") == 100m);
            Check("a budget counts only its category's part", Budgets.Spent(d, "groceries", "2026-03") == 60m && Budgets.For(d, new Budget { Category = "shopping", Monthly = 50m, Since = "2026-03" }, "2026-03").Left == 25m);
            Check("month vs last month and top merchants see the parts (the merchant's total stays 100)", Spending.MonthVsLast(d, "2026-03").Any(x => x.Category == "health" && x.This == 15m) && Spending.Top(d, new DateTime(2026, 3, 1), new DateTime(2026, 3, 31), 5)[0].Spent == 100m);
            Check("the balance sees the one transaction the bank sent", Balances.At(d, chk, new DateTime(2026, 3, 31)) == 900m);
            Check("the category filter finds a split by any part; AmountIn gives that part", Splits.InCategory(g, "health") && !Splits.InCategory(g, "dining") && Splits.AmountIn(g, "shopping") == -25m);
            Check("Categorizer.Apply and learning never undo a split", Categorizer.Apply(d, d.Txns) == 0 && Categorizer.Learn(d, Categorizer.MerchantKey(g.Description), "dining") == 0 && g.IsSplit && g.Splits[0].Category == "groceries");
            // the editor: typed amounts (how much of the transaction goes to each part) and what's left
            string err;
            Check("what's left while typing: 100 - 60 - 25.50 = 14.50", Splits.Remainder(-100m, new[] { "60", "25.50", "" }) == 14.50m && Splits.Remainder(-100m, new[] { "60", "50" }) == -10m && Splits.Remainder(-100m, new[] { "100" }) == 0m);
            Check("the editor refuses parts that don't add up, and says how much is left", Splits.FromTyped(-100m, new[] { new[] { "groceries", "60", "" }, new[] { "shopping", "25.50", "" } }, out err) == null && err == "14.50 still to put in a part.", err);
            Check("... or how much too much", Splits.FromTyped(-100m, new[] { new[] { "groceries", "60", "" }, new[] { "shopping", "50", "" } }, out err) == null && err.Contains("10.00 more than"), err);
            var typed = Splits.FromTyped(-100m, new[] { new[] { "groceries", "60", "" }, new[] { "shopping", "40", "towels" }, new[] { "", "", "" } }, out err);
            Check("typed amounts become parts signed like the purchase (an empty row is left out)", typed != null && typed.Count == 2 && typed[0].Amount == -60m && typed[1].Amount == -40m && typed[1].Note == "towels", err);
            Check("a refund-style part (typed with a minus) goes the other way", Splits.FromTyped(-100m, new[] { new[] { "groceries", "110", "" }, new[] { "shopping", "-10", "returned" } }, out err) != null);
            Check("one part, a zero part, more than 20 parts and a part with no amount are refused",
                Splits.Check(-100m, new List<SplitPart> { P("groceries", -100m) }) != null && Splits.Check(-100m, new List<SplitPart> { P("groceries", -100m), P("shopping", 0m) }) != null
                && Splits.Check(-21m, Enumerable.Range(0, 21).Select(i => P("other", -1m)).ToList()) != null && Splits.FromTyped(-100m, new[] { new[] { "groceries", "abc", "" }, new[] { "shopping", "100", "" } }, out err) == null);
            var t1 = T(d, chk, "2026-03-12", -300m, "ONLINE TRANSFER TO SAVINGS"); var t2 = T(d, other, "2026-03-12", 300m, "ONLINE TRANSFER FROM CHECKING");
            Transfers.Detect(d);
            Check("a transfer between your accounts can't be split", t1.TransferId != null && Throws(() => Splits.Set(d, t1, new List<SplitPart> { P("other", -200m), P("shopping", -100m) })));
            Check("a split is never paired as a transfer", g.TransferId == null);
            // undo
            Check("undo puts it back as it was (one category)", Splits.Restore(d, u) && !g.IsSplit && g.Category == "groceries" && g.CatSource == "rule" && Spending.ByCategory(d, "2026-03")["groceries"] == 100m);
            Splits.Set(d, g, new List<SplitPart> { P("groceries", -70m), P("health", -30m) });
            var u2 = Splits.Set(d, g, new List<SplitPart> { P("groceries", -50m), P("health", -50m, "Prescription") });
            Check("undoing an edit brings back the parts before it", Splits.Restore(d, u2) && g.Splits.Count == 2 && g.Splits[0].Amount == -70m);
            var u3 = Splits.Clear(g);
            Check("Remove split: back to the biggest part's category, by hand", !g.IsSplit && g.Category == "groceries" && g.CatSource == "manual");
            Check("... and that can be undone too", Splits.Restore(d, u3) && g.IsSplit && g.Splits[1].Category == "health");
            var g2 = T(d, chk, "2026-03-14", -40m, "CORNER SHOP"); Splits.Set(d, g2, new List<SplitPart> { P("groceries", -30m), P("dining", -10m) });
            Categorizer.SetCategory(d, g2, "other"); Check("SetCategory on a split = one category", !g2.IsSplit && g2.Category == "other");
            var gone = T(d, chk, "2026-03-15", -10m, "GONE"); var ug = Splits.Set(d, gone, new List<SplitPart> { P("groceries", -5m), P("dining", -5m) }); d.Txns.Remove(gone);
            Check("undo after the transaction is gone does nothing", !Splits.Restore(d, ug));
            // the Gamer view: a part counts when its own category is a gaming one
            var gm = T(d, chk, "2026-03-16", -50m, "MEGAMART SUPERSTORE"); Splits.Set(d, gm, new List<SplitPart> { P("games", -20m), P("groceries", -30m) });
            var st = T(d, chk, "2026-03-17", -60m, "STEAMGAMES.COM 4259522985"); Splits.Set(d, st, new List<SplitPart> { P("games", -40m), P("gifts", -20m, "for a friend") });
            var rows = Gamer.Rows(d);
            Check("Gamer view: only the gaming parts of splits (a store's game part, Steam without its gift part)", Gamer.ByMonth(rows)["2026-03"] == 60m && rows.Any(r => r.Hit.Platform == "Steam" && r.Txn.Amount == -40m), Gamer.ByMonth(rows)["2026-03"].ToString());
            // income parts: pay with an expense refund inside it
            var pay = T(d, chk, "2026-03-20", 1200m, "ACME WORKS PAYROLL"); Splits.Set(d, pay, new List<SplitPart> { P("income", 1150m), P("health", 50m, "expenses back") });
            Check("a split deposit: its income part is income, its refund part nets against spending", Spending.IncomeTotal(d, "2026-03") == 1150m && Spending.ByCategory(d, "2026-03")["health"] == -20m, Spending.ByCategory(d, "2026-03")["health"].ToString());

            // ---- export and import round trip
            var csv = Export.Csv(d);
            var lines = csv.Split(new[] { "\r\n" }, StringSplitOptions.RemoveEmptyEntries);
            Check("CSV export: a Split column; a split is one line per part sharing the transaction's id", lines[0].EndsWith(",Note,Split") && lines.Count(l => l.EndsWith("," + g.Id)) == 2 && lines.Any(l => l.Contains(",-70.00,USD,Groceries,") && l.EndsWith(g.Id)) && lines.Any(l => l.Contains(",-30.00,USD,Health,")));
            Check("CSV export: a transaction that isn't split leaves the Split column empty", lines.Any(l => l.Contains("ONLINE TRANSFER TO SAVINGS") && l.EndsWith(",yes,,")));
            var rows2 = Csv.Parse(csv, ','); var m = Csv.Guess(rows2, ',');
            Check("importing the export: the category and Split columns are found", m.Category == 6 && m.Split == 9 && m.Amount == 4 && m.Date == 0 && m.Description == 2, m.Category + "/" + m.Split + "/" + m.Amount + "/" + m.Description);
            var inc = Csv.Read(rows2, m);
            var ing = inc.Where(x => x.Description == g.Description).ToList();
            Check("lines with the same Split id come in as one transaction with its parts", ing.Count == 1 && ing[0].Amount == -100m && ing[0].Parts.Count == 2 && inc.Count == d.Txns.Count);
            var d2 = FinData.NewDefault(); var na = new Account { Name = "Imported" }; d2.Accounts.Add(na);
            Importer.Commit(d2, na.Id, inc, "csv", null, null);
            var back = d2.Txns.First(x => x.Description == g.Description);
            Check("... and is a split again after the import (categories by name)", back.IsSplit && back.Splits.Count == 2 && back.Splits[0].Category == "groceries" && back.Splits[1].Category == "health" && back.Splits[0].Amount == -70m && back.Amount == -100m);
            Check("... with the same numbers by category as before", Spending.ByCategory(d2, "2026-03")["health"] == Spending.ByCategory(d, "2026-03")["health"] && Spending.ByCategory(d2, "2026-03")["games"] == Spending.ByCategory(d, "2026-03")["games"]);
            Check("a category from the file is used when nothing else sorts it", d2.Txns.First(x => x.Description == "CORNER SHOP").Category == "other");
            var undone = Importer.Undo(d2, d2.Imports[0].Id); Check("undoing that import removes the split with it", undone == inc.Count && d2.Txns.Count == 0);
            var old = "Date,Account,Description,Memo,Amount,Currency,Category,Transfer,Note\r\n2026-03-10,Chk,GREEN LEAF MARKET,,-100.00,USD,Groceries,,\r\n2026-03-11,Chk,CORNER CAFE,,-5.00,USD,Dining,,\r\n";
            var orows = Csv.Parse(old, ','); var om = Csv.Guess(orows, ','); var oin = Csv.Read(orows, om);
            Check("an export from an older version (no Split column) still loads, a line each", om.Split == null && oin.Count == 2 && oin.All(x => x.Parts == null) && oin[0].Category == "Groceries");
            var bank = "Date,Description,Amount\r\n03/02/2026,GREEN LEAF,-42.17\r\n";
            var bm = Csv.Guess(Csv.Parse(bank, ','), ',');
            Check("a bank's file without those columns is mapped as before", bm.Category == null && bm.Split == null && Csv.Read(Csv.Parse(bank, ','), bm)[0].Amount == -42.17m);
            // ---- the vault keeps splits (and older vaults without them open as before)
            var dir = Path.Combine(TestDir, "splits"); Directory.CreateDirectory(dir); var path = Path.Combine(dir, "vault.hfvault");
            byte[] sk; var v = Vault.Create(path, A("split test password"), out sk); v.Data = d; v.Save();
            var v2 = Vault.Open(path, A("split test password"));
            var g3 = v2.Data.Txns.First(x => x.Id == g.Id);
            Check("the encrypted vault keeps a split's parts and notes", g3.IsSplit && g3.Splits.Count == 2 && g3.Splits[1].Amount == -30m && v2.Data.Txns.First(x => x.Id == st.Id).Splits[1].Note == "for a friend");
            Check("a transaction that isn't split has no parts after a round trip (nothing extra written)", v2.Data.Txns.First(x => x.Id == t1.Id).Splits == null);
            var bk = Path.Combine(dir, "backup.hfbackup"); Vault.WriteExport(bk, A("backup pw 1"), d);
            Check("the encrypted backup keeps splits", Vault.ReadExport(bk, A("backup pw 1")).Txns.First(x => x.Id == g.Id).Splits.Count == 2);
            Check("Clone (the background backup copy) keeps splits", d.Clone().Txns.First(x => x.Id == g.Id).IsSplit);
            var json = "{\"Accounts\":[],\"Txns\":[{\"Id\":\"a1\",\"AccountId\":\"x\",\"Date\":\"2026-01-01\",\"Amount\":-5,\"Category\":\"dining\"}],\"Format\":1}";
            var ser = new System.Runtime.Serialization.Json.DataContractJsonSerializer(typeof(FinData)); FinData od;
            using (var ms = new MemoryStream(System.Text.Encoding.UTF8.GetBytes(json))) od = (FinData)ser.ReadObject(ms); od.Fix();
            Check("an older vault's transactions (no Splits) read as not split; no scheduled pay", od.Txns[0].Splits == null && !od.Txns[0].IsSplit && od.Incomes.Count == 0 && od.Txns[0].Category == "dining");
            using (var ms = new MemoryStream()) { ser.WriteObject(ms, new FinData { Txns = new List<Txn> { new Txn { Id = "b1" } } }); var s = System.Text.Encoding.UTF8.GetString(ms.ToArray()); Check("a transaction that isn't split writes no Splits member", !s.Contains("Splits")); }
            // ---- the phone copy: one entry per part, linked by "sp"
            var pl = J(PhoneCopy.Json(PhoneCopy.Payload(d, new DateTime(2026, 3, 31), new DateTime(2026, 3, 31, 9, 0, 0))));
            var tx = L(pl["txns"]); var parts = tx.Where(x => x.ContainsKey("sp") && (string)x["sp"] == g.Id).ToList();
            Check("phone copy: a split is an entry per part sharing \"sp\", the first keeps the id", parts.Count == 2 && (string)parts[0]["id"] == g.Id && (string)parts[1]["id"] == g.Id + "~2" && Convert.ToInt32(parts[0]["spn"]) == 2 && Convert.ToDecimal(parts[0]["spt"]) == -100m);
            Check("phone copy: each part has its own category and counts as spending", parts.All(x => (bool)x["s"]) && parts.Any(x => (string)x["cat"] == "health" && Convert.ToDecimal(x["amt"]) == -30m));
            Check("phone copy: the income part of a split deposit is income", tx.Any(x => x.ContainsKey("sp") && (string)x["sp"] == pay.Id && (string)x["cat"] == "income" && (bool)x["in"]));
            Check("phone copy: by category the entries add up the PC's way", tx.Where(x => (bool)x["s"] && ((string)x["d"]).StartsWith("2026-03") && (string)x["cat"] == "health").Sum(x => -Convert.ToDecimal(x["amt"])) == Spending.ByCategory(d, "2026-03")["health"]);
            Check("phone copy: a transaction that isn't split has no \"sp\"", tx.Any(x => (string)x["id"] == t1.Id && !x.ContainsKey("sp")));
        }

        // ================= 1.5: twice a month, the weekend rule
        static void TwiceTests()
        {
            Func<int, int, int, DateTime> D = (y, mo, da) => new DateTime(y, mo, da);
            Check("weekend rule: Sat 1 Aug 2026 -> Fri 31 Jul (before) / Mon 3 Aug (after) / kept", WorkDays.Adjust(D(2026, 8, 1), "before", false) == D(2026, 7, 31) && WorkDays.Adjust(D(2026, 8, 1), "after", false) == D(2026, 8, 3) && WorkDays.Adjust(D(2026, 8, 1), "", false) == D(2026, 8, 1) && WorkDays.Adjust(D(2026, 8, 1), null, true) == D(2026, 8, 1));
            Check("a working day isn't moved", WorkDays.Adjust(D(2026, 7, 15), "before", true) == D(2026, 7, 15));
            Check("US bank holidays: Thanksgiving, MLK Day, Labor Day, Juneteenth, Christmas", WorkDays.IsUsBankHoliday(D(2026, 11, 26)) && WorkDays.IsUsBankHoliday(D(2026, 1, 19)) && WorkDays.IsUsBankHoliday(D(2026, 9, 7)) && WorkDays.IsUsBankHoliday(D(2026, 6, 19)) && WorkDays.IsUsBankHoliday(D(2026, 12, 25)));
            Check("a Sunday holiday is kept the Monday after (5 Jul 2027); a Saturday one isn't moved to the Friday (3 Jul 2026)", WorkDays.IsUsBankHoliday(D(2027, 7, 5)) && !WorkDays.IsUsBankHoliday(D(2026, 7, 3)) && !WorkDays.IsUsBankHoliday(D(2026, 7, 6)));
            Check("an ordinary day isn't a holiday", !WorkDays.IsUsBankHoliday(D(2026, 3, 10)) && !WorkDays.IsUsBankHoliday(D(2026, 11, 27)));
            Check("New Year's Day on a Friday (2027) moves pay to Thursday 31 Dec with holidays, not without", WorkDays.Adjust(D(2027, 1, 1), "before", true) == D(2026, 12, 31) && WorkDays.Adjust(D(2027, 1, 1), "before", false) == D(2027, 1, 1));
            Check("Memorial Day 2026 (Mon 25 May) with 'after' -> Tue 26 May", WorkDays.Adjust(D(2026, 5, 25), "after", true) == D(2026, 5, 26));
            Check("labels: the 1st and the 15th; the 15th and the last day", TwiceMonthly.Label(new[] { 1, 15 }) == "twice a month (the 1st and the 15th)" && TwiceMonthly.Label(new[] { 15, 31 }) == "twice a month (the 15th and the last day)" && TwiceMonthly.Ordinal(22) == "22nd" && TwiceMonthly.Ordinal(13) == "13th");
            Check("the last day: 28 Feb 2027, 30 Apr, 31 May", TwiceMonthly.After(new[] { 15, 31 }, D(2027, 2, 15)) == D(2027, 2, 28) && TwiceMonthly.After(new[] { 15, 31 }, D(2026, 4, 15)) == D(2026, 4, 30) && TwiceMonthly.After(new[] { 15, 31 }, D(2026, 5, 20)) == D(2026, 5, 31));
            Check("two days that are both past February's end are one date there", TwiceMonthly.Plain(new[] { 29, 31 }, D(2027, 2, 1)).TakeWhile(x => x.Month == 2).Count() == 1);
            Check("a day can't be picked twice", !TwiceMonthly.Valid(new[] { 15, 15 }) && !TwiceMonthly.Valid(new[] { 0, 15 }) && TwiceMonthly.Valid(new[] { 15, 31 }));
            // bills / pay on a schedule
            var b = new Bill { Name = "Pay", Amount = 2150m, NextDue = "2026-06-15", Repeat = "monthly", Days = new[] { 15, 31 }, Weekend = "before", Holidays = true };
            var occ = Bills.Occurrences(b, D(2026, 6, 1), D(2026, 8, 31)).ToList();
            Check("the 15th and the last day, Friday before a weekend: 15 Jun, 30 Jun, 15 Jul, 31 Jul, 14 Aug, 31 Aug", occ.SequenceEqual(new[] { D(2026, 6, 15), D(2026, 6, 30), D(2026, 7, 15), D(2026, 7, 31), D(2026, 8, 14), D(2026, 8, 31) }), string.Join(" ", occ.Select(Dates.Str)));
            b.Weekend = "after"; Check("... or the Monday after: 17 Aug", Bills.Occurrences(b, D(2026, 8, 1), D(2026, 8, 20)).Single() == D(2026, 8, 17));
            b.Weekend = null; Check("... or kept: Sat 15 Aug", Bills.Occurrences(b, D(2026, 8, 1), D(2026, 8, 20)).Single() == D(2026, 8, 15));
            var p = new Bill { Name = "Pay", NextDue = "2026-10-15", Repeat = "monthly", Days = new[] { 1, 15 }, Weekend = "before", Holidays = true };
            Check("Sun 1 Nov and Sun 15 Nov 2026 -> Fri 30 Oct and Fri 13 Nov; New Year's Day 2027 -> Thu 31 Dec", Bills.Occurrences(p, D(2026, 10, 16), D(2027, 1, 10)).SequenceEqual(new[] { D(2026, 10, 30), D(2026, 11, 13), D(2026, 12, 1), D(2026, 12, 15), D(2026, 12, 31) }), string.Join(" ", Bills.Occurrences(p, D(2026, 10, 16), D(2027, 1, 10)).Select(Dates.Str)));
            var fd = FinData.NewDefault(); fd.Incomes.Add(p); p.Income = true;
            Bills.Roll(fd, D(2026, 10, 30));
            Check("rolling forward keeps the plain date (1 Nov) while the moved one (Fri 30 Oct) is still ahead", p.NextDue == "2026-11-01" && Bills.Next(p, D(2026, 10, 30)) == D(2026, 10, 30));
            Bills.Roll(fd, D(2026, 10, 31)); Check("... then moves on to the 15th", p.NextDue == "2026-11-15");
            Check("an unknown repeat never loops (shows once)", Bills.Occurrences(new Bill { NextDue = "2026-06-20", Repeat = "fortnightly" }, D(2026, 6, 1), D(2027, 6, 1)).Count() == 1);
            Check("a monthly bill with the weekend rule moves too (Sat 1 Aug -> Fri 31 Jul)", Bills.Occurrences(new Bill { NextDue = "2026-07-01", Repeat = "monthly", Weekend = "before" }, D(2026, 7, 2), D(2026, 8, 5)).Single() == D(2026, 7, 31));
            var ser = new System.Runtime.Serialization.Json.DataContractJsonSerializer(typeof(Bill));
            using (var ms = new MemoryStream()) { ser.WriteObject(ms, b); var s = System.Text.Encoding.UTF8.GetString(ms.ToArray()); Check("stored as \"monthly\" plus Days (older versions and phones see it monthly, never looping)", s.Contains("\"Repeat\":\"monthly\"") && s.Contains("\"Days\":[15,31]") && !s.Contains("Income")); }
            Check("labels in the Bills list", Bills.RepeatLabel(b) == "twice a month (the 15th and the last day)" && Bills.RuleLabel(p) == "the working day before if it's a weekend or bank holiday" && Bills.RepeatLabel(new Bill { Repeat = "quarterly" }) == "every 3 months");
            // finding pay that comes twice a month (weekends moved to the Friday before) - not "every 2 weeks"
            var d = FinData.NewDefault(); var chk = new Account { Name = "Chk", StartBalance = 500m, StartDate = "2025-12-31" }; d.Accounts.Add(chk);
            foreach (var x in TwiceMonthly.Plain(new[] { 1, 15 }, D(2026, 1, 1)).TakeWhile(x => x <= D(2026, 10, 15))) T(d, chk, Dates.Str(WorkDays.Adjust(x, "before", false)), 2150m, "ACME WORKS PAYROLL").Category = "income";
            var weekly = D(2026, 1, 2); for (int i = 0; i < 20; i++) T(d, chk, Dates.Str(weekly.AddDays(14 * i)), 900m, "SIDE GIG PAYOUT").Category = "income";
            var found = Recurring.Find(d, D(2026, 10, 20), true).ToDictionary(x => x.Key);
            var acme = found["acme works"];
            Check("pay on the 1st and 15th (Friday before a weekend) is found twice a month", acme.Semi && acme.Every == "twice a month" && acme.Days.SequenceEqual(new[] { 1, 15 }) && acme.Weekend == "before" && acme.IntervalDays == Recurring.Semi, acme.Every + " " + (acme.Days == null ? "-" : string.Join(",", acme.Days)) + " " + acme.Weekend);
            Check("... next on Fri 30 Oct (1 Nov is a Sunday), 24 a year", acme.Next == D(2026, 10, 30) && acme.Yearly == 2150m * 24, Dates.Str(acme.Next));
            Check("every 2 weeks stays every 2 weeks", found.ContainsKey("side gig") && found["side gig"].Every == "every 2 weeks" && !found["side gig"].Semi);
            d.ForecastEveryday = false;
            var f = Forecast.Run(d, D(2026, 10, 20), 30);
            Check("forecast: found pay on Fri 30 Oct and Fri 13 Nov (not drifting by 14 days)", f.Events.Where(e => e.Name == acme.Name).Select(e => e.Day).SequenceEqual(new[] { D(2026, 10, 30), D(2026, 11, 13) }), string.Join(" ", f.Events.Where(e => e.Name == acme.Name).Select(e => Dates.Str(e.Day))));
            // a schedule of your own wins over the found one (counted once)
            var sched = new Bill { Name = "Acme pay", Amount = 2200m, NextDue = "2026-11-01", Repeat = "monthly", Days = new[] { 1, 15 }, Weekend = "before", Merchant = "acme works", Category = "income", Income = true };
            d.Incomes.Add(sched);
            var f2 = Forecast.Run(d, D(2026, 10, 20), 30);
            Check("forecast: scheduled pay is used, the found pay from the same payer isn't added again", f2.Events.Count(e => e.Kind == "pay" && e.Amount == 2200m) == 2 && !f2.Events.Any(e => e.Name == acme.Name && e.Kind == "income") && f2.Daily[29] == f2.Start + 4400m + f2.Events.Where(e => e.Kind == "income").Sum(e => e.Amount));
            sched.Paused = true; Check("paused pay is left out", !Forecast.Run(d, D(2026, 10, 20), 30).Events.Any(e => e.Kind == "pay"));
            sched.Paused = false;
            Check("pay isn't a bill reminder (the locked schedule has bills only)", Bills.Schedule(d, D(2026, 10, 20)).Count == 0 && Bills.DueSoon(d, D(2026, 10, 20), 30).Count == 0);
            Check("the calendar / upcoming list gets bills and pay together", Bills.All(d).Contains(sched));
            // the phone copy
            d.Bills.Add(new Bill { Name = "Rent", Amount = 1000m, NextDue = "2026-11-01", Repeat = "monthly", Weekend = "after" });
            var pl = J(PhoneCopy.Json(PhoneCopy.Payload(d, D(2026, 10, 20), D(2026, 10, 20).AddHours(9))));
            var inc = L(pl["income"]); var bl = L(pl["bills"]);
            Check("phone copy: scheduled pay in \"income\" (not in \"bills\"), with its two days and the dates as moved", inc.Count == 1 && (string)inc[0]["repeat"] == "monthly" && ((System.Collections.ArrayList)inc[0]["twice"]).Cast<int>().SequenceEqual(new[] { 1, 15 }) && ((System.Collections.ArrayList)inc[0]["dates"]).Cast<string>().First() == "2026-10-30" && bl.Count == 1);
            Check("phone copy: a bill with the weekend rule has its moved dates (Sun 1 Nov -> Mon 2 Nov)", (string)bl[0]["weekend"] == "after" && ((System.Collections.ArrayList)bl[0]["dates"]).Cast<string>().First() == "2026-11-02" && (string)bl[0]["due"] == "2026-11-01");
            var subs = L(pl["subs"]);
            Check("phone copy: found pay isn't a subscription; the household's subscriptions keep \"days\"", !subs.Any(x => (string)x["name"] == acme.Name));
            // the made-up household (what --snap shows): its pay on the 1st and 15th is found twice a month
            var hh = FakeHousehold.Make(new DateTime(2026, 11, 21));
            var hp = Recurring.Find(hh, new DateTime(2026, 11, 21), true).FirstOrDefault(x => x.Key == "acme works");
            Check("made-up household: Acme Works pay is twice a month (the 1st and 15th)", hp != null && hp.Semi && hp.Days.SequenceEqual(new[] { 1, 15 }) && hp.Next == new DateTime(2026, 12, 1), hp == null ? "not found" : hp.Every);
        }
    }
}
