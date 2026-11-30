// Hallow Financials 1.3 - expenses added on the phone (Hallow Financials for Android 1.2 > Add expense). The phone never writes the vault:
// each expense is one sealed record in its outbox file (PhoneOutbox.cs), and this PC checks it and merges it while the vault is unlocked.
//   record  {"v":1,"kind":"hallow-financials-phone-expense","vault":<vault id hex>,"dev":<phone id>,"seq":<1, 2, 3...>,"ts":<ms UTC>,"iv":..,"ct":..}
//   sealed with AES-256-GCM under the outbox key = HKDF-SHA256(phone key, salt = vault id, info = "HallowFinancials phone outbox v1"),
//   phone key = HKDF-SHA256(data key, vault id, "HallowFinancials phone copy v1") (PhoneCopy.Key) - the one key the phone keeps. The AAD
//   ("HallowFinancialsPhoneExpense1|vault|dev|seq|ts") binds the vault, the phone, the number and the time, so a record can't be changed,
//   replayed or moved to another phone. A record that doesn't open is never used and never answered (its number isn't trusted).
//   inside  {"op":"add","id":<32 hex>,"amt":"-12.34","payee":..,"cat":<category id or "">,"acct":<account id>,"date":"yyyy-MM-dd","note":..,"phone":<phone name>}
// Merging (only ever adds; it never moves money, pays or changes anything else):
//   - each phone's records are handled once, in number order (FinData.Phones keeps the highest number handled per phone);
//   - checked: a spending amount (negative, at most 1,000,000, cents), a real date (not after tomorrow, not over two years old), an open
//     account that isn't an investment (balance only), a payee, a short note; an unknown category is left for your rules - refused ones say why;
//   - a record already added (its id) is never added twice; one that looks like a transaction already here (same account, same amount,
//     within 3 days - e.g. your bank's statement came first) is HELD in Settings > Phone copy for you: Add anyway or Dismiss;
//   - added ones are an import of their own ("PHONE" in the import history, Undo there) and each can be undone in Settings > Phone copy;
//     in Transactions they say "added on your phone". The next phone copy tells the phone what happened, and it stops showing them as waiting.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Runtime.Serialization;
using System.Text;
using System.Web.Script.Serialization;

namespace HallowFinancials
{
    // one phone that sends expenses, and what happened to them (kept in the vault)
    [DataContract] public class PhoneDevice : IExtensibleDataObject
    {
        public ExtensionDataObject ExtensionData { get; set; }
        [DataMember] public string Dev = "";                  // the phone's random id (32 hex)
        [DataMember] public string Name = "";                 // the phone's model, as it said ("Pixel 8")
        [DataMember] public long Seq;                         // the highest record number handled
        [DataMember] public string Seen = "";                 // ISO time of the last record handled
        [DataMember] public List<PhoneResult> Results = new List<PhoneResult>();
        [OnDeserialized] void Fix(StreamingContext c) { if (Results == null) Results = new List<PhoneResult>(); if (Name == null) Name = ""; if (Seen == null) Seen = ""; }
    }
    [DataContract] public class PhoneResult : IExtensibleDataObject
    {
        public ExtensionDataObject ExtensionData { get; set; }
        [DataMember] public long Seq;
        [DataMember] public string Id = "";                   // the record's id
        [DataMember] public string State = "";                // added, held (looks like one already here), refused, dismissed, undone
        [DataMember] public string Why = "";                  // refused: why; held: what it looks like
        [DataMember] public string TxnId;                     // added: the transaction
        [DataMember] public string When = "";                 // ISO time it was handled
        [DataMember] public string Date = "", Payee = "", AccountId = "", Category = "", Note = "";
        [DataMember] public decimal Amount;
        [DataMember] public string DuplicateOf;               // held: the transaction it looks like
    }

    public static class PhoneExpenses
    {
        public const string RecordKind = "hallow-financials-phone-expense", FitPrefix = "phone:";
        public const decimal MaxAmount = 1000000m;
        public const int MaxPayee = 120, MaxNote = 500, MaxResults = 60, MaxRecordBytes = 64 * 1024;
        const string AadPrefix = "HallowFinancialsPhoneExpense1";
        static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
        static readonly JavaScriptSerializer js = new JavaScriptSerializer { MaxJsonLength = MaxRecordBytes * 2, RecursionLimit = 6 };

        public static byte[] Key(byte[] phoneKey, byte[] vaultId) { return Hkdf.Derive(phoneKey, vaultId, Encoding.ASCII.GetBytes("HallowFinancials phone outbox v1"), 32); }
        public static byte[] KeyFromDataKey(byte[] dataKey, byte[] vaultId) { var pk = PhoneCopy.Key(dataKey, vaultId); try { return Key(pk, vaultId); } finally { Gcm.Wipe(pk); } }
        public static bool IsPhone(Txn t) { return t != null && t.FitId != null && t.FitId.StartsWith(FitPrefix, StringComparison.Ordinal); }
        static byte[] Aad(string vault, string dev, long seq, long ts) { return Encoding.UTF8.GetBytes(AadPrefix + "|" + vault + "|" + dev + "|" + seq.ToString(Inv) + "|" + ts.ToString(Inv)); }

        public class Expense { public long Seq, Ts; public string Dev = "", Op = "", Id = "", Payee = "", Category = "", AccountId = "", Date = "", Note = "", Phone = "", AmountText = ""; public decimal Amount; }

        // the envelope's phone and number, unchecked (for "N waiting" only - Open checks the seal)
        public static bool Peek(byte[] rec, out string dev, out long seq)
        {
            dev = ""; seq = 0;
            try { var o = js.Deserialize<Dictionary<string, object>>(Encoding.UTF8.GetString(rec)); dev = S(o, "dev"); seq = L(o, "seq"); return o != null && S(o, "kind") == RecordKind; } catch { return false; }
        }
        // opens one record; checks the kind, the vault, the phone (the outbox's) and the seal. Throws FormatException when it isn't a good record.
        public static Expense Open(byte[] rec, byte[] key, string vaultHex, string dev)
        {
            if (rec == null || rec.Length == 0 || rec.Length > MaxRecordBytes) throw new FormatException("too big or empty");
            Dictionary<string, object> o;
            try { o = js.Deserialize<Dictionary<string, object>>(Encoding.UTF8.GetString(rec)); } catch { throw new FormatException("not a record"); }
            if (o == null || L(o, "v") != 1 || S(o, "kind") != RecordKind) throw new FormatException("not a record");
            if (S(o, "vault") != vaultHex) throw new FormatException("another vault");
            if (S(o, "dev") != dev) throw new FormatException("another phone");
            long seq = L(o, "seq"), ts = L(o, "ts"); if (seq < 1) throw new FormatException("bad number");
            byte[] iv, ct; try { iv = Convert.FromBase64String(S(o, "iv")); ct = Convert.FromBase64String(S(o, "ct")); } catch { throw new FormatException("damaged"); }
            if (iv.Length != Gcm.NonceSize || ct.Length < Gcm.TagSize) throw new FormatException("damaged");
            byte[] plain; var sealedData = iv.Concat(ct).ToArray();
            try { plain = Gcm.Open(key, sealedData, Aad(vaultHex, dev, seq, ts)); } catch (AuthFailedException) { throw new FormatException("didn't open"); }
            Dictionary<string, object> m;
            try { m = js.Deserialize<Dictionary<string, object>>(Encoding.UTF8.GetString(plain)); } catch { throw new FormatException("damaged inside"); } finally { Gcm.Wipe(plain); }
            if (m == null) throw new FormatException("damaged inside");
            var e = new Expense { Seq = seq, Ts = ts, Dev = dev, Op = S(m, "op"), Id = S(m, "id"), Payee = S(m, "payee"), Category = S(m, "cat"), AccountId = S(m, "acct"), Date = S(m, "date"), Note = S(m, "note"), Phone = S(m, "phone"), AmountText = S(m, "amt") };
            decimal a; if (decimal.TryParse(e.AmountText, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, Inv, out a)) e.Amount = a;
            return e;
        }
        // tests and the cross tests only: what the phone's OutboxFile.kt / PhoneExpense.kt seal
        public static byte[] Seal(byte[] key, string vaultHex, string dev, long seq, long ts, Dictionary<string, object> inner)
        {
            var plain = Encoding.UTF8.GetBytes(js.Serialize(inner));
            var s = Gcm.Seal(key, plain, Aad(vaultHex, dev, seq, ts)); Gcm.Wipe(plain);
            var o = new Dictionary<string, object> { { "v", 1 }, { "kind", RecordKind }, { "vault", vaultHex }, { "dev", dev }, { "seq", seq }, { "ts", ts },
                { "iv", Convert.ToBase64String(s, 0, Gcm.NonceSize) }, { "ct", Convert.ToBase64String(s, Gcm.NonceSize, s.Length - Gcm.NonceSize) } };
            return Encoding.UTF8.GetBytes(js.Serialize(o));
        }

        // ---- the checks (Hallow Financials for Android's PhoneExpense.validate says the same things before it sends one). null = fine.
        public static string Validate(FinData d, Expense e, DateTime today)
        {
            if (e.Op != "add") return "Your PC doesn't know this kind of change - update Hallow Financials on your PC.";
            if (!PhoneOutbox.IsHex32(e.Id)) return "It was damaged on the way.";
            decimal a;
            if (!decimal.TryParse(e.AmountText, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, Inv, out a)) return "The amount couldn't be read.";
            if (a >= 0) return "Only money spent can be added from the phone.";
            if (-a > MaxAmount) return "The amount is too big for a quick expense - add it on your PC.";
            if (decimal.Round(a, 2) != a) return "The amount has more than two decimals.";
            var dt = Dates.Parse(e.Date);
            if (dt == DateTime.MinValue) return "The date couldn't be read.";
            if (dt > today.Date.AddDays(1)) return "The date is in the future.";
            if (dt < today.Date.AddYears(-2)) return "The date is more than two years ago - add it on your PC.";
            var acct = d.AccountById(e.AccountId);
            if (acct == null) return "That account isn't in your vault any more.";
            if (acct.Closed) return "That account is closed.";
            if (acct.Type == "investment") return "Investment accounts are balance only.";
            var payee = Clean(e.Payee, MaxPayee + 1);
            if (payee.Length == 0) return "It has no payee.";
            if (payee.Length > MaxPayee) return "The payee is too long.";
            if (Clean(e.Note, MaxNote + 1).Length > MaxNote) return "The note is too long.";
            return null;
        }
        // no control characters, spaces tidied
        public static string Clean(string s, int max)
        {
            var sb = new StringBuilder(); foreach (var ch in s ?? "") { if (sb.Length >= max) break; sb.Append(char.IsControl(ch) ? ' ' : ch); }
            return System.Text.RegularExpressions.Regex.Replace(sb.ToString(), @"\s+", " ").Trim();
        }
        // a transaction already here that this expense looks like: the same account, the same amount, within 3 days (your bank's statement
        // may have come first - its description rarely matches what you typed). Phone expenses don't match each other: two coffees are two coffees.
        public static Txn LooksLike(FinData d, string accountId, decimal amount, string date)
        {
            var dt = Dates.Parse(date); if (dt == DateTime.MinValue) return null;
            return d.Txns.Where(t => t.AccountId == accountId && t.Amount == amount && !IsPhone(t) && Math.Abs((t.When - dt).TotalDays) <= 3)
                .OrderBy(t => Math.Abs((t.When - dt).TotalDays)).FirstOrDefault();
        }

        // ---- merging what the outboxes hold
        public class Outcome { public int Added, Held, Refused, Bad; public bool Changed; public string ImportId; public List<string> Phones = new List<string>(); }

        public static Outcome Merge(FinData d, byte[] key, string vaultHex, IEnumerable<PhoneOutbox.Parsed> outboxes, DateTime today, DateTime now)
        {
            var res = new Outcome(); ImportRecord rec = null;
            foreach (var g in (outboxes ?? new PhoneOutbox.Parsed[0]).Where(p => p != null && p.Vault == vaultHex && PhoneOutbox.IsHex32(p.Dev)).GroupBy(p => p.Dev))
            {
                var dev = g.Key;
                var opened = new Dictionary<long, Expense>();
                foreach (var r in g.SelectMany(p => p.Records))
                {
                    try { var e = Open(r, key, vaultHex, dev); if (!opened.ContainsKey(e.Seq)) opened[e.Seq] = e; }
                    catch (FormatException) { res.Bad++; }
                }
                if (opened.Count == 0) continue;
                var pd = d.Phones.FirstOrDefault(x => x.Dev == dev);
                foreach (var e in opened.Values.OrderBy(x => x.Seq))
                {
                    if (pd != null && e.Seq <= pd.Seq) continue;   // handled before
                    if (pd == null) { pd = new PhoneDevice { Dev = dev }; d.Phones.Add(pd); }
                    if (Clean(e.Phone, 40).Length > 0) pd.Name = Clean(e.Phone, 40);
                    pd.Seq = e.Seq; pd.Seen = now.ToString("s", Inv); res.Changed = true;
                    if (!res.Phones.Contains(pd.Name)) res.Phones.Add(pd.Name);
                    // the same expense again (a cloud conflict copy, or sent twice): already handled - nothing new
                    if (d.Phones.Any(x => x.Results.Any(y => y.Id == e.Id)) || d.Txns.Any(t => t.FitId == FitPrefix + e.Id)) continue;
                    var r = new PhoneResult { Seq = e.Seq, Id = e.Id, When = now.ToString("s", Inv), Date = e.Date, Payee = Clean(e.Payee, MaxPayee), AccountId = e.AccountId, Category = e.Category, Note = Clean(e.Note, MaxNote), Amount = e.Amount };
                    var why = Validate(d, e, today);
                    if (why != null) { r.State = "refused"; r.Why = why; res.Refused++; }
                    else
                    {
                        var like = LooksLike(d, e.AccountId, e.Amount, e.Date);
                        if (like != null) { r.State = "held"; r.DuplicateOf = like.Id; r.Why = "Looks like " + like.Description + " on " + Dates.Nice(like.Date); res.Held++; }
                        else
                        {
                            if (rec == null) { rec = new ImportRecord { When = now.ToString("s", Inv), Kind = "phone" }; res.ImportId = rec.Id; }
                            r.TxnId = Add(d, r, rec.Id).Id; r.State = "added"; res.Added++;
                        }
                    }
                    pd.Results.Add(r);
                }
                Trim(pd);
            }
            if (rec != null) Record(d, rec);
            return res;
        }
        static Txn Add(FinData d, PhoneResult r, string importId)
        {
            var cat = d.Cat(r.Category) != null ? r.Category : "";
            var t = new Txn { AccountId = r.AccountId, Date = r.Date, Amount = r.Amount, Description = r.Payee, Note = r.Note, Category = cat, CatSource = cat == "" ? "" : "manual", FitId = FitPrefix + r.Id, ImportId = importId };
            d.Txns.Add(t); if (cat == "") Categorizer.Apply(d, new[] { t });
            return t;
        }
        static void Record(FinData d, ImportRecord rec)
        {
            var mine = d.Txns.Where(t => t.ImportId == rec.Id).ToList();
            rec.Added = mine.Count; var accts = mine.Select(t => t.AccountId).Distinct().ToList(); rec.AccountId = accts.Count == 1 ? accts[0] : "";
            d.Imports.Add(rec); if (d.Imports.Count > 500) d.Imports.RemoveAt(0);
        }
        // keeps the newest results (held ones stay until you decide)
        static void Trim(PhoneDevice pd)
        {
            while (pd.Results.Count > MaxResults) { var old = pd.Results.FirstOrDefault(x => x.State != "held"); if (old == null) break; pd.Results.Remove(old); }
        }

        // ---- what you do with them on this PC
        public static IEnumerable<Tuple<PhoneDevice, PhoneResult>> All(FinData d) { return d.Phones.SelectMany(p => p.Results.Select(r => Tuple.Create(p, r))); }
        // an added one that's gone (Undo, or the import undone) reads as undone
        public static string StateOf(FinData d, PhoneResult r) { return r.State == "added" && !d.Txns.Any(t => t.Id == r.TxnId) ? "undone" : r.State; }
        public static bool Undo(FinData d, PhoneResult r)
        {
            if (r == null || r.State != "added") return false;
            var t = d.Txns.FirstOrDefault(x => x.Id == r.TxnId);
            if (t != null) { if (t.TransferId != null) Transfers.Unpair(d, t); d.Txns.Remove(t); }
            r.State = "undone"; return true;
        }
        public static bool AddAnyway(FinData d, PhoneResult r, DateTime now)
        {
            if (r == null || r.State != "held" || d.AccountById(r.AccountId) == null) return false;
            var rec = new ImportRecord { When = now.ToString("s", Inv), Kind = "phone" };
            r.TxnId = Add(d, r, rec.Id).Id; r.State = "added"; r.Why = ""; Record(d, rec); return true;
        }
        public static bool Dismiss(PhoneResult r) { if (r == null || r.State != "held") return false; r.State = "dismissed"; return true; }

        // ---- what the phone copy tells each phone (PhoneCopy.Payload "phones")
        public static List<object> ForPhone(FinData d)
        {
            return d.Phones.Select(p => (object)new Dictionary<string, object> { { "dev", p.Dev }, { "name", p.Name }, { "seq", p.Seq },
                { "results", p.Results.Select(r => (object)new Dictionary<string, object> { { "seq", r.Seq }, { "id", r.Id }, { "state", StateOf(d, r) }, { "why", r.Why ?? "" },
                    { "d", r.Date }, { "amt", r.Amount }, { "payee", r.Payee }, { "a", r.AccountId }, { "txn", r.TxnId ?? "" } }).ToList() } }).ToList();
        }

        static string S(Dictionary<string, object> m, string k) { object o; return m != null && m.TryGetValue(k, out o) && o is string ? (string)o : ""; }
        static long L(Dictionary<string, object> m, string k)
        {
            object o; if (m == null || !m.TryGetValue(k, out o) || o == null) return 0;
            if (o is int) return (int)o; if (o is long) return (long)o; if (o is decimal) { var dd = (decimal)o; return dd == decimal.Truncate(dd) ? (long)dd : 0; }
            return 0;
        }
    }
}
