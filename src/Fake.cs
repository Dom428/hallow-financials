// Hallow Financials - a made-up household for --snap pictures and tests. Every name, merchant and number here is invented (the shop
// names are fictional; the game stores are there so the Gamer view has something to find). Nothing real is ever read.
using System;
using System.Collections.Generic;
using System.Linq;

namespace HallowFinancials
{
    public static class FakeHousehold
    {
        public static FinData Make(DateTime today)
        {
            var d = FinData.NewDefault(); var rnd = new Random(428);
            var first = new DateTime(today.Year, today.Month, 1).AddMonths(-12);
            Func<string, string, decimal, Account> A = (name, type, bal) => { var a = new Account { Name = name, Type = type, Currency = "USD", StartBalance = bal, StartDate = Dates.Str(first.AddDays(-1)), Bank = "Example Bank" }; d.Accounts.Add(a); return a; };
            var chk = A("Everyday Checking", "checking", 2400m); chk.Mask = "4821";
            var sav = A("Rainy Day Savings", "savings", 8000m);
            var card = A("Rewards Card", "credit", -350m); card.Mask = "0093";
            var cash = A("Wallet", "cash", 120m); cash.Bank = "";
            var loan = A("Car loan", "loan", -14200m); loan.Bank = "Example Auto Finance";
            var fund = A("Index fund", "investment", 0m); fund.Bank = "Example Brokerage";
            Action<Account, DateTime, decimal, string> T = (a, day, amt, desc) => { if (day <= today) d.Txns.Add(new Txn { AccountId = a.Id, Date = Dates.Str(day), Amount = amt, Description = desc, FitId = "F" + d.Txns.Count }); };
            Func<double, double, decimal> R = (lo, hi) => Math.Round((decimal)(lo + rnd.NextDouble() * (hi - lo)), 2);
            decimal fundBal = 12000m;
            for (var m = first; m <= today; m = m.AddMonths(1))
            {
                Func<int, DateTime> D = day => new DateTime(m.Year, m.Month, Math.Min(day, DateTime.DaysInMonth(m.Year, m.Month)));
                int mi = (m.Year - first.Year) * 12 + m.Month - first.Month;
                T(chk, D(1), 2150m, "ACME WORKS PAYROLL"); T(chk, D(15), 2150m, "ACME WORKS PAYROLL");
                T(chk, D(1), -1450m, "OAK STREET LETTINGS RENT");
                T(chk, D(2), -300m, "ONLINE TRANSFER TO SAVINGS"); T(sav, D(2), 300m, "ONLINE TRANSFER FROM CHECKING");
                T(chk, D(8), -R(70, 110), "CITY POWER CO BILL");
                T(chk, D(12), -59.99m, "FIBERLINE INTERNET");
                T(chk, D(20), -35m, "PEAK MOBILE BILL");
                T(chk, D(18), -310m, "AUTO LOAN PAYMENT"); T(loan, D(18), 310m, "PAYMENT RECEIVED - THANK YOU");
                T(chk, D(10), -100m, "ATM WITHDRAWAL 0042"); T(cash, D(10), 100m, "ATM CASH FROM CHECKING");
                if (m.Month % 3 == 1) T(chk, D(25), -240m, "SAFEHOLD CAR INSURANCE");
                T(sav, D(28), Math.Round(sav.StartBalance * 0.0004m + 3m, 2), "INTEREST PAID");
                // card spending
                decimal cardSpent = 0; Action<int, decimal, string> C = (day, amt, desc) => { var dt = D(day); if (dt <= today) { T(card, dt, -amt, desc); cardSpent += amt; } };
                for (int w = 0; w < 4; w++) C(3 + w * 7, R(55, 135), "GREEN LEAF MARKET #0421");
                for (int i = 0; i < 9; i++) C(1 + rnd.Next(27), R(4, 12), "SQ *CORNER CAFE 0423");
                if (rnd.Next(3) > 0) C(6 + rnd.Next(20), R(22, 38), "LUNA PIZZA KITCHEN");
                C(5, R(35, 55), "SHELL OIL 57441"); C(19, R(35, 55), "SHELL OIL 57441");
                C(4, 2.75m * 10, "METRO TRANSIT FARES");
                C(5, mi < 7 ? 13.99m : 15.49m, "NETFLIX.COM");
                C(9, 11.99m, "SPOTIFY USA");
                C(14, 16.99m, "MICROSOFT*XBOX GAME PASS");
                C(22, 9.99m, "DISCORD* NITRO MONTHLY");
                if (mi < 6) C(16, 11.99m, "DROPBOX*PLUS");
                if (mi == 4) C(11, 79.99m, "PLAYSTATION NETWORK PS PLUS 12M");
                for (int i = 0; i < 2; i++) if (rnd.Next(4) > 0) C(1 + rnd.Next(27), R(5, 60), "STEAMGAMES.COM 4259522985");
                if (rnd.Next(3) == 0) C(1 + rnd.Next(27), R(10, 40), "EPIC GAMES STORE");
                if (rnd.Next(2) == 0) C(1 + rnd.Next(27), rnd.Next(2) == 0 ? 8.99m : 22.99m, "FORTNITE V-BUCKS");
                if (mi == 9) C(7, 34.50m, "SKINPORT GMBH");
                if (rnd.Next(2) == 0) C(1 + rnd.Next(27), R(12, 45), "RIVERSIDE BOOKS");
                if (rnd.Next(2) == 0) C(1 + rnd.Next(27), R(20, 120), "HOME & HEARTH STORE");
                if (rnd.Next(3) == 0) C(1 + rnd.Next(27), R(8, 30), "CORNER PHARMACY");
                if (rnd.Next(3) == 0) C(1 + rnd.Next(27), R(18, 32), "STARLIGHT CINEMA");
                // the card is paid from checking on the 26th of the next month (both sides: a transfer)
                var payDay = D(26).AddMonths(1);
                if (payDay <= today) { T(chk, payDay, -Math.Round(cardSpent, 2), "REWARDS CARD PAYMENT"); T(card, payDay, Math.Round(cardSpent, 2), "PAYMENT THANK YOU"); }
                // cash spending
                T(cash, D(13), -R(15, 40), "FARMERS MARKET"); T(cash, D(24), -R(5, 20), "FOOD TRUCK");
                // the fund: balance only (a known balance at each month end, no transactions)
                fundBal = Math.Round(fundBal * (1 + (decimal)(rnd.NextDouble() * 0.04 - 0.012)) + 200m, 2);
                var me = D(DateTime.DaysInMonth(m.Year, m.Month)); if (me <= today) Importer.SetCheckpoint(fund, Dates.Str(me), fundBal, "manual");
                if (mi < 12 || today.Day > 1) T(chk, D(3), -200m, "TRANSFER TO EXAMPLE BROKERAGE");
            }
            Categorizer.Apply(d, d.Txns);
            Transfers.Detect(d);
            // a couple of corrections the household made (learned rules)
            Categorizer.Learn(d, Categorizer.MerchantKey("RIVERSIDE BOOKS"), "education");
            Categorizer.Learn(d, Categorizer.MerchantKey("HOME & HEARTH STORE"), "shopping");
            Categorizer.Learn(d, Categorizer.MerchantKey("TRANSFER TO EXAMPLE BROKERAGE"), "transfers");
            Categorizer.Learn(d, Categorizer.MerchantKey("FARMERS MARKET"), "groceries");
            Categorizer.Learn(d, Categorizer.MerchantKey("FOOD TRUCK"), "dining");
            Categorizer.Learn(d, Categorizer.MerchantKey("SAFEHOLD CAR INSURANCE"), "insurance");
            Categorizer.Learn(d, Categorizer.MerchantKey("CITY POWER CO BILL"), "utilities");
            d.Rules.Add(new Rule { Kind = "amount", Min = -5m, Max = -0.01m, Category = "dining", AccountId = cash.Id, Created = DateTime.Now.ToString("s") });
            // bills (reminders only)
            Func<string, decimal?, int, string, string, Bill> B = (name, amt, day, repeat, cat) =>
            {
                var due = new DateTime(today.Year, today.Month, Math.Min(day, DateTime.DaysInMonth(today.Year, today.Month))); if (due < today) due = Bills.Advance(due, repeat);
                var b = new Bill { Name = name, Amount = amt, NextDue = Dates.Str(due), Repeat = repeat, Category = cat, Currency = "USD" }; d.Bills.Add(b); return b;
            };
            B("Rent", 1450m, 1, "monthly", "rent").Merchant = Categorizer.MerchantKey("OAK STREET LETTINGS RENT");
            B("City Power", 90m, 8, "monthly", "utilities").Merchant = Categorizer.MerchantKey("CITY POWER CO BILL");
            B("Fiberline internet", 59.99m, 12, "monthly", "utilities").Merchant = Categorizer.MerchantKey("FIBERLINE INTERNET");
            B("Peak Mobile", 35m, 20, "monthly", "bills").Merchant = Categorizer.MerchantKey("PEAK MOBILE BILL");
            B("Car loan", 310m, 18, "monthly", "transfers").Merchant = Categorizer.MerchantKey("AUTO LOAN PAYMENT");
            var ins = B("Car insurance", 240m, 25, "quarterly", "insurance"); ins.Merchant = Categorizer.MerchantKey("SAFEHOLD CAR INSURANCE");
            var insDue = new DateTime(today.Year, today.Month, 25); while (insDue.Month % 3 != 1 || insDue < today) insDue = insDue.AddMonths(1); ins.NextDue = Dates.Str(insDue);
            // budgets
            var since = Dates.MonthKey(first.AddMonths(6));
            d.Budgets.Add(new Budget { Category = "groceries", Monthly = 450m, Rollover = true, Since = since });
            d.Budgets.Add(new Budget { Category = "dining", Monthly = 140m, Since = since });
            d.Budgets.Add(new Budget { Category = "games", Monthly = 60m, Rollover = true, Since = since });
            d.Budgets.Add(new Budget { Category = "shopping", Monthly = 120m, Since = since });
            d.Budgets.Add(new Budget { Category = "transport", Monthly = 130m, Since = since });
            d.CancelledSubs.Add(Categorizer.MerchantKey("DROPBOX*PLUS"));
            d.Imports.Add(new ImportRecord { When = today.AddDays(-2).ToString("s"), Kind = "ofx", AccountId = card.Id, Added = 41, Duplicates = 3 });
            d.Imports.Add(new ImportRecord { When = today.AddDays(-2).ToString("s"), Kind = "csv", AccountId = chk.Id, Added = 18, Duplicates = 0 });
            d.Mappings.Add(new CsvMapping { Name = "Example Bank checking", Signature = "date|description|amount|balance", Date = 0, Description = 1, Amount = 2, Balance = 3, DateFormat = "MM/dd/yyyy", AccountId = chk.Id });
            return d;
        }
    }
}
