// Hallow Financials 1.2 - the phone copy: an encrypted, read-only copy of what Hallow Financials for Android shows, written into a folder
// you pick (your OneDrive folder - the phone's OneDrive app can then hand that one FILE to the phone) a few seconds after each change.
// Off until you turn it on in Settings > Phone copy.
//
// No new secret and nothing weaker than the vault: the file carries the vault's own key wrap, so the phone needs your master password AND
// your Secret Key - exactly what opening the vault on a new PC needs. The phone's key is derived from the vault's data key (one-way), so
// even a phone's key could never open the vault itself.
//
// File format 1 (all integers little-endian):
//   "HFPHONE\0" | u16 format = 1
//   | the vault's key header, byte for byte as in the vault file: u8 kdf (1 = PBKDF2: u32 iterations | 2 = Argon2id: u32 memory KiB,
//     u32 passes, u32 lanes) | u8 saltLen | salt | u8 flags (1 = Secret Key mixed in) | vault id (16) | Secret Key id (8) | master wrap:
//     nonce(12) ct(32) tag(16)  - the wrap's AAD is the vault's own ("HFWRAP1M" | vault id | kdf + parameters | flags & 1 | Secret Key id)
//   | i64 written (Unix milliseconds, UTC) | data nonce (12) | u32 cipherLength = the header (everything before the ciphertext is its AAD)
//   | ciphertext | tag (16)
// data key = AES-256-GCM-open(KEK, master wrap), KEK = HKDF-SHA256(Argon2id(master password, salt) || Secret Key, salt = vault id,
//   info = "HallowFinancials 2SKD v1")  (Vault.cs - unchanged)
// phone key = HKDF-SHA256(data key, salt = vault id, info = "HallowFinancials phone copy v1")
// ciphertext = AES-256-GCM(phone key, a fresh random nonce, gzip(UTF-8 JSON of Payload below), AAD = header)
//
// What's inside is only what the phone shows: accounts (name, type, currency, balance, bank, last 4 digits), categories, transactions
// (date, amount, description, category - no memo, no FITID, no import ids), budgets, bills, subscriptions found, net worth by month and
// the home currency. Never the bank connection (SimpleFIN's access address), rules, CSV layouts, import history or anything else.
// 1.3 (still payload format 1 - older phones ignore what they don't know): "ph": true on transactions added on the phone, and "phones": per
// phone, the highest expense number this PC handled and what happened to each one (added / held / refused / dismissed / undone) - so the
// phone stops showing them as waiting (PhoneExpenses.cs).
// 1.5 (still payload format 1): a split transaction is one "txns" entry per part ("sp" = the transaction's id, "spt" = its whole amount, "spn" =
// the number of parts); bills and scheduled pay ("income", a list shaped like "bills") may have "twice" (two days of the month), "weekend",
// "holidays" and "dates" (the next dates, moved off weekends); subscriptions found twice a month have "twice" and "dates" ("days" = 15).
// 1.6 (still payload format 1), only when there's something to say, so a copy without them is what 1.5 wrote: "rc" on a transaction = how many
// receipts it has (never their names or the files). Your own exchange rates: "rates" (cur, rate, date), "conv" on an account = its balance in the
// home currency, "h" on a transaction (part) = its amount in the home currency with "hs" / "hi" = counts as spending / income converted ("s" and
// "in" stay false: an older phone adds up "amt" as it is), "h" on a bill, "oa" / "oc" on a subscription = the amount and currency really charged,
// and "netWorthConv" = net worth with the converted accounts ("netWorth" stays home-currency accounts only, as older phones say).
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;

namespace HallowFinancials
{
    public static class PhoneCopy
    {
        public const string FileName = "Hallow Financials phone copy.hkfin";
        public const ushort Format = 1;
        public const int PayloadFormat = 1;
        public const int MaxTxns = 25000;           // the newest ones (years of a busy household); the phone says when older ones were left out
        static readonly byte[] Magic = Encoding.ASCII.GetBytes("HFPHONE\0");
        static readonly DateTime Epoch = new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

        public static byte[] Key(byte[] dataKey, byte[] vaultId) { return Hkdf.Derive(dataKey, vaultId, Encoding.ASCII.GetBytes("HallowFinancials phone copy v1"), 32); }

        // the whole file, from the unlocked vault (throws VaultException when it's locked)
        public static byte[] Build(Vault v, DateTime today, DateTime now)
        {
            if (v == null || !v.Unlocked) throw new VaultException("The vault is locked.");
            return Seal(v, Gzip(Encoding.UTF8.GetBytes(Json(Payload(v.Data, today, now)))), now);
        }
        static byte[] Seal(Vault v, byte[] plain, DateTime now)
        {
            var dk = v.DataKeyCopy(); byte[] key = null;
            try
            {
                key = Key(dk, v.VaultId);
                var nonce = Rng.Bytes(Gcm.NonceSize);
                var h = new MemoryStream(); Action<byte[]> put = b => h.Write(b, 0, b.Length);
                put(Magic); put(BitConverter.GetBytes(Format)); put(v.KeyHeader());
                put(BitConverter.GetBytes((long)(now.ToUniversalTime() - Epoch).TotalMilliseconds)); put(nonce); put(BitConverter.GetBytes(plain.Length));
                var header = h.ToArray();
                byte[] c, t; Gcm.EncryptRaw(key, nonce, plain, header, out c, out t);
                var file = new byte[header.Length + c.Length + t.Length];
                Buffer.BlockCopy(header, 0, file, 0, header.Length); Buffer.BlockCopy(c, 0, file, header.Length, c.Length); Buffer.BlockCopy(t, 0, file, header.Length + c.Length, t.Length);
                return file;
            }
            finally { Gcm.Wipe(dk); Gcm.Wipe(key); Gcm.Wipe(plain); }
        }
        static byte[] Gzip(byte[] b)
        {
            using (var ms = new MemoryStream())
            {
                using (var z = new GZipStream(ms, CompressionLevel.Optimal, true)) z.Write(b, 0, b.Length);
                Gcm.Wipe(b); return ms.ToArray();
            }
        }

        // written next to the file under a name of its own, then put in place in one step (a phone reading meanwhile sees the old one or the new one)
        public static string Write(string folder, byte[] bytes)
        {
            if (string.IsNullOrEmpty(folder) || !Directory.Exists(folder)) throw new IOException("The phone copy folder isn't there any more - pick it again in Settings > Phone copy.");
            var path = Path.Combine(folder, FileName);
            var tmp = Path.Combine(folder, "~" + FileName + "." + Guid.NewGuid().ToString("N").Substring(0, 8) + ".tmp");
            using (var f = new FileStream(tmp, FileMode.Create, FileAccess.Write, FileShare.None, 4096, FileOptions.WriteThrough)) { f.Write(bytes, 0, bytes.Length); f.Flush(true); }
            for (int i = 0; ; i++)
            {
                try { if (File.Exists(path)) File.Replace(tmp, path, null, true); else File.Move(tmp, path); break; }
                catch (IOException) { if (i >= 4) { try { File.Delete(tmp); } catch { } throw; } Thread.Sleep(150 * (i + 1)); }
                catch (UnauthorizedAccessException) { if (i >= 4) { try { File.Delete(tmp); } catch { } throw; } Thread.Sleep(150 * (i + 1)); }
            }
            return path;
        }

        // ---- 1.4: Change sync folder. The phone copy and this vault's outboxes are copied into the new folder (never over a file that's
        // different, never another vault's phone copy) and each copy is read back and compared. The old folder isn't changed in any way.
        public class Moved { public List<string> Copied = new List<string>(); public List<string> Outboxes = new List<string>(); public string Error; }
        public static Moved CopyFolder(string from, string to, string vaultHex)
        {
            var r = new Moved();
            if (string.IsNullOrEmpty(to) || !Directory.Exists(to)) { r.Error = "That folder isn't there."; return r; }
            if (!string.IsNullOrEmpty(from) && string.Equals(Path.GetFullPath(from).TrimEnd('\\'), Path.GetFullPath(to).TrimEnd('\\'), StringComparison.OrdinalIgnoreCase)) { r.Error = "The phone copy is in that folder already."; return r; }
            var there = Path.Combine(to, FileName);
            if (File.Exists(there)) { var id = VaultIdOf(SafeRead(there)); if (id == null || PhoneOutbox.Hex(id) != vaultHex) { r.Error = "That folder already has the phone copy of another Hallow Financials vault - pick a different folder."; return r; } }
            var files = new List<string>();
            if (!string.IsNullOrEmpty(from) && Directory.Exists(from))
            {
                if (File.Exists(Path.Combine(from, FileName))) files.Add(FileName);
                foreach (var t in PhoneOutbox.Read(from, vaultHex)) if (t.Item1.State == "ok" || t.Item1.State == "waiting") { files.Add(t.Item1.File); r.Outboxes.Add(t.Item1.File); }
            }
            foreach (var name in files)
            {
                var src = SafeRead(Path.Combine(from, name)); if (src == null) { r.Error = "Couldn't read \"" + name + "\" in the old folder - nothing was switched."; return r; }
                var dst = Path.Combine(to, name);
                if (File.Exists(dst))
                {
                    var have = SafeRead(dst);
                    if (have != null && have.SequenceEqual(src)) { r.Copied.Add(name); continue; }
                    if (name == FileName) { r.Copied.Add(name); continue; }   // ours (checked above): rewritten right after the switch
                    r.Error = "\"" + name + "\" is already in that folder and isn't the same file - nothing was switched. Pick an empty folder."; return r;
                }
                var tmp = Path.Combine(to, "~" + name + "." + Guid.NewGuid().ToString("N").Substring(0, 8) + ".tmp");
                try
                {
                    using (var f = new FileStream(tmp, FileMode.CreateNew, FileAccess.Write, FileShare.None, 4096, FileOptions.WriteThrough)) { f.Write(src, 0, src.Length); f.Flush(true); }
                    File.Move(tmp, dst);
                }
                catch (Exception e) { try { if (File.Exists(tmp)) File.Delete(tmp); } catch { } r.Error = "Couldn't copy \"" + name + "\": " + e.Message + " - nothing was switched."; return r; }
                var back = SafeRead(dst);
                if (back == null || !back.SequenceEqual(src)) { r.Error = "The copy of \"" + name + "\" didn't read back the same - nothing was switched."; return r; }
                r.Copied.Add(name);
            }
            return r;
        }
        static byte[] SafeRead(string f) { try { return File.ReadAllBytes(f); } catch { return null; } }
        // the vault id a phone copy belongs to (null if it isn't one)
        public static byte[] VaultIdOf(byte[] file) { try { int p; return ParseHeader(file, out p); } catch { return null; } }

        // ---- what the phone shows
        static object Num(decimal d) { return d; }
        static string Iso(DateTime d) { return d.ToString("yyyy-MM-dd", Inv); }
        public static Dictionary<string, object> Payload(FinData d, DateTime today, DateTime now)
        {
            today = today.Date;
            var countable = Spending.IsCountable(d); var income = Spending.IsIncome(d);
            var conv = new Dictionary<string, RateEntry>(); foreach (var a in d.Accounts) { var rt = Rates.For(d, a.Currency); if (rt != null) conv[a.Id] = rt; }   // 1.6
            var accounts = d.Accounts.Select(a => { var x = new Dictionary<string, object> {
                { "id", a.Id }, { "name", a.Name }, { "type", a.Type }, { "currency", (a.Currency ?? "").ToUpperInvariant() }, { "balance", Num(Balances.Now(d, a)) },
                { "bank", a.Bank }, { "mask", a.Mask }, { "closed", a.Closed } }; if (conv.ContainsKey(a.Id)) x["conv"] = Num(Rates.Convert(Balances.Now(d, a), conv[a.Id])); return (object)x; }).ToList();
            var cats = d.Categories.Select(c => (object)new Dictionary<string, object> { { "id", c.Id }, { "name", c.Name }, { "kind", c.Kind }, { "icon", c.Icon } }).ToList();
            var known = new HashSet<string>(d.Accounts.Select(a => a.Id));
            var all = d.Txns.Where(t => known.Contains(t.AccountId) && Dates.Parse(t.Date) != DateTime.MinValue).OrderByDescending(t => t.Date, StringComparer.Ordinal).ToList();
            // 1.5: a split goes as one entry per part (its amount and category, so even older phones add up each category right); the parts
            // share "sp" (the transaction's id) and carry "spt" (the whole amount) and "spn" (how many parts) - a newer phone shows them as one
            // row. The first part keeps the transaction's own id, the others get "<id>~2", "<id>~3"...
            var txns = all.Take(MaxTxns).SelectMany(t =>
            {
                var parts = Splits.Parts(t).ToList(); var list = new List<object>();
                for (int i = 0; i < parts.Count; i++)
                {
                    var p = parts[i];
                    var x = new Dictionary<string, object> { { "id", i == 0 ? t.Id : t.Id + "~" + (i + 1) }, { "a", t.AccountId }, { "d", t.Date }, { "amt", Num(p.Amount) }, { "desc", t.Description }, { "cat", p.Category ?? "" },
                        { "tr", p.IsTransfer }, { "s", countable(p) }, { "in", income(p) } };
                    RateEntry rate; if (conv.TryGetValue(t.AccountId, out rate)) { x["h"] = Num(Rates.Convert(p.Amount, rate)); x["hs"] = x["s"]; x["hi"] = x["in"]; x["s"] = false; x["in"] = false; }   // 1.6
                    if (Receipts.Count(t) > 0) x["rc"] = Receipts.Count(t);   // 1.6
                    if (PhoneExpenses.IsPhone(t)) x["ph"] = true;   // 1.3: added on the phone
                    if (t.IsSplit) { x["sp"] = t.Id; x["spt"] = Num(t.Amount); x["spn"] = parts.Count; }
                    list.Add(x);
                }
                return list;
            }).ToList();
            var budgets = d.Budgets.Select(b => (object)new Dictionary<string, object> { { "cat", b.Category }, { "monthly", Num(b.Monthly) }, { "rollover", b.Rollover }, { "since", b.Since ?? "" } }).ToList();
            // 1.5: twice a month ("twice": the two days, 31 = the last day; "repeat" stays "monthly" for older phones), the weekend rule
            // ("weekend": before / after, "holidays": US bank holidays too) and "dates": the next dates as moved, worked out here (62 days)
            Func<Bill, Dictionary<string, object>> B = b =>
            {
                var x = new Dictionary<string, object> {
                    { "id", b.Id }, { "name", b.Name }, { "amount", b.Amount.HasValue ? Num(b.Amount.Value) : null }, { "currency", string.IsNullOrEmpty(b.Currency) ? d.HomeCurrency : b.Currency.ToUpperInvariant() },
                    { "due", b.NextDue ?? "" }, { "repeat", string.IsNullOrEmpty(b.Repeat) ? "once" : b.Repeat }, { "paused", b.Paused }, { "cat", b.Category ?? "" }, { "remind", b.RemindDays } };
                if (Rates.IsConverted(d, b)) x["h"] = Num(Rates.BillAmount(d, b));   // 1.6
                if (b.Semi) x["twice"] = b.Days.ToList();
                if (!string.IsNullOrEmpty(b.Weekend)) { x["weekend"] = b.Weekend; x["holidays"] = b.Holidays; }
                if (b.Semi || !string.IsNullOrEmpty(b.Weekend)) x["dates"] = Bills.Occurrences(b, today, today.AddDays(62)).Select(Iso).ToList();
                return x;
            };
            var bills = d.Bills.Select(b => (object)B(b)).ToList();
            var pay = d.Incomes.Select(b => (object)B(b)).ToList();   // 1.5: scheduled pay (older phones don't read "income")
            var subs = Recurring.Find(d, today).Where(s => !s.Cancelled && !s.Stopped).Select(s =>
            {
                var x = new Dictionary<string, object> {
                    { "name", s.Name }, { "cat", s.Category ?? "" }, { "amount", Num(s.Amount) }, { "every", s.Every }, { "days", s.IntervalDays }, { "next", Iso(s.Next) },
                    { "yearly", Num(s.Yearly) }, { "bill", s.BillLike }, { "gaming", s.Gaming } };
                if (s.Semi) { x["twice"] = s.Days.ToList(); x["dates"] = Recurring.Expected(s, today.AddDays(-1), today.AddDays(62)).Select(Iso).ToList(); }   // 1.5 ("days" is 15)
                if (s.Original.HasValue) { x["oa"] = Num(s.Original.Value); x["oc"] = s.OriginalCurrency; }   // 1.6
                return (object)x;
            }).ToList();
            Func<bool, List<object>> Worth = c => (d.Accounts.Count == 0 ? new List<NetWorth.Point>() : NetWorth.Series(d, today, 13, c))
                .Select(p => (object)new Dictionary<string, object> { { "day", Iso(p.Day) }, { "assets", Num(p.Assets) }, { "debts", Num(p.Debts) } }).ToList();
            var worth = Worth(false);
            var all16 = new Dictionary<string, object> {
                { "format", PayloadFormat }, { "app", "Hallow Financials " + Program.Version }, { "written", now.ToString("yyyy-MM-ddTHH:mm:ss", Inv) }, { "today", Iso(today) },
                { "home", (d.HomeCurrency ?? "USD").ToUpperInvariant() }, { "accounts", accounts }, { "categories", cats }, { "txns", txns }, { "txnsLeftOut", Math.Max(0, all.Count - MaxTxns) },
                { "oldest", all.Count == 0 ? "" : all[Math.Min(all.Count, MaxTxns) - 1].Date },
                { "budgets", budgets }, { "bills", bills }, { "income", pay }, { "subs", subs }, { "netWorth", worth },
                { "phones", PhoneExpenses.ForPhone(d) } };   // 1.3: what happened to the expenses each phone sent (it stops showing them as waiting)
            var rates = Rates.InUse(d);   // 1.6
            if (rates.Count > 0) all16["rates"] = rates.Select(r => (object)new Dictionary<string, object> { { "cur", r.Currency.ToUpperInvariant() }, { "rate", Num(r.Rate) }, { "date", r.Date } }).ToList();
            if (conv.Count > 0) all16["netWorthConv"] = Worth(true);
            return all16;
        }
        public static string Json(object o) { return new JavaScriptSerializer { MaxJsonLength = int.MaxValue, RecursionLimit = 16 }.Serialize(o); }

        // ---- reading one back (the tests, and "Write now" checks what it wrote): the master password + Secret Key, or the phone key
        public class Opened { public long Written; public byte[] VaultId; public string Json; }
        public static Opened Open(byte[] file, byte[] password, byte[] secretKey)
        {
            int p; var vid = ParseHeader(file, out p);
            // the key header is exactly the vault's: let Vault check it and unwrap the data key
            var keyHeader = new byte[p - 10 - 8]; Buffer.BlockCopy(file, 10, keyHeader, 0, keyHeader.Length);
            var dk = Vault.UnwrapKeyHeader(keyHeader, password, secretKey);
            byte[] key = null; try { key = Key(dk, vid); return Decrypt(file, key); } finally { Gcm.Wipe(dk); Gcm.Wipe(key); }
        }
        public static Opened OpenWithKey(byte[] file, byte[] phoneKey) { return Decrypt(file, phoneKey); }
        // 1.3 (tests and the cross tests): the phone key a phone gets from this file with the master password + Secret Key
        public static byte[] PhoneKeyOf(byte[] file, byte[] password, byte[] secretKey)
        {
            int p; var vid = ParseHeader(file, out p);
            var keyHeader = new byte[p - 10 - 8]; Buffer.BlockCopy(file, 10, keyHeader, 0, keyHeader.Length);
            var dk = Vault.UnwrapKeyHeader(keyHeader, password, secretKey);
            try { var k = Key(dk, vid); Decrypt(file, k); return k; } finally { Gcm.Wipe(dk); }
        }
        // -> the vault id; p = where the written time starts
        static byte[] ParseHeader(byte[] file, out int p)
        {
            if (file == null || file.Length < 10 || !file.Take(8).SequenceEqual(Magic)) throw new VaultException("This isn't a Hallow Financials phone copy.");
            var ver = BitConverter.ToUInt16(file, 8); if (ver != Format) throw new VaultException("This phone copy has format " + ver + " - this Hallow Financials reads format " + Format + ".");
            var kh = Vault.KeyHeaderLength(file, 10); if (kh < 0) throw new VaultException("The phone copy is damaged.");
            p = 10 + kh + 8;
            var vid = new byte[16]; Buffer.BlockCopy(file, 10 + kh - 60 - 24, vid, 0, 16);
            return vid;
        }
        static Opened Decrypt(byte[] file, byte[] key)
        {
            int p; var vid = ParseHeader(file, out p);
            if (p + Gcm.NonceSize + 4 > file.Length) throw new VaultException("The phone copy is damaged.");
            var written = BitConverter.ToInt64(file, p - 8);
            var nonce = new byte[Gcm.NonceSize]; Buffer.BlockCopy(file, p, nonce, 0, Gcm.NonceSize);
            int clen = BitConverter.ToInt32(file, p + Gcm.NonceSize); int end = p + Gcm.NonceSize + 4;
            if (clen < 0 || (long)end + clen + Gcm.TagSize != file.Length) throw new VaultException("The phone copy is damaged.");
            var header = new byte[end]; Buffer.BlockCopy(file, 0, header, 0, end);
            var ct = new byte[clen]; Buffer.BlockCopy(file, end, ct, 0, clen);
            var tag = new byte[Gcm.TagSize]; Buffer.BlockCopy(file, end + clen, tag, 0, Gcm.TagSize);
            byte[] z;
            try { z = Gcm.DecryptRaw(key, nonce, ct, tag, header); } catch (AuthFailedException) { throw new VaultException("The phone copy is damaged or was changed."); }
            using (var ms = new MemoryStream(z)) using (var g = new GZipStream(ms, CompressionMode.Decompress)) using (var r = new StreamReader(g, Encoding.UTF8))
                return new Opened { Written = written, VaultId = vid, Json = r.ReadToEnd() };
        }
    }
}
