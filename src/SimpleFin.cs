// Hallow Financials - SimpleFIN Bridge (optional, off until you set it up). You make a setup token on simplefin.org (your bank sign-in
// happens there, never in Hallow Financials) and paste it here. The token is the base64 of a one-time claim URL: Hallow Financials
// POSTs to it once and gets back an access URL (https://user:pass@host/path), which is kept only inside the encrypted vault.
// "Sync" then GETs <access URL>/accounts with your transactions (read-only - SimpleFIN can't move money). That is the only thing this
// app ever sends anywhere besides the update check. Only https is accepted, except a localhost stand-in in developer tests.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Web.Script.Serialization;

namespace HallowFinancials
{
    public static class SimpleFin
    {
        public class SfAccount { public string Id, Name, Org, Currency; public decimal? Balance; public string BalanceDate; public List<Incoming> Rows = new List<Incoming>(); }
        public class SfResult { public List<SfAccount> Accounts = new List<SfAccount>(); public List<string> Errors = new List<string>(); }

        static bool AllowHttp(Uri u) { return FinSettings.TestDir != null && (u.Host == "127.0.0.1" || u.Host == "localhost"); }
        static void CheckScheme(Uri u)
        {
            if (u.Scheme == "https") return;
            if (u.Scheme == "http" && AllowHttp(u)) return;
            throw new InvalidOperationException("SimpleFIN addresses must use https.");
        }

        // the setup token (base64 of the claim URL) -> the claim URL
        public static Uri ClaimUrl(string token)
        {
            var t = new string((token ?? "").Where(c => !char.IsWhiteSpace(c)).ToArray());
            if (t.Length == 0) throw new FormatException("Paste the setup token from SimpleFIN Bridge.");
            string url;
            try { var pad = t.Replace('-', '+').Replace('_', '/'); while (pad.Length % 4 != 0) pad += "="; url = Encoding.UTF8.GetString(Convert.FromBase64String(pad)).Trim(); }
            catch { throw new FormatException("That doesn't look like a SimpleFIN setup token (it should be one long line of letters and numbers)."); }
            Uri u; if (!Uri.TryCreate(url, UriKind.Absolute, out u)) throw new FormatException("That setup token doesn't hold a web address.");
            CheckScheme(u);
            return u;
        }
        // claims the token once (POST, empty body) -> the access URL
        public static string Claim(string token)
        {
            var u = ClaimUrl(token);
            var req = (HttpWebRequest)WebRequest.Create(u);
            req.Method = "POST"; req.ContentLength = 0; req.UserAgent = "HallowFinancials"; req.Timeout = 30000;
            string body;
            try { using (var r = (HttpWebResponse)req.GetResponse()) using (var s = new StreamReader(r.GetResponseStream(), Encoding.UTF8)) body = s.ReadToEnd().Trim(); }
            catch (WebException e)
            {
                var hr = e.Response as HttpWebResponse;
                if (hr != null && hr.StatusCode == HttpStatusCode.Forbidden) throw new InvalidOperationException("SimpleFIN says that token was already used or has expired - make a new one on simplefin.org.");
                throw new InvalidOperationException("Couldn't reach SimpleFIN to claim the token (" + e.Status + ").");
            }
            Uri a; if (!Uri.TryCreate(body, UriKind.Absolute, out a) || string.IsNullOrEmpty(a.UserInfo)) throw new InvalidOperationException("SimpleFIN's answer wasn't an access address.");
            CheckScheme(a);
            return body;
        }
        // GET <access>/accounts?start-date=<unix> -> accounts and their transactions (pending ones skipped)
        public static SfResult Fetch(string accessUrl, DateTime since)
        {
            Uri a; if (!Uri.TryCreate(accessUrl ?? "", UriKind.Absolute, out a) || string.IsNullOrEmpty(a.UserInfo)) throw new InvalidOperationException("The saved bank connection isn't valid - set it up again on the Import page.");
            CheckScheme(a);
            var info = Uri.UnescapeDataString(a.UserInfo);
            var baseUrl = a.Scheme + "://" + a.Host + (a.IsDefaultPort ? "" : ":" + a.Port) + a.AbsolutePath.TrimEnd('/');
            long start = (long)(since.ToUniversalTime() - new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc)).TotalSeconds;
            var req = (HttpWebRequest)WebRequest.Create(baseUrl + "/accounts?start-date=" + start.ToString(CultureInfo.InvariantCulture));
            req.Method = "GET"; req.UserAgent = "HallowFinancials"; req.Timeout = 60000; req.Accept = "application/json";
            req.Headers[HttpRequestHeader.Authorization] = "Basic " + Convert.ToBase64String(Encoding.UTF8.GetBytes(info));
            string body;
            try { using (var r = (HttpWebResponse)req.GetResponse()) using (var s = new StreamReader(r.GetResponseStream(), Encoding.UTF8)) body = s.ReadToEnd(); }
            catch (WebException e)
            {
                var hr = e.Response as HttpWebResponse;
                if (hr != null && (hr.StatusCode == HttpStatusCode.Forbidden || hr.StatusCode == HttpStatusCode.Unauthorized)) throw new InvalidOperationException("Your bank connection refused the saved access (it may have been revoked) - set it up again on the Import page. Details: SimpleFIN " + (int)hr.StatusCode + ".");
                throw new InvalidOperationException("Couldn't reach your bank connection. Details: SimpleFIN " + e.Status + ".");
            }
            return ParseAccounts(body);
        }
        public static SfResult ParseAccounts(string json)
        {
            var res = new SfResult();
            var d = new JavaScriptSerializer { MaxJsonLength = 64 * 1024 * 1024 }.Deserialize<Dictionary<string, object>>(json);
            object v;
            if (d.TryGetValue("errors", out v) && v is System.Collections.IEnumerable) foreach (var e in (System.Collections.IEnumerable)v) if (e is string) res.Errors.Add((string)e);
            if (!d.TryGetValue("accounts", out v) || !(v is System.Collections.IEnumerable)) return res;
            foreach (var o in (System.Collections.IEnumerable)v)
            {
                var a = o as Dictionary<string, object>; if (a == null) continue;
                var acc = new SfAccount { Id = S(a, "id"), Name = S(a, "name"), Currency = S(a, "currency") };
                object org; if (a.TryGetValue("org", out org) && org is Dictionary<string, object>) acc.Org = S((Dictionary<string, object>)org, "name") ?? S((Dictionary<string, object>)org, "domain");
                acc.Balance = Dec(a, "balance");
                var bd = L(a, "balance-date"); if (bd.HasValue) acc.BalanceDate = Dates.Str(Unix(bd.Value));
                if (acc.Currency != null && acc.Currency.StartsWith("http")) acc.Currency = "";   // custom currencies are URLs - not used
                object txs;
                if (a.TryGetValue("transactions", out txs) && txs is System.Collections.IEnumerable)
                    foreach (var x in (System.Collections.IEnumerable)txs)
                    {
                        var t = x as Dictionary<string, object>; if (t == null) continue;
                        object p; if (t.TryGetValue("pending", out p) && p is bool && (bool)p) continue;
                        var posted = L(t, "posted"); if (!posted.HasValue || posted.Value == 0) continue;
                        var amt = Dec(t, "amount"); if (!amt.HasValue) continue;
                        var desc = S(t, "description") ?? ""; var payee = S(t, "payee");
                        acc.Rows.Add(new Incoming { Date = Dates.Str(Unix(posted.Value)), Amount = amt.Value, Description = !string.IsNullOrEmpty(payee) ? payee : desc, Memo = !string.IsNullOrEmpty(payee) && payee != desc ? desc : (S(t, "memo") ?? ""), FitId = "sfin:" + S(t, "id") });
                    }
                if (acc.Id != null) res.Accounts.Add(acc);
            }
            return res;
        }
        static DateTime Unix(long s) { return new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddSeconds(s).ToLocalTime(); }
        static string S(Dictionary<string, object> d, string k) { object v; return d.TryGetValue(k, out v) && v != null ? Convert.ToString(v, CultureInfo.InvariantCulture) : null; }
        static decimal? Dec(Dictionary<string, object> d, string k) { var s = S(d, k); decimal v; return s != null && decimal.TryParse(s, NumberStyles.Number, CultureInfo.InvariantCulture, out v) ? v : (decimal?)null; }
        static long? L(Dictionary<string, object> d, string k) { var s = S(d, k); long v; double dv; if (s == null) return null; if (long.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out v)) return v; if (double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out dv)) return (long)dv; return null; }

        // the fetched accounts -> your accounts (linked by SimpleFIN's id; new ones are added as checking - or credit card when owed),
        // the transactions through the duplicate check, and each account's balance as a known balance
        public static string Apply(FinData d, SfResult r)
        {
            int added = 0, dup = 0, newAcc = 0;
            foreach (var a in r.Accounts)
            {
                var acct = d.Accounts.FirstOrDefault(x => x.SimpleFinId == a.Id);
                if (acct == null)
                {
                    acct = new Account { Name = string.IsNullOrEmpty(a.Name) ? "Connected account" : a.Name, Bank = a.Org ?? "", SimpleFinId = a.Id, Currency = string.IsNullOrEmpty(a.Currency) ? d.HomeCurrency : a.Currency.ToUpperInvariant(),
                        Type = a.Balance.HasValue && a.Balance.Value < 0 ? "credit" : "checking", StartDate = a.Rows.Count > 0 ? a.Rows.Min(x => x.Date) : Dates.Str(DateTime.Today) };
                    d.Accounts.Add(acct); newAcc++;
                }
                Dedup.Mark(d, acct.Id, a.Rows);
                var res = Importer.Commit(d, acct.Id, a.Rows, "simplefin", a.Balance, a.BalanceDate);
                added += res.Added; dup += res.Duplicates;
            }
            if (d.SimpleFin == null) d.SimpleFin = new SimpleFinState();
            d.SimpleFin.LastSync = DateTime.Now.ToString("s"); d.SimpleFin.LastError = r.Errors.Count > 0 ? string.Join(" ", r.Errors.Take(3)) : "";
            return added + " new transaction" + (added == 1 ? "" : "s") + (dup > 0 ? ", " + dup + " already here" : "") + (newAcc > 0 ? ", " + newAcc + " new account" + (newAcc == 1 ? "" : "s") : "") + (r.Errors.Count > 0 ? ". Your bank connection says: " + d.SimpleFin.LastError : "");
        }
        // where the next sync starts: a week before the last one (catches late postings), or 90 days back the first time
        public static DateTime Since(FinData d)
        {
            DateTime last; if (d.SimpleFin != null && DateTime.TryParse(d.SimpleFin.LastSync, out last)) return last.Date.AddDays(-7);
            return DateTime.Today.AddDays(-90);
        }
        // what a crash report must never contain: the access URL and its user:password part
        public static string[] Secrets(string accessUrl)
        {
            Uri u; if (string.IsNullOrEmpty(accessUrl) || !Uri.TryCreate(accessUrl, UriKind.Absolute, out u)) return new string[0];
            var l = new List<string> { accessUrl }; if (!string.IsNullOrEmpty(u.UserInfo)) { l.Add(u.UserInfo); l.Add(Uri.UnescapeDataString(u.UserInfo)); foreach (var p in Uri.UnescapeDataString(u.UserInfo).Split(':')) if (p.Length >= 4) l.Add(p); }
            return l.ToArray();
        }
        // the access URL without its password, for the Settings page ("bridge.simplefin.org")
        public static string Host(string accessUrl) { Uri u; return Uri.TryCreate(accessUrl ?? "", UriKind.Absolute, out u) ? u.Host : ""; }
    }
}
