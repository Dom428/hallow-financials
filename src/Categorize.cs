// Hallow Financials - categories, rules, learning from your corrections, merchant names, and transfers between your own accounts.
// Rules run in order: your own and learned rules first, then the starting ones. A transaction you set by hand is never changed by a
// rule again. Transfers between your own accounts are found in pairs (one side out, the other in, same amount, within a few days)
// and are kept out of spending and income.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace HallowFinancials
{
    public static class Categorizer
    {
        public static List<Category> DefaultCategories()
        {
            Func<string, string, string, string, bool, Category> C = (id, name, kind, icon, gaming) => new Category { Id = id, Name = name, Kind = kind, Icon = icon, Gaming = gaming };
            return new List<Category> {
                C("groceries", "Groceries", "spend", "basket-shopping", false), C("dining", "Dining", "spend", "utensils", false),
                C("bills", "Bills", "spend", "receipt", false), C("rent", "Rent/Mortgage", "spend", "house", false),
                C("transport", "Transport", "spend", "car", false), C("shopping", "Shopping", "spend", "bag-shopping", false),
                C("subscriptions", "Subscriptions", "spend", "repeat", false), C("games", "Games", "spend", "gamepad", true),
                C("entertainment", "Entertainment", "spend", "film", false), C("health", "Health", "spend", "heart-pulse", false),
                C("utilities", "Utilities", "spend", "bolt", false), C("insurance", "Insurance", "spend", "shield-halved", false),
                C("education", "Education", "spend", "graduation-cap", false), C("travel", "Travel", "spend", "plane", false),
                C("gifts", "Gifts & donations", "spend", "gift", false), C("fees", "Fees & interest", "spend", "percent", false),
                C("cash", "Cash withdrawals", "spend", "money-bill", false), C("other", "Other", "spend", "tag", false),
                C("income", "Income", "income", "arrow-trend-up", false), C("transfers", "Transfers", "transfer", "right-left", false) };
        }

        // the starting rules: common merchants by name. Yours (and learned ones) always win over these.
        public static List<Rule> DefaultRules()
        {
            var map = new Dictionary<string, string> {
                { "groceries", "grocery|supermarket|market|aldi|lidl|kroger|safeway|whole foods|trader joe|tesco|sainsbury|walmart grocery|costco|food lion|publix|wegmans" },
                { "dining", "restaurant|cafe|coffee|starbucks|mcdonald|burger|pizza|taco|subway|doordash|uber eats|ubereats|grubhub|deliveroo|just eat|kfc|chipotle|bakery|diner|bar & grill" },
                { "transport", "uber|lyft|taxi|shell|exxon|chevron|bp |fuel|gas station|parking|transit|metro|railway|train|toll|bus " },
                { "subscriptions", "netflix|spotify|disney\\+|disney plus|hulu|prime video|apple.com/bill|icloud|youtube premium|audible|dropbox|adobe|microsoft 365|patreon" },
                { "games", "steam|valve|epic games|playstation|psn|xbox|game pass|nintendo|riot games|blizzard|battle\\.net|ea \\*|ea\\.com|origin\\.com|ubisoft|rockstar|gog\\.com|humble|itch\\.io|roblox|v-bucks|vbucks|discord|twitch|razer gold|garena|hoyoverse|skinport|csfloat|dmarket" },
                { "utilities", "electric|power co|energy|water|gas co|internet|broadband|comcast|verizon|at&t|t-mobile|vodafone|mobile bill" },
                { "rent", "rent|mortgage|landlord|property mgmt|lettings" },
                { "health", "pharmacy|cvs|walgreens|boots|dentist|doctor|clinic|hospital|gym|fitness" },
                { "insurance", "insurance|geico|allstate|state farm|aviva" },
                { "shopping", "amazon|ebay|target|ikea|best buy|etsy|zara|h&m|primark|argos" },
                { "entertainment", "cinema|movie|theatre|theater|concert|ticketmaster|bowling" },
                { "fees", "overdraft|interest charge|service fee|monthly fee|late fee|atm fee" },
                { "cash", "atm withdrawal|cash withdrawal|atm " },
                { "income", "payroll|salary|direct dep|paycheck|wages|dividend|interest paid|tax refund" },
                { "transfers", "transfer to|transfer from|online transfer|payment thank you|autopay payment|credit card payment|card payment received" } };
            var now = DateTime.Now.ToString("s");
            return map.Select(kv => new Rule { Kind = "regex", Text = kv.Value, Category = kv.Key, BuiltIn = true, Created = now }).ToList();
        }

        // ---- merchant names: "SQ *CORNER CAFE 0423 SPRINGFIELD" -> "corner cafe"; used for learning, subscriptions and top merchants
        static readonly string[] Noise = { "sq", "tst", "pos", "debit", "credit", "card", "purchase", "visa", "mastercard", "mc", "ach", "recurring", "payment", "pmt", "online", "web", "www",
            "paypal", "pp", "inc", "llc", "ltd", "co", "the", "checkcard", "dbt", "crd", "contactless", "apple pay", "google pay", "ref", "txn", "trans", "id", "us", "usa", "uk", "ca", "store" };
        public static string MerchantKey(string description)
        {
            var s = (description ?? "").ToLowerInvariant();
            s = Regex.Replace(s, @"https?://", " ");
            s = Regex.Replace(s, @"\.(com|net|org|co\.uk|io|tv)\b", " ");
            s = Regex.Replace(s, @"[*#/\\|_:;,()\[\]""']", " ");
            var words = s.Split(new[] { ' ', '\t', '-', '.' }, StringSplitOptions.RemoveEmptyEntries)
                .Where(w => !w.Any(char.IsDigit) && w.Length > 1 && !Noise.Contains(w)).Take(2).ToList();
            var k = string.Join(" ", words);
            return k.Length > 0 ? k : (description ?? "").Trim().ToLowerInvariant();
        }
        public static string MerchantName(string key)
        {
            if (string.IsNullOrEmpty(key)) return "";
            return string.Join(" ", key.Split(' ').Select(w => w.Length <= 3 && w.All(char.IsLetter) && key.Length <= 4 ? w.ToUpperInvariant() : char.ToUpperInvariant(w[0]) + w.Substring(1)));
        }

        public static bool Matches(Rule r, Txn t)
        {
            if (r == null || string.IsNullOrEmpty(r.Category)) return false;
            if (r.AccountId != null && r.AccountId != t.AccountId) return false;
            if (r.Min.HasValue && t.Amount < r.Min.Value) return false;
            if (r.Max.HasValue && t.Amount > r.Max.Value) return false;
            var text = (t.Description + " " + t.Memo).ToLowerInvariant();
            switch (r.Kind)
            {
                case "contains": return !string.IsNullOrEmpty(r.Text) && text.Contains(r.Text.ToLowerInvariant());
                case "regex":
                    if (string.IsNullOrEmpty(r.Text)) return false;
                    try { return Regex.IsMatch(text, r.Text, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(100)); } catch { return false; }
                case "amount": return r.Min.HasValue || r.Max.HasValue;
            }
            return false;
        }
        public static bool ValidRegex(string pattern) { try { new Regex(pattern ?? ""); return true; } catch { return false; } }
        // your rules and learned ones first (newest first), then the starting ones
        public static IEnumerable<Rule> Ordered(FinData d) { return d.Rules.Where(r => !r.BuiltIn).Reverse().Concat(d.Rules.Where(r => r.BuiltIn)); }
        public static Rule FirstMatch(FinData d, Txn t) { return Ordered(d).FirstOrDefault(r => Matches(r, t)); }

        // categorise what isn't set by hand (or as a transfer); returns how many changed
        public static int Apply(FinData d, IEnumerable<Txn> txns)
        {
            int n = 0; var rules = Ordered(d).ToList();
            foreach (var t in txns)
            {
                if (t.CatSource == "manual" || t.TransferId != null || t.IsSplit) continue;   // 1.5: a split keeps its parts
                var r = rules.FirstOrDefault(x => Matches(x, t));
                string cat, src;
                if (r != null) { cat = r.Category; src = r.Learned ? "learned" : "rule"; }
                else if (t.CatSource == "import") { cat = t.Category; src = "import"; }
                else { cat = ""; src = ""; }
                if (cat != t.Category || src != t.CatSource) { t.Category = cat; t.CatSource = src; n++; }
            }
            return n;
        }

        // ---- learning: you changed one transaction's category
        // returns the merchant the app would make a rule for (null when it shouldn't ask: no merchant, or you said "just this one" before)
        public static string LearnCandidate(FinData d, Txn t)
        {
            var key = MerchantKey(t.Description);
            if (string.IsNullOrEmpty(key) || key.Length < 3 || d.NoLearn.Contains(key)) return null;
            return key;
        }
        public static void SetCategory(FinData d, Txn t, string category)
        {
            t.Splits = null; t.Category = category; t.CatSource = "manual";   // 1.5: one category again (a split is undone by Splits.Clear)
            if (category != "transfers" && t.TransferId != null) Transfers.Unpair(d, t);
        }
        // "always categorise like this": a learned rule (description contains the merchant) and the others from that merchant follow
        public static int Learn(FinData d, string merchantKey, string category)
        {
            d.Rules.RemoveAll(r => r.Learned && r.Kind == "contains" && r.Text == merchantKey);
            d.Rules.Add(new Rule { Kind = "contains", Text = merchantKey, Category = category, Learned = true, Created = DateTime.Now.ToString("s") });
            d.NoLearn.Remove(merchantKey);
            int n = 0;
            foreach (var t in d.Txns.Where(x => x.CatSource != "manual" && x.TransferId == null && !x.IsSplit && MerchantKey(x.Description) == merchantKey))
            { if (t.Category != category) n++; t.Category = category; t.CatSource = "learned"; }
            return n;
        }
        public static void JustThisOne(FinData d, string merchantKey) { if (!d.NoLearn.Contains(merchantKey)) d.NoLearn.Add(merchantKey); }
    }

    public static class Transfers
    {
        static readonly Regex Hint = new Regex("transfer|xfer|payment thank you|autopay|card payment|credit card payment|to savings|from savings|to checking|from checking|online banking payment", RegexOptions.IgnoreCase);
        // pairs money leaving one of your accounts with the same amount arriving in another within maxDays; returns the pairs made
        public static int Detect(FinData d, int maxDays = 4)
        {
            int made = 0;
            var open = d.Txns.Where(t => !t.IsSplit && (t.TransferId == null && t.CatSource != "manual" || t.TransferId == null && t.Category == "transfers")).ToList();   // 1.5: never a split
            var outs = open.Where(t => t.Amount < 0).OrderBy(t => t.Date).ToList();
            var ins = open.Where(t => t.Amount > 0).GroupBy(t => t.Amount).ToDictionary(g => g.Key, g => g.OrderBy(t => t.Date).ToList());
            foreach (var o in outs)
            {
                List<Txn> cands; if (!ins.TryGetValue(-o.Amount, out cands)) continue;
                var od = o.When;
                var best = cands.Where(i => i.AccountId != o.AccountId && i.TransferId == null && Math.Abs((i.When - od).TotalDays) <= maxDays && SameCurrency(d, i, o))
                    .OrderBy(i => (Hint.IsMatch(i.Description) ? 0 : 1) + (Hint.IsMatch(o.Description) ? 0 : 1)).ThenBy(i => Math.Abs((i.When - od).TotalDays)).FirstOrDefault();
                if (best == null) continue;
                // two unrelated transactions can share an amount by chance: without a transfer word on either side, only same-day / next-day round-trips count
                if (!Hint.IsMatch(o.Description) && !Hint.IsMatch(best.Description) && Math.Abs((best.When - od).TotalDays) > 1) continue;
                Pair(o, best); cands.Remove(best); made++;
            }
            return made;
        }
        static bool SameCurrency(FinData d, Txn a, Txn b)
        {
            var x = d.AccountById(a.AccountId); var y = d.AccountById(b.AccountId);
            return x == null || y == null || string.Equals(x.Currency, y.Currency, StringComparison.OrdinalIgnoreCase);
        }
        public static void Pair(Txn a, Txn b)
        {
            var id = Guid.NewGuid().ToString("N");
            a.TransferId = id; b.TransferId = id; a.Category = "transfers"; b.Category = "transfers"; a.CatSource = "transfer"; b.CatSource = "transfer";
        }
        public static void Unpair(FinData d, Txn t)
        {
            var id = t.TransferId; if (id == null) return;
            foreach (var x in d.Txns.Where(x => x.TransferId == id)) { x.TransferId = null; if (x != t && x.CatSource == "transfer") { x.Category = ""; x.CatSource = ""; } }
        }
    }
}
