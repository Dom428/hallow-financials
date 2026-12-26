// Hallow Financials - private personal finance on your PC: an encrypted vault (master password + Secret Key, like Hallow Keys),
// accounts, CSV / OFX / QFX import with duplicate checks, categories that learn, insights, a subscription finder, bill reminders,
// budgets, net worth, a cash-flow ESTIMATE and a Gamer view. Optional SimpleFIN Bridge sync is the only thing that ever goes online
// (besides the update check). It never asks for or keeps bank passwords, never moves money and never gives investment advice.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows;
using System.Windows.Markup;
using System.Windows.Threading;
using Microsoft.Win32;
using WF = System.Windows.Forms;

[assembly: AssemblyTitle("Hallow Financials")]
[assembly: AssemblyProduct("Hallow Financials")]
[assembly: AssemblyDescription("Private personal finance on your PC")]
[assembly: AssemblyVersion("1.6.0.0")]
[assembly: AssemblyFileVersion("1.6.0.0")]

namespace HallowFinancials
{
    public static class Program
    {
        public const string Version = "1.6";
        [DllImport("user32.dll")] static extern bool SetProcessDpiAwarenessContext(IntPtr v);

        [STAThread]
        public static void Main(string[] args)
        {
            int ci = Array.IndexOf(args, "--cmd");
            if (ci >= 0) { Environment.Exit(Family.RunCmd(ci + 1 < args.Length ? args[ci + 1] : "")); return; }
            try { SetProcessDpiAwarenessContext(new IntPtr(-4)); } catch { }
            int si = Array.IndexOf(args, "--snap");
            if (si >= 0 && si + 1 < args.Length)
            {
                Snap.On = true; FinSettings.Frozen = true;
                var sa = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown }; LoadTheme(sa);
                Snaps.All(args[si + 1]); return;
            }
            var leaf = FinSettings.TestDir != null ? "Test" + Path.GetFileName(FinSettings.TestDir.TrimEnd('\\')) : "";
            bool created;
            var mutex = new Mutex(true, @"Local\HallowFinancials" + leaf, out created);
            var showEvent = new EventWaitHandle(false, EventResetMode.AutoReset, @"Local\HallowFinancialsShow" + leaf);
            if (!created) { showEvent.Set(); return; }
            Crash.Install();
            var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown }; LoadTheme(app);
            app.DispatcherUnhandledException += (s, e) => { Crash.Write(e.Exception); e.Handled = true; Environment.Exit(1); };
            var c = new Controller(args.Contains("--tray"));
            new Thread(() => { while (showEvent.WaitOne()) app.Dispatcher.BeginInvoke(new Action(() => c.ShowMain(null))); }) { IsBackground = true }.Start();
            app.Run();
            GC.KeepAlive(mutex);
        }
        public static string AccentHex = Accent.Default;
        public static bool Light; public static bool? ForceLight;   // ForceLight: --snap renders both
        public static void LoadTheme(Application app, FinSettings st = null)
        {
            if (st == null) st = FinSettings.Load();
            AccentHex = Accent.Current(st.UseHallowAccent);
            Light = ForceLight ?? Look.Current(st);
            var x = Res("HallowFinancials.Theme.xaml"); if (Light) x = Look.ToLight(x);
            app.Resources.MergedDictionaries.Clear();
            app.Resources.MergedDictionaries.Add((ResourceDictionary)XamlReader.Parse(Accent.ApplyTo(x, Light ? Look.DarkAccent(AccentHex) : Ui.Readable(AccentHex))));
        }
        static string Res(string name) { using (var s = Assembly.GetExecutingAssembly().GetManifestResourceStream(name)) using (var r = new StreamReader(s)) return r.ReadToEnd(); }
    }

    // the app: the vault (open only while unlocked), tray icon, family pipe, auto-lock, bill reminders, updates
    public partial class Controller
    {
        public readonly FinSettings S = FinSettings.Load();
        public readonly bool SnapMode;
        readonly Dispatcher ui;
        MainWindow main; WF.NotifyIcon tray; bool hubHosts, hubLists, quitting, balloonOwn;
        public Vault V;                                  // null while locked
        public FinData D { get { return V == null ? null : V.Data; } }
        public bool Locked { get { return V == null; } }
        public bool HasVault { get { return SnapMode ? SnapHasVault : File.Exists(FinSettings.VaultPath); } }
        public bool SnapHasVault = true;
        public DateTime Today { get { return SnapMode ? SnapToday : DateTime.Today; } }
        public DateTime SnapToday = DateTime.Today;
        public string Busy;                              // "Unlocking..." while a slow step runs in the background
        public event Action Changed;                     // the vault's data or lock state changed
        readonly List<string> log = new List<string>();
        DateTime lastUse = DateTime.Now;
        DispatcherTimer lockTimer, remindTimer, lookTimer; FileSystemWatcher accentWatch;

        public Controller(bool trayOnly, bool snapMode = false)
        {
            SnapMode = snapMode; ui = Dispatcher.CurrentDispatcher;
            if (snapMode) return;
            Family.Serve("Financials", Command);
            lockTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(15) }; lockTimer.Tick += (s, e) => { if (!Locked && (DateTime.Now - lastUse).TotalMinutes >= S.AutoLockMinutes) Lock("auto-lock"); }; lockTimer.Start();
            remindTimer = new DispatcherTimer { Interval = TimeSpan.FromMinutes(30) }; remindTimer.Tick += (s, e) => Remind(); remindTimer.Start();
            ui.BeginInvoke(new Action(Remind), DispatcherPriority.ApplicationIdle);
            try
            {
                SystemEvents.SessionSwitch += (s, e) => { if (e.Reason == SessionSwitchReason.SessionLock || e.Reason == SessionSwitchReason.ConsoleDisconnect || e.Reason == SessionSwitchReason.RemoteDisconnect) ui.BeginInvoke(new Action(() => Lock("Windows locked"))); };
                SystemEvents.PowerModeChanged += (s, e) => { if (e.Mode == PowerModes.Suspend) ui.BeginInvoke(new Action(() => Lock("sleep"))); };
            }
            catch { }
            if (!FinSettings.Headless)
            {
                SetupTray();
                var ht = new DispatcherTimer { Interval = TimeSpan.FromSeconds(5) }; ht.Tick += (s, e) => CheckHost(); ht.Start(); CheckHost();
                accentWatch = Accent.Watch(() => ui.BeginInvoke(new Action(ApplyAccent)));
                lookTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(5) }; lookTimer.Tick += (s, e) => { if (main != null) ApplyAccent(); }; lookTimer.Start();
                if (FinSettings.TestDir == null || Environment.GetEnvironmentVariable("HALLOW_FIN_API") != null)
                {
                    var upd = new DispatcherTimer { Interval = TimeSpan.FromSeconds(30) };
                    upd.Tick += (s, e) => { upd.Interval = TimeSpan.FromHours(6); DateTime last; if (!DateTime.TryParse(S.LastUpdateCheck, out last) || (DateTime.Now - last).TotalHours >= 24) CheckForUpdate(false); };
                    upd.Start();
                }
                ui.BeginInvoke(new Action(ShowCrashNotice), DispatcherPriority.ApplicationIdle);
            }
            StartOffsite();   // 1.4: off-PC backup (Offsite.cs)
            WriteStatus();
            var st = new DispatcherTimer { Interval = TimeSpan.FromSeconds(60) }; st.Tick += (s, e) => WriteStatus(); st.Start();
            if (!trayOnly && !FinSettings.Headless) ShowMain(null);
        }
        public void Log(string s) { lock (log) { log.Add(DateTime.Now.ToString("HH:mm:ss") + " " + s); if (log.Count > 80) log.RemoveAt(0); } }
        public void Used() { lastUse = DateTime.Now; }
        void Fire() { var h = Changed; if (h != null) h(); WriteStatus(); }

        // ---------------- the vault
        public static string PasswordProblem(string pw, string again)
        {
            if (string.IsNullOrEmpty(pw)) return "Pick a master password.";
            if (pw.Length < 10) return "Use at least 10 characters - a few unrelated words work well.";
            if (again != null && pw != again) return "The two passwords don't match.";
            return null;
        }
        // a new vault: returns the Secret Key as text for the Emergency Kit (shown once)
        public void CreateVault(string password, Action<string, string> done)
        {
            var pw = Encoding.UTF8.GetBytes(password);
            Run(() =>
            {
                byte[] sk; var v = Vault.Create(FinSettings.VaultPath, pw, out sk);
                try { v.Save(); return Tuple.Create(v, SecretKey.Format(sk)); } finally { Gcm.Wipe(sk); Gcm.Wipe(pw); }
            }, (r, err) =>
            {
                if (err != null) { done(null, err); return; }
                Opened(r.Item1, "created"); done(r.Item2, null);
            }, "Creating your vault...");
        }
        public void Unlock(string password, string typedSecretKey, Action<string> done)
        {
            byte[] sk = null;
            if (!string.IsNullOrWhiteSpace(typedSecretKey)) { string e; sk = SecretKey.Parse(typedSecretKey, out e); if (sk == null) { done(e); return; } }
            var pw = Encoding.UTF8.GetBytes(password ?? "");
            Run(() => { try { return Vault.Open(FinSettings.VaultPath, pw, sk); } finally { Gcm.Wipe(pw); Gcm.Wipe(sk); } },
                (v, err) => { if (err == null) Opened(v, "password"); done(err); }, "Unlocking...");
        }
        public void UnlockHello(Action<string> done)
        {
            Run(() =>
            {
                string e; var key = Hello.Unlock(out e); if (key == null) throw new VaultException(e);
                try { return Vault.OpenWithDataKey(FinSettings.VaultPath, key); } finally { Gcm.Wipe(key); }
            }, (v, err) => { if (err == null) Opened(v, "Windows Hello"); done(err); }, "Waiting for Windows Hello...");
        }
        public bool NeedsSecretKey()
        {
            try { return HasVault && !SnapMode && !SecretKey.HasFor(Vault.ReadFile(FinSettings.VaultPath)); } catch { return false; }
        }
        void Opened(Vault v, string how)
        {
            V = v; Used(); Log("unlocked (" + how + ")");
            Crash.Secrets = SimpleFin.Secrets(v.Data.SimpleFin == null ? null : v.Data.SimpleFin.AccessUrl);
            Bills.Roll(D, Today); RefreshSchedule();
            if (SweepReceipts()) try { V.Save(); } catch (Exception e) { Log("save failed: " + e.GetType().Name); }   // 1.6: receipt files left over from a crash, or 15 days gone
            PhoneCopySoon();   // 1.2: today's bills and balances for the phone
            CheckPhoneOutbox(null);   // 1.3: expenses the phone sent while this was locked
            Fire();
        }
        public void Lock(string why)
        {
            if (V == null) return;
            if (phoneTimer != null && phoneTimer.IsEnabled) { phoneTimer.Stop(); WritePhoneCopy(null); }   // 1.2: a change waiting for the phone goes out first
            V.Dispose(); V = null; Crash.Secrets = new string[0]; Log("locked (" + why + ")");
            if (main != null) main.LockedNow();
            Fire();
        }
        // saves the vault (atomic, .bak, a daily encrypted copy) and refreshes what the locked status may show: dates and counts only
        public string Save()
        {
            if (V == null) return "The vault is locked.";
            if (SnapMode) return null;
            try { SweepReceipts(); V.Save(); RefreshSchedule(); PhoneCopySoon(); Fire(); return null; }
            catch (Exception e) { Log("save failed: " + e.GetType().Name); return "Couldn't save: " + e.Message; }
        }
        void RefreshSchedule()
        {
            if (D == null || SnapMode) return;
            S.Upcoming = Bills.Schedule(D, Today);
            var newest = D.Imports.Where(i => i.Kind != "phone").Select(i => i.When).Where(w => !string.IsNullOrEmpty(w)).OrderBy(w => w).LastOrDefault();   // 1.3: expenses from the phone aren't a statement
            S.LastImport = newest == null ? null : newest.Substring(0, Math.Min(10, newest.Length));
            S.Save();
        }
        public void ChangePassword(string pw, Action<string> done)
        {
            var b = Encoding.UTF8.GetBytes(pw); var v = V;
            Run(() => { try { v.ChangePassword(b); return true; } finally { Gcm.Wipe(b); } }, (r, err) => { if (err == null && S.UseHello && V != null) { var k = V.DataKeyCopy(); try { Hello.Enable(k); } finally { Gcm.Wipe(k); } } if (err == null) PhoneCopySoon(); done(err); }, "Changing the master password...");
        }
        // ---------------- 1.2: the phone copy (PhoneCopy.cs) - rewritten a few seconds after the last change while it's on and unlocked
        DispatcherTimer phoneTimer; public bool PhoneCopyBusy;
        public bool PhoneCopyOn { get { return !string.IsNullOrEmpty(S.PhoneCopyFolder); } }
        public void PhoneCopySoon()
        {
            if (SnapMode || !PhoneCopyOn || V == null) return;
            if (phoneTimer == null) { phoneTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(4) }; phoneTimer.Tick += (s, e) => { phoneTimer.Stop(); WritePhoneCopy(null); }; }
            phoneTimer.Stop(); phoneTimer.Start();
        }
        // built here (one consistent moment of the vault, while it's unlocked), written to the folder on a background thread
        public void WritePhoneCopy(Action<string> done)
        {
            if (SnapMode || !PhoneCopyOn || V == null) { if (done != null) done(V == null ? "Unlock first." : "The phone copy is off."); return; }
            byte[] bytes;
            try { bytes = PhoneCopy.Build(V, Today, DateTime.Now); }
            catch (Exception e) { Log("phone copy failed: " + e.GetType().Name); if (done != null) done("Couldn't make the phone copy: " + e.Message); return; }
            var folder = S.PhoneCopyFolder; PhoneCopyBusy = true; var vid = V.VaultId;
            new Thread(() =>
            {
                string err = null;
                try { PhoneCopy.Write(folder, bytes); try { PhoneOutbox.EnsureFree(folder, vid, true); } catch { } }   // 1.3: and an outbox waiting for a phone, if there's none yet
                catch (Exception e) { err = e is IOException || e is UnauthorizedAccessException ? "Couldn't write the phone copy: " + e.Message : "Couldn't write the phone copy."; }
                ui.BeginInvoke(new Action(() =>
                {
                    PhoneCopyBusy = false;
                    if (S.PhoneCopyFolder == folder) { if (err == null) S.PhoneCopyWritten = DateTime.Now.ToString("s"); S.PhoneCopyProblem = err; S.Save(); }
                    Log(err == null ? "phone copy written" : "phone copy not written");
                    if (done != null) done(err); else if (main != null) main.Refresh();
                }));
            }) { IsBackground = true, Name = "phone copy" }.Start();
        }
        public void SetPhoneCopyFolder(string folder)
        {
            S.PhoneCopyFolder = string.IsNullOrWhiteSpace(folder) ? null : folder; S.PhoneCopyProblem = null; if (S.PhoneCopyFolder == null) S.PhoneCopyWritten = null;
            S.Save(); Log(S.PhoneCopyFolder == null ? "phone copy off" : "phone copy on");
            if (S.PhoneCopyFolder == null && phoneTimer != null) phoneTimer.Stop();
            if (S.PhoneCopyFolder == null) { S.PhoneCopyOld = null; S.PhoneCopyOldUntil = null; S.PhoneCopyMoved = null; S.Save(); }   // 1.4
            OutboxSeen = new List<PhoneOutbox.Status>(); OutboxBad = 0;
        }
        // ---------------- 1.3: expenses from the phone (PhoneOutbox.cs, PhoneExpenses.cs) - the outbox files in the phone copy folder are read
        // on unlock, every minute while unlocked, and on Check now; new records are merged here (only ever adding), then the vault is saved,
        // which writes a new phone copy that tells the phone what happened.
        DispatcherTimer outboxTimer; public bool OutboxBusy; public int OutboxBad; public string OutboxChecked;
        public List<PhoneOutbox.Status> OutboxSeen = new List<PhoneOutbox.Status>();
        public void CheckPhoneOutbox(Action<string> done)
        {
            if (SnapMode || !PhoneCopyOn || V == null) { if (done != null) done(V == null ? "Unlock first." : "The phone copy is off."); return; }
            if (outboxTimer == null) { outboxTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(60) }; outboxTimer.Tick += (s, e) => { if (V != null && PhoneCopyOn && !OutboxBusy) CheckPhoneOutbox(null); }; outboxTimer.Start(); }
            if (OutboxBusy) { if (done != null) done(null); return; }
            var folder = S.PhoneCopyFolder; var vid = V.VaultId; var hex = PhoneOutbox.Hex(vid); OutboxBusy = true; var old = OldPhoneFolder();
            new Thread(() =>
            {
                List<Tuple<PhoneOutbox.Status, PhoneOutbox.Parsed>> found, before = new List<Tuple<PhoneOutbox.Status, PhoneOutbox.Parsed>>();
                try { PhoneOutbox.EnsureFree(folder, vid, true); found = PhoneOutbox.Read(folder, hex); } catch { found = new List<Tuple<PhoneOutbox.Status, PhoneOutbox.Parsed>>(); }
                if (old != null) try { before = PhoneOutbox.Read(old, hex).Where(t => t.Item2 != null).ToList(); } catch { }   // 1.4: the folder before Change sync folder - read only
                ui.BeginInvoke(new Action(() =>
                {
                    OutboxBusy = false; OutboxSeen = found.Select(t => t.Item1).ToList(); OutboxChecked = DateTime.Now.ToString("s"); found = found.Concat(before).ToList();
                    string msg = null;
                    if (V != null && S.PhoneCopyFolder == folder && V.VaultId.SequenceEqual(vid))
                    {
                        var dk = V.DataKeyCopy(); byte[] key = null; PhoneExpenses.Outcome r;
                        try { key = PhoneExpenses.KeyFromDataKey(dk, vid); r = PhoneExpenses.Merge(D, key, hex, found.Select(t => t.Item2), Today, DateTime.Now); }
                        finally { Gcm.Wipe(dk); Gcm.Wipe(key); }
                        OutboxBad = r.Bad;
                        if (r.Changed)
                        {
                            Log("phone expenses: " + r.Added + " added, " + r.Held + " held, " + r.Refused + " refused");
                            msg = PhoneSaid(r); var e = Save(); if (e != null) msg = e;
                            if (done == null && msg != null) { if (main != null) Say(msg); else if (r.Added + r.Held > 0) Notify("Expenses from your phone", msg); }
                        }
                    }
                    if (done != null) done(msg); else if (main != null) main.Refresh();
                }));
            }) { IsBackground = true, Name = "phone outbox" }.Start();
        }
        // counts only (it may become a notification)
        static string PhoneSaid(PhoneExpenses.Outcome r)
        {
            var parts = new List<string>();
            if (r.Added > 0) parts.Add(r.Added + (r.Added == 1 ? " expense" : " expenses") + " from your phone added");
            if (r.Held > 0) parts.Add(r.Held + " held - " + (r.Held == 1 ? "it looks" : "they look") + " like one already here");
            if (r.Refused > 0) parts.Add(r.Refused + " couldn't be added");
            return parts.Count == 0 ? null : string.Join("; ", parts) + ". Settings > Phone copy shows them (and can undo).";
        }
        // Settings > Phone copy: one result (Undo / Add anyway / Dismiss), then saved like any change
        public string PhoneResultAction(PhoneResult r, string what)
        {
            if (V == null) return "Unlock first.";
            bool ok = what == "undo" ? PhoneExpenses.Undo(D, r) : what == "add" ? PhoneExpenses.AddAnyway(D, r, DateTime.Now) : what == "dismiss" && PhoneExpenses.Dismiss(r);
            if (!ok) return "That one has changed in the meantime.";
            return Save();
        }
        // "Another phone": a new empty outbox for a second phone (the first one keeps its own)
        public string NewOutbox()
        {
            if (V == null || !PhoneCopyOn) return null;
            try { return PhoneOutbox.EnsureFree(S.PhoneCopyFolder, V.VaultId, false); } catch { return null; }
        }
        public string ShowSecretKey() { if (V == null) return null; var k = V.CurrentSecretKey(); if (k == null) return null; try { return SecretKey.Format(k); } finally { Gcm.Wipe(k); } }
        public string SetHello(bool on)
        {
            if (!on) { Hello.Disable(); S.UseHello = false; S.Save(); return null; }
            if (V == null) return "Unlock first.";
            if (!Hello.Available()) return "Windows Hello isn't set up on this PC (Settings > Accounts > Sign-in options).";
            var k = V.DataKeyCopy(); try { Hello.Enable(k); } finally { Gcm.Wipe(k); }
            S.UseHello = true; S.Save(); return null;
        }
        // a slow step (Argon2id, the network) on a background thread; done runs on the UI thread with (result, error message)
        public void Run<T>(Func<T> work, Action<T, string> done, string busy)
        {
            if (SnapMode) { T r = default(T); string e = null; try { r = work(); } catch (Exception x) { e = x.Message; } done(r, e); return; }
            Busy = busy; if (main != null) main.Refresh();
            new Thread(() =>
            {
                T r = default(T); string e = null;
                try { r = work(); } catch (VaultException x) { e = x.Message; } catch (InvalidOperationException x) { e = x.Message; } catch (FormatException x) { e = x.Message; } catch (Exception x) { e = "Something went wrong: " + x.Message; }
                ui.BeginInvoke(new Action(() => { Busy = null; done(r, e); if (main != null) main.Refresh(); }));
            }) { IsBackground = true, Name = "work" }.Start();
        }

        // ---------------- SimpleFIN (optional)
        public void SetupSimpleFin(string token, Action<string> done)
        {
            if (V == null) { done("Unlock first."); return; }
            Run(() => SimpleFin.Claim(token), (url, err) =>
            {
                if (err != null) { done(err); return; }
                if (V == null) { done("The vault locked before the bank connection answered - set it up again."); return; }
                D.SimpleFin = new SimpleFinState { AccessUrl = url }; Crash.Secrets = SimpleFin.Secrets(url);
                Log("simplefin set up"); var e = Save(); done(e);
            }, "Claiming the SimpleFIN token...");
        }
        public void SyncSimpleFin(Action<string, string> done)
        {
            if (V == null || D.SimpleFin == null || string.IsNullOrEmpty(D.SimpleFin.AccessUrl)) { done(null, "Your bank connection isn't set up (Import page)."); return; }
            var url = D.SimpleFin.AccessUrl; var since = SimpleFin.Since(D);
            Run(() => SimpleFin.Fetch(url, since), (r, err) =>
            {
                if (V == null) { done(null, "The vault locked during the sync."); return; }
                if (err != null) { D.SimpleFin.LastError = err; Save(); done(null, err); return; }
                var msg = SimpleFin.Apply(D, r); Log("simplefin sync"); var e = Save(); done(msg, e);
            }, "Syncing with your bank...");
        }
        public void ForgetSimpleFin() { if (D == null) return; D.SimpleFin = null; Crash.Secrets = new string[0]; Save(); }

        // ---------------- window
        public void ShowMain(string page)
        {
            if (FinSettings.Headless || SnapMode) return;
            if (main == null) { ApplyAccent(); main = new MainWindow(this); }
            if (page != null) main.Show(page);
            main.Show(); if (main.WindowState == WindowState.Minimized) main.WindowState = WindowState.Normal; main.Activate();
        }
        public void MainClosed()
        {
            main = null;
            if (!S.TrayHintShown && !quitting) { S.TrayHintShown = true; S.Save(); Notify("Hallow Financials is still here", "It waits in the tray (it locks itself after " + S.AutoLockMinutes + " minutes). Right-click the icon to quit."); }
        }
        public void Quit()
        {
            if (quitting) return; quitting = true;
            Lock("quit");
            if (tray != null) { tray.Visible = false; tray.Dispose(); }
            WriteStatus(false);
            if (main != null) main.Exiting = true;
            Application.Current.Shutdown();
        }
        public void Say(string text) { if (main != null) main.Say(text); }

        // ---------------- bill reminders (dates only; never amounts, names or merchants in the note)
        public void Remind() { Remind(DateTime.Today); }
        public void Remind(DateTime today)
        {
            if (SnapMode || !S.Reminders) return;
            var due = Bills.ToRemind(S, today); if (due.Count == 0) return;
            foreach (var r in due) S.Notified.Add(r.Id + "|" + r.Due);
            S.Save();
            int soonest = due.Min(r => (int)(Dates.Parse(r.Due) - today).TotalDays);
            var text = due.Count == 1 ? "A bill is due " + When(soonest) + "." : due.Count + " bills are due in the next " + Math.Max(1, due.Max(r => (int)(Dates.Parse(r.Due) - today).TotalDays)) + " days.";
            Notify("Bill reminder", text + " Open Hallow Financials to see it - nothing is paid automatically.");
        }
        static string When(int days) { return days <= 0 ? "today" : days == 1 ? "tomorrow" : "in " + days + " days"; }

        // ---------------- tray, the Hallow icon (Hub hosts it), notifications, accent, updates, crash notice
        void SetupTray()
        {
            tray = new WF.NotifyIcon { Text = "Hallow Financials", Visible = true };
            try { tray.Icon = System.Drawing.Icon.ExtractAssociatedIcon(Assembly.GetExecutingAssembly().Location); } catch { tray.Icon = System.Drawing.SystemIcons.Application; }
            var menu = new WF.ContextMenuStrip();
            var open = new WF.ToolStripMenuItem("Open Hallow Financials"); open.Font = new System.Drawing.Font(open.Font, System.Drawing.FontStyle.Bold); open.Click += (s, e) => ShowMain(null); menu.Items.Add(open);
            foreach (var it in MenuItems().Cast<Dictionary<string, object>>())
            {
                var id = (string)it["id"]; if (id == "-") { menu.Items.Add(new WF.ToolStripSeparator()); continue; }
                var mi = new WF.ToolStripMenuItem((string)it["label"]); mi.Click += (s, e) => Invoke(id); menu.Items.Add(mi);
                if (id == "lock") menu.Opening += (s, e) => mi.Enabled = !Locked;
            }
            menu.Items.Add(new WF.ToolStripSeparator());
            var quit = new WF.ToolStripMenuItem("Quit"); quit.Click += (s, e) => Quit(); menu.Items.Add(quit);
            tray.ContextMenuStrip = menu;
            tray.MouseClick += (s, e) => { if (e.Button == WF.MouseButtons.Left) ShowMain(null); };
        }
        public void CheckHost()
        {
            if (tray == null) return;
            if (!S.UseHallowIcon) { SetHosted(false, false); return; }
            ThreadPool.QueueUserWorkItem(_ =>
            {
                bool on = false, lists = false;
                try { var r = Family.Send("Hub", "tray-host", 1500); if (r != null && r.StartsWith("ok {")) HubHosting(r.Substring(3), out on, out lists); } catch { }
                ui.BeginInvoke(new Action(() => SetHosted(on && S.UseHallowIcon, lists)));
            });
        }
        // Hub's "tray-host" answer: on = Hub's Hallow icon shows; lists = Hub's menu has this app ("apps" names it, or "generic":true)
        public static void HubHosting(string json, out bool on, out bool lists)
        {
            on = false; lists = false;
            try
            {
                var d = new System.Web.Script.Serialization.JavaScriptSerializer().Deserialize<Dictionary<string, object>>(json); object v;
                on = d != null && d.TryGetValue("on", out v) && v is bool && (bool)v;
                if (!on) return;
                if (d.TryGetValue("generic", out v) && v is bool && (bool)v) { lists = true; return; }
                if (d.TryGetValue("apps", out v) && v is System.Collections.IEnumerable && !(v is string))
                    foreach (var a in (System.Collections.IEnumerable)v) if (a is string && string.Equals((string)a, "Financials", StringComparison.OrdinalIgnoreCase)) lists = true;
            }
            catch { on = false; lists = false; }
        }
        void SetHosted(bool on, bool lists) { hubHosts = on; hubLists = on && lists; if (tray != null && !balloonOwn) tray.Visible = !hubLists; }
        public int Notifications;
        public void Notify(string title, string text)
        {
            Notifications++; Log("notify: " + title);
            if (FinSettings.TestDir != null) return;
            if (tray == null) return;
            if (!hubHosts) { tray.ShowBalloonTip(5000, title, text, WF.ToolTipIcon.None); return; }
            ThreadPool.QueueUserWorkItem(_ =>
            {
                if (Family.Error(Family.Send("Hub", "notify Financials\t" + title + "\t" + text, 2000), "no answer") == null) return;
                ui.BeginInvoke(new Action(() => { balloonOwn = true; tray.Visible = true; tray.ShowBalloonTip(5000, title, text, WF.ToolTipIcon.None); var t = new DispatcherTimer { Interval = TimeSpan.FromSeconds(7) }; t.Tick += (s, e) => { t.Stop(); balloonOwn = false; SetHosted(hubHosts, hubLists); }; t.Start(); }));
            });
        }
        public void ApplyAccent()
        {
            if (SnapMode) return;
            var a = Accent.Current(S.UseHallowAccent); var light = Look.Current(S);
            if (a == Program.AccentHex && light == Program.Light) return;
            Program.LoadTheme(Application.Current, S); Log("look: " + (Program.Light ? "light" : "dark"));
            if (main != null) { main.Rebuild(); Ui.TitleBar(main); }
        }
        public void SetLook(string look) { S.Look = look == "light" || look == "dark" ? look : "hallow"; S.Save(); ApplyAccent(); }
        GhRelease pending; public GhRelease PendingUpdate { get { return pending; } }
        public void CheckForUpdate(bool manual)
        {
            if (manual) Say("Checking for a newer Hallow Financials...");
            new Thread(() =>
            {
                var r = Updater.Latest();
                ui.BeginInvoke(new Action(() =>
                {
                    S.LastUpdateCheck = DateTime.Now.ToString("o"); S.Save();
                    if (r == null) { if (manual) Say("Couldn't reach the update server - try again later."); return; }
                    if (!Updater.IsNewer(r)) { if (manual) Say("You have the newest version (v" + Program.Version + ")."); return; }
                    pending = r; if (main != null) main.ShowUpdate("Update to v" + Updater.Ver(r.Version));
                    Say("Hallow Financials v" + Updater.Ver(r.Version) + " is out - click Update at the bottom left.");
                }));
            }) { IsBackground = true }.Start();
        }
        public void InstallUpdate()
        {
            if (pending == null) return;
            if (!Dialogs.Confirm(main, "Install Hallow Financials v" + Updater.Ver(pending.Version) + "?", "It downloads the new version, checks the file and puts the new version in place. Your vault and settings stay where they are.", "Update", false)) return;
            var r = pending; Say("Updating..."); Lock("update");
            new Thread(() => { var err = Updater.Install(r); ui.BeginInvoke(new Action(() => Say(err ?? "Installing the update..."))); }) { IsBackground = true }.Start();
        }
        void ShowCrashNotice()
        {
            var f = Crash.Last(); if (f == null) return;
            var name = Path.GetFileName(f); if (name == S.LastCrashShown) return;
            S.LastCrashShown = name; S.Save();
            CrashNotice.Make(f).Show();
        }
        const string RunName = "HallowFinancials";
        string RunFile { get { return Path.Combine(FinSettings.Dir, "test-autostart.txt"); } }
        public bool StartsWithWindows()
        {
            if (FinSettings.TestDir != null || SnapMode) return File.Exists(RunFile);
            try { using (var k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run")) return k != null && k.GetValue(RunName) != null; } catch { return false; }
        }
        public void SetStartWithWindows(bool on)
        {
            if (SnapMode) return;
            if (FinSettings.TestDir != null) { if (on) File.WriteAllText(RunFile, "\"HallowFinancials.exe\" --tray"); else if (File.Exists(RunFile)) File.Delete(RunFile); return; }
            try { using (var k = Registry.CurrentUser.CreateSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run")) { if (on) k.SetValue(RunName, "\"" + Assembly.GetExecutingAssembly().Location + "\" --tray"); else k.DeleteValue(RunName, false); } } catch { }
        }

        // ---------------- family link: status.json and the pipe. NEVER amounts, merchants, account or bill names.
        public Dictionary<string, object> StatusData(bool running)
        {
            var d = new Dictionary<string, object> { { "app", "Financials" }, { "version", Program.Version }, { "updated", Family.Time(DateTime.Now) }, { "running", running } };
            d["vault"] = HasVault; d["locked"] = Locked;
            d["lastImport"] = S.LastImport;
            d["billsDueSoon"] = Bills.CountDue(S.Upcoming, DateTime.Today, 7);
            d["reminders"] = S.Reminders; d["autoLockMinutes"] = S.AutoLockMinutes; d["hello"] = S.UseHello && Hello.Enabled;
            d["look"] = Program.Light ? "light" : "dark"; d["startsWithWindows"] = StartsWithWindows();
            d["lastCrash"] = Crash.LastTime() == null ? null : Family.Time(Crash.LastTime().Value);
            d["offsite"] = Offsite.Status(S, OffsiteReachable, PhoneCopyOn, DateTime.Now);   // 1.4: the off-PC backup contract (no paths or names)
            if (FinSettings.TestDir != null) { lock (log) d["log"] = log.ToArray(); d["notifications"] = Notifications; }
            return d;
        }
        public void WriteStatus(bool running = true) { if (!SnapMode) Family.WriteStatus(Family.Json(StatusData(running))); }
        string Command(string line)
        {
            int sp = line.IndexOf(' '); var cmd = sp < 0 ? line : line.Substring(0, sp); var arg = sp < 0 ? "" : line.Substring(sp + 1).Trim();
            switch (cmd)
            {
                case "ping": return "ok " + Family.Json(new Dictionary<string, object> { { "app", "Financials" }, { "version", Program.Version } });
                case "status": { var d = OnUiValue(() => StatusData(true)); if (d == null) return "error no answer in time"; Family.WriteStatus(Family.Json(d)); return "ok " + Family.Json(d); }
                case "open": if (arg.Trim().ToLowerInvariant() == "backup") return OnUi(() => { ShowMain("settings"); if (main != null) main.ShowBackup(); return "ok"; });   // 1.4: Hub's family checkup
                    return OnUi(() => { var p = arg.Length > 0 ? MainWindow.PageId(arg) : null; if (arg.Length > 0 && p == null) return "error no page called " + arg; ShowMain(p); return "ok"; });
                case "menu": return OnUi(() => "ok " + Family.Json(new Dictionary<string, object> { { "app", "Financials" }, { "items", MenuItems() } }));
                case "invoke": return OnUi(() => Invoke(arg));
                case "lock": return OnUi(() => { Lock("pipe"); return "ok"; });
                case "quit": new Thread(() => { Thread.Sleep(300); ui.BeginInvoke(new Action(Quit)); }) { IsBackground = true }.Start(); return "ok";
            }
            if (FinSettings.TestDir != null && cmd.StartsWith("test-")) return OnUi(() => TestCommand(cmd, arg));
            return "error unknown command";
        }
        string OnUi(Func<string> f)
        {
            string r = "error no answer in time";
            var op = ui.BeginInvoke(new Action(() => { try { r = f(); } catch (Exception e) { r = "error " + Family.OneLine(e.Message); } }));
            return op.Wait(TimeSpan.FromSeconds(5)) == DispatcherOperationStatus.Completed ? r : "error no answer in time";
        }
        T OnUiValue<T>(Func<T> f) where T : class
        {
            T r = null; var op = ui.BeginInvoke(new Action(() => { try { r = f(); } catch { } }));
            return op.Wait(TimeSpan.FromSeconds(5)) == DispatcherOperationStatus.Completed ? r : null;
        }
        public List<object> MenuItems()
        {
            return new List<object> {
                new Dictionary<string, object> { { "id", "overview" }, { "label", "Overview" } },
                new Dictionary<string, object> { { "id", "import" }, { "label", "Import a statement" } },
                new Dictionary<string, object> { { "id", "bills" }, { "label", "Bills and reminders" } },
                new Dictionary<string, object> { { "id", "subscriptions" }, { "label", "Subscriptions" } },
                new Dictionary<string, object> { { "id", "-" } },
                new Dictionary<string, object> { { "id", "lock" }, { "label", "Lock now" }, { "enabled", !Locked } } };
        }
        string Invoke(string id)
        {
            switch (id)
            {
                case "overview": case "import": case "bills": case "subscriptions": ShowMain(id); return "ok";
                case "lock": Lock("menu"); return "ok";
            }
            return "error unknown item";
        }
        // developer tests only (HALLOW_FIN_TESTDIR): no windows, a made-up vault in the test folder
        string TestCommand(string cmd, string arg)
        {
            switch (cmd)
            {
                case "test-fake":
                    {
                        // a vault with the made-up household, unlocked (low Argon2 settings - test only)
                        Vault.ArgonMemoryKiB = 1024; Vault.ArgonPasses = 1; Vault.ArgonLanes = 1;
                        byte[] sk; var v = Vault.Create(FinSettings.VaultPath, Encoding.UTF8.GetBytes("test password only"), out sk); Gcm.Wipe(sk);
                        v.Data = FakeHousehold.Make(DateTime.Today); v.Save(); Opened(v, "test"); return "ok";
                    }
                case "test-phone": SetPhoneCopyFolder(arg.Length == 0 ? null : arg); PhoneCopySoon(); return "ok";   // 1.2: the phone copy into a test folder
                case "test-save": return Save() ?? "ok";
                case "test-outbox": CheckPhoneOutbox(null); return "ok";   // 1.3: read the outboxes in the test folder now
                case "test-lock": Lock("test"); return "ok " + Locked;
                // 1.4: off-PC backup with stand-in drives (temp folders) - never the real devices
                case "test-drives": lock (Offsite.TestDrives) { Offsite.TestDrives.Clear(); foreach (var p in arg.Split(new[] { '|' }, StringSplitOptions.RemoveEmptyEntries)) { var eq = p.IndexOf('='); Offsite.TestDrives.Add(new Offsite.Drive { Id = p.Substring(0, eq), Root = p.Substring(eq + 1) }); } } return "ok";
                case "test-arrive": DeviceArrived(); return "ok";   // what the hidden window does when Windows says a drive arrived
                case "test-tick": OffsiteTick(false, null); return "ok";
                case "test-offsite":
                    {
                        var a = arg.Split(new[] { ' ' }, 2);
                        if (a[0] == "none") SetOffsite(null, null, null); else if (a[0] == "usb") SetOffsite("usb", "", a[1]); else SetOffsite(a[0], a[1], null);
                        OffsiteTick(true, null); return "ok";
                    }
                case "test-offsite-age": { S.OffsiteLast = DateTime.Now.AddDays(-int.Parse(arg)).ToString("s"); S.OffsiteLastTry = S.OffsiteLast; S.OffsiteReminded = null; S.Save(); OffsiteTick(false, null); return "ok"; }
                case "test-unlock":
                    {
                        try { Opened(Vault.Open(FinSettings.VaultPath, Encoding.UTF8.GetBytes(arg)), "test"); return "ok"; } catch (VaultException e) { return "error " + e.Message; }
                    }
                case "test-idle": lastUse = DateTime.Now.AddMinutes(-arg.Length - S.AutoLockMinutes); return "ok";
                case "test-remind": { S.Notified.Clear(); var before = Notifications; if (S.Upcoming.Count == 0) return "error no bills"; Remind(S.Upcoming.Min(r => Dates.Parse(r.Due)).AddDays(-1)); return "ok " + (Notifications - before); }
            }
            return "error unknown test command";
        }
    }
}
