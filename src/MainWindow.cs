// Hallow Financials main window: the lock screen while locked (create the vault, unlock, the Emergency Kit), otherwise (v1.7) the
// pages as icons in a slim bar on the left, the open page and a slim status bar. Any click or key counts as "in use" for auto-lock. The pages are in Pages*.cs.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Threading;

namespace HallowFinancials
{
    public partial class MainWindow : Window
    {
        readonly Controller c;
        string page = "overview";
        readonly Dictionary<string, RailButton> nav = new Dictionary<string, RailButton>();
        Border content; TextBlock sayText; Button updateBtn; DispatcherTimer sayTimer;
        public bool Exiting;
        string kit;                 // the new Secret Key, shown once after the vault is made
        string lockError;
        public static readonly string[][] Pages = {
            new[] { "overview", "Overview", "house" }, new[] { "accounts", "Accounts", "building-columns" }, new[] { "transactions", "Transactions", "list" },
            new[] { "import", "Import", "file-import" }, new[] { "insights", "Insights", "chart-pie" }, new[] { "budgets", "Budgets", "piggy-bank" },
            new[] { "subscriptions", "Subscriptions", "repeat" }, new[] { "bills", "Bills", "calendar-days" }, new[] { "networth", "Net worth", "chart-line" },
            new[] { "forecast", "Cash-flow forecast", "arrow-trend-up" }, new[] { "gamer", "Gamer view", "gamepad" }, new[] { "rules", "Categories & rules", "tags" },
            new[] { "settings", "Settings", "gear" } };
        public static string PageId(string s)
        {
            var v = (s ?? "").Trim().ToLowerInvariant();
            if (v == "subs") v = "subscriptions"; if (v == "net-worth" || v == "networth") v = "networth"; if (v == "games" || v == "gaming") v = "gamer"; if (v == "categories") v = "rules"; if (v == "home") v = "overview";
            return Pages.Any(p => p[0] == v) ? v : null;
        }

        public MainWindow(Controller controller)
        {
            c = controller;
            Ui.Dress(this, "Hallow Financials", 1364);
            SizeToContent = SizeToContent.Manual; Height = 820; MinWidth = 1104; MinHeight = 620;   // 1.7: 64 wider for the icon bar, so the pages keep their room
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            Rebuild();
            Action changed = () => Dispatcher.BeginInvoke(new Action(() => { if (!Exiting) Refresh(); }));
            c.Changed += changed;
            Closed += (s, e) => { c.Changed -= changed; c.MainClosed(); };
            PreviewMouseDown += (s, e) => c.Used(); PreviewKeyDown += (s, e) => c.Used();
        }
        bool wasLocked;
        RailButton settingsBtn;
        public void Rebuild()
        {
            Ui.Restyle(this); wasLocked = c.Locked;
            if (c.Locked && kit == null) { Content = LockScreen(); return; }
            if (kit != null) { Content = KitScreen(); return; }
            var root = new DockPanel();
            // v1.7 (the Graphite look): every page is an icon in the bar on the left (Rail.cs), with Lock now and Settings at its bottom
            var rail = new Rail(Ui.AppIcon(), "Hallow Financials"); DockPanel.SetDock(rail, Dock.Left); root.Children.Add(rail);
            nav.Clear();
            foreach (var p in Pages)
            {
                var id = p[0]; if (id == "settings") continue;
                var b = new RailButton(p[1], p[2], p[1]);
                b.Click += (s, e) => Show(id);
                rail.Pages.Children.Add(b); nav[id] = b;
            }
            var lk = new RailButton("Lock now", "lock", "Lock now (Hallow Financials also locks itself after " + c.S.AutoLockMinutes + " minutes)");
            lk.Click += (s, e) => { lk.IsChecked = false; c.Lock("button"); };
            rail.End.Children.Add(lk);
            settingsBtn = new RailButton("Settings", "gear", "Settings");
            settingsBtn.Click += (s, e) => Show("settings");
            rail.End.Children.Add(settingsBtn);
            // the slim status bar: messages on the left, the lock state and version (and a waiting update) on the right
            var bar = new DockPanel { Height = 34 };
            updateBtn = Ui.Btn("Update", () => c.InstallUpdate(), true); updateBtn.Visibility = c.PendingUpdate == null ? Visibility.Collapsed : Visibility.Visible;
            updateBtn.Margin = new Thickness(0, 0, 14, 0); updateBtn.Padding = new Thickness(12, 4, 12, 4); updateBtn.VerticalAlignment = VerticalAlignment.Center;
            if (c.PendingUpdate != null) updateBtn.Content = "Update to v" + Updater.Ver(c.PendingUpdate.Version);
            DockPanel.SetDock(updateBtn, Dock.Right); bar.Children.Add(updateBtn);
            var lockInfo = new TextBlock { FontSize = 11.5, Foreground = Ui.R("Muted"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 24, 0),
                Text = "Unlocked · auto-lock " + c.S.AutoLockMinutes + " min · v" + Program.Version + " · encrypted, nothing leaves this PC" };
            var lockDot = new System.Windows.Shapes.Ellipse { Width = 7, Height = 7, Fill = Ui.R("Green"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 7, 0) };
            var lockRow = new StackPanel { Orientation = Orientation.Horizontal }; lockRow.Children.Add(lockDot); lockRow.Children.Add(lockInfo);
            DockPanel.SetDock(lockRow, Dock.Right); bar.Children.Add(lockRow);
            sayText = new TextBlock { FontSize = 12, Foreground = Ui.R("TextSoft"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(24, 0, 12, 0), TextTrimming = TextTrimming.CharacterEllipsis };
            bar.Children.Add(sayText);
            DockPanel.SetDock(bar, Dock.Bottom); root.Children.Add(bar);
            content = new Border(); root.Children.Add(content);
            Content = root;
            Show(page);
        }
        public void ShowUpdate(string label) { if (updateBtn == null) return; updateBtn.Content = label; updateBtn.Visibility = Visibility.Visible; }
        public void Say(string text)
        {
            if (sayText == null) return; sayText.Text = text ?? "";
            if (sayTimer != null) sayTimer.Stop();
            sayTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(12) }; sayTimer.Tick += (s, e) => { sayTimer.Stop(); if (sayText != null) sayText.Text = ""; }; sayTimer.Start();
        }
        public void LockedNow() { kit = null; ResetPageState(); Rebuild(); }
        public void Show(string id)
        {
            id = PageId(id) ?? "overview"; page = id;
            if (c.Locked || content == null) return;
            foreach (var kv in nav) kv.Value.IsChecked = kv.Key == id;
            if (settingsBtn != null) settingsBtn.IsChecked = id == "settings";
            BuildPage();
        }
        public void Refresh()
        {
            if (c.Locked != wasLocked || (c.Locked && kit == null)) { Rebuild(); return; }
            if (!c.Locked && content != null && c.Busy == null) BuildPage();
        }
        void BuildPage()
        {
            if (c.D == null) return;
            FrameworkElement el;
            switch (page)
            {
                case "accounts": el = AccountsPage(); break;
                case "transactions": el = TransactionsPage(); break;
                case "import": el = ImportPage(); break;
                case "insights": el = InsightsPage(); break;
                case "budgets": el = BudgetsPage(); break;
                case "subscriptions": el = SubscriptionsPage(); break;
                case "bills": el = BillsPage(); break;
                case "networth": el = NetWorthPage(); break;
                case "forecast": el = ForecastPage(); break;
                case "gamer": el = GamerPage(); break;
                case "rules": el = RulesPage(); break;
                case "settings": el = SettingsPage(); break;
                default: el = OverviewPage(); break;
            }
            content.Child = el;
        }
        // a page with padding that scrolls
        static FrameworkElement Wrap(UIElement inner) { var sv = W.Scroll(new Border { Padding = new Thickness(24, 18, 24, 24), Child = inner }); return sv; }
        void Save(string ok) { var e = c.Save(); Say(e ?? ok); BuildPage(); }

        // ================= the lock screen
        FrameworkElement LockScreen()
        {
            var g = new Grid(); g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) }); g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.1, GridUnitType.Star) });
            var left = new Border { Background = Ui.R("Side") };
            var lp = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(48, 0, 40, 0) };
            lp.Children.Add(Ui.Header("Hallow Financials", 26));
            lp.Children.Add(Ui.T("Private personal finance on your PC", 15, false, Ui.R("TextSoft"), 22));
            foreach (var line in new[] {
                new[] { "lock", "Everything is in one encrypted vault on this PC: your master password plus a Secret Key, Argon2id and AES-256-GCM." },
                new[] { "file-import", "Import CSV, OFX or QFX statements from your bank - no bank passwords, ever. Syncing through a bank connection is optional and off until you set it up." },
                new[] { "chart-pie", "Spending by category, budgets, subscriptions, bills, net worth, a cash-flow estimate and a Gamer view." },
                new[] { "ban", "It never moves money, never pays anything and never tells you what to buy or sell." } })
            {
                var dp = new DockPanel { Margin = new Thickness(0, 0, 0, 12) };
                var ic = Icons.Make(line[0], 15, Ui.R("Lilac")); ic.Margin = new Thickness(0, 2, 12, 0); ic.VerticalAlignment = VerticalAlignment.Top; dp.Children.Add(ic);
                dp.Children.Add(Ui.T(line[1], 12.5, false, Ui.R("TextSoft")));
                lp.Children.Add(dp);
            }
            left.Child = lp; g.Children.Add(left);
            var card = new StackPanel { Width = 380, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center };
            var err = new TextBlock { Foreground = Ui.R("Red"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 0), Text = lockError ?? "" };
            var busy = Ui.Muted(c.Busy ?? "", 12); busy.Margin = new Thickness(0, 8, 0, 0);
            if (!c.HasVault)
            {
                card.Children.Add(Ui.T("Create your vault", 20, true, null, 4));
                card.Children.Add(Ui.Muted("Pick a master password you'll remember - it can't be recovered. Hallow Financials also makes a Secret Key for you to keep safe.", 12.5, 16));
                var p1 = W.Pass(380); var p2 = W.Pass(380);
                card.Children.Add(W.Labeled("Master password (at least 10 characters)", p1)); card.Children.Add(W.Labeled("Type it again", p2));
                var go = Ui.Btn("Create vault", null, true); go.HorizontalAlignment = HorizontalAlignment.Left;
                go.Click += (s, e) =>
                {
                    var prob = Controller.PasswordProblem(p1.Password, p2.Password); if (prob != null) { err.Text = prob; return; }
                    err.Text = ""; go.IsEnabled = false;
                    c.CreateVault(p1.Password, (key, e2) => { go.IsEnabled = true; if (e2 != null) { lockError = e2; Rebuild(); return; } lockError = null; kit = key; Rebuild(); });
                    p1.Clear(); p2.Clear();
                };
                card.Children.Add(go);
                // 1.4: a new or rebuilt PC - put a backup of your vault (an off-PC copy) in place, then unlock it with its password and Secret Key
                var rs = Ui.Ghost("Restore from a backup...", () =>
                {
                    if (Snap.On) return;
                    var dlg = new Microsoft.Win32.OpenFileDialog { Title = "Restore from a backup", Filter = "Hallow Financials vault backups|*.hfvault|All files|*.*" };
                    if (dlg.ShowDialog(this) != true) return;
                    var e2 = c.PlaceBackup(dlg.FileName); lockError = e2; if (e2 != null) err.Text = e2; else Rebuild();
                }, "Already have a vault backup (from a USB drive, a NAS or another folder)? Use it here, then unlock it with its master password and Secret Key.");
                rs.HorizontalAlignment = HorizontalAlignment.Left; rs.Margin = new Thickness(-10, 10, 0, 0);   // the text lines up with the fields
                card.Children.Add(rs);
            }
            else
            {
                card.Children.Add(Ui.T("Unlock", 20, true, null, 4));
                card.Children.Add(Ui.Muted("Your vault is locked. It locks itself after " + c.S.AutoLockMinutes + " minutes without use, and when Windows locks or sleeps.", 12.5, 16));
                var p = W.Pass(380); card.Children.Add(W.Labeled("Master password", p));
                TextBox skBox = null;
                if (c.NeedsSecretKey())
                {
                    skBox = Ui.Field("", 380); card.Children.Add(W.Labeled("Secret Key (from your Emergency Kit - this PC doesn't have it yet)", skBox));
                }
                var btns = new WrapPanel();
                var go = Ui.Btn("Unlock", null, true);
                Action unlock = () =>
                {
                    if (p.Password.Length == 0) { err.Text = "Type your master password."; return; }
                    err.Text = ""; go.IsEnabled = false;
                    c.Unlock(p.Password, skBox == null ? null : skBox.Text, e2 => { go.IsEnabled = true; lockError = e2; if (e2 != null) { err.Text = e2; p.Clear(); p.Focus(); } });
                };
                go.Click += (s, e) => unlock();
                p.KeyDown += (s, e) => { if (e.Key == Key.Enter) unlock(); };
                btns.Children.Add(go);
                if (c.S.UseHello && (Hello.Enabled || Snap.On)) btns.Children.Add(Ui.Btn("Windows Hello", () => c.UnlockHello(e2 => { lockError = e2; if (e2 != null) err.Text = e2; })));
                card.Children.Add(btns);
                Loaded += (s, e) => p.Focus();
            }
            card.Children.Add(err); card.Children.Add(busy);
            var wrap = new Border { Child = card }; Grid.SetColumn(wrap, 1); g.Children.Add(wrap);
            return g;
        }
        FrameworkElement KitScreen()
        {
            var sp = new StackPanel { Width = 560, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center };
            sp.Children.Add(Ui.Header("Hallow Financials", 20)); sp.Children.Add(new Border { Height = 18 });
            sp.Children.Add(Ui.T("Your Emergency Kit", 20, true, null, 6));
            sp.Children.Add(Ui.Muted("This is your Secret Key. Together with your master password it opens your vault - on this PC it's remembered for you, but you need it to open a backup or move to a new PC. Write it down or print it and keep it somewhere safe. It's shown here once (Settings can show it again while unlocked).", 12.5, 14));
            var key = new TextBox { Text = kit, IsReadOnly = true, Style = Ui.S("Field"), FontFamily = Ui.Code, FontSize = 18, HorizontalContentAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 0, 0, 12) };
            sp.Children.Add(key);
            sp.Children.Add(W.Note("Hallow Financials can't recover a forgotten master password or a lost Secret Key - nobody can. That's what keeps your data private."));
            var row = new WrapPanel();
            row.Children.Add(Ui.Btn("Copy", () => { try { if (!Snap.On) Clipboard.SetText(kit); Say("Copied - paste it somewhere safe, then clear your clipboard."); } catch { } }));
            row.Children.Add(Ui.Btn("I've saved it - continue", () => { kit = null; page = "accounts"; Rebuild(); }, true));
            sp.Children.Add(row);
            return sp;
        }
    }
}
