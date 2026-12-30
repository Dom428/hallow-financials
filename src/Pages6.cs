// Hallow Financials 1.6 pages: receipts on the Transactions page (the card with a transaction's receipts, dropping files on a row, Undo) and
// your own exchange rates (Settings > Exchange rates, and the line that says what's converted wherever something is).
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace HallowFinancials
{
    public partial class Controller
    {
        // ---------------- 1.6: receipts (Receipts.cs)
        bool SweepReceipts(bool now = false)
        {
            if (SnapMode || V == null || string.IsNullOrEmpty(V.Path)) return false;
            try { return Receipts.Sweep(V.Data, Receipts.Dir(V.Path, V.VaultId), Today, now); } catch (Exception e) { Log("receipts clean-up failed: " + e.GetType().Name); return false; }
        }
        // reads, prepares and writes the files in the background, then notes them on the transaction and saves. done: what to say
        public void AddReceipts(Txn t, string[] files, Action<string> done)
        {
            if (V == null || SnapMode) { done("Unlock first."); return; }
            var vid = V.VaultId; var store = new Receipts.Store(V); long total = Receipts.Total(D); int have = Receipts.Count(t); var day = Today;
            Run(() =>
            {
                var added = new List<ReceiptRef>(); var says = new List<string>();
                try
                {
                    foreach (var f in files)
                    {
                        var name = Path.GetFileName(f);
                        try
                        {
                            var fi = new FileInfo(f); if (!fi.Exists) throw new ReceiptException("isn't a file.");
                            if (fi.Length > Receipts.MaxPictureFile) throw new ReceiptException("is too big (" + Receipts.Bytes2(fi.Length) + ").");
                            var p = Receipts.Prepare(File.ReadAllBytes(f), name);
                            var no = Receipts.NoRoom(total, have, p.Bytes.Length); if (no != null) { says.Add(name + " wasn't added: " + no); break; }
                            var r = Receipts.NewRef(p, day); store.Write(r, p.Bytes);
                            added.Add(r); total += p.Bytes.Length; have++; says.Add(name + " added (" + p.What + ").");
                        }
                        catch (ReceiptException e) { says.Add((e.Message.StartsWith("The ") ? "" : name + " ") + e.Message); }
                        catch (IOException e) { says.Add(name + " couldn't be read or kept: " + e.Message); }
                        catch (UnauthorizedAccessException e) { says.Add(name + " couldn't be read or kept: " + e.Message); }
                    }
                }
                finally { store.Dispose(); }
                return Tuple.Create(added, string.Join(" ", says));
            }, (r, err) =>
            {
                if (err != null) { done(err); return; }
                if (V == null || !V.VaultId.SequenceEqual(vid) || !D.Txns.Contains(t)) { done("Not added: the vault locked, or that transaction went, before it was finished."); return; }
                if (r.Item1.Count == 0) { done(r.Item2); return; }
                foreach (var x in r.Item1) Receipts.Attach(t, x);
                var e2 = Save(); if (e2 != null) { foreach (var x in r.Item1) Receipts.Remove(t, x); done(e2 + " The receipt wasn't added."); return; }
                Log("receipts added: " + r.Item1.Count); done(r.Item2);
            }, "Adding the receipt...");
        }
        public byte[] ReadReceipt(ReceiptRef r, out string error)
        {
            error = null; if (V == null) { error = "Unlock first."; return null; }
            try { using (var s = new Receipts.Store(V)) return s.Read(r); } catch (VaultException e) { error = e.Message; return null; }
        }
        // Settings: the removed ones that are still kept for Undo and the daily backups - deleted for good now
        public string DeleteRemovedReceipts() { if (Busy != null) return "Wait until it's finished with what it's doing."; SweepReceipts(true); return Save(); }
    }

    public partial class MainWindow
    {
        // ================= receipts
        Txn receiptTxn; ReceiptRef receiptShown; BitmapSource receiptPic; string receiptErr, receiptSaid; bool receiptBig, receiptOnly;   // the open card; receiptOnly: the "Has a receipt" filter
        Receipts.Undo receiptUndo; List<Txn> rowTxns = new List<Txn>();   // the transaction of each table row (dropping a file)
        public static Func<ReceiptRef, BitmapSource> SnapReceipt;   // --snap: a drawn receipt, never a file
        void ClearReceipts() { receiptTxn = null; receiptShown = null; receiptPic = null; receiptErr = null; receiptSaid = null; receiptBig = false; receiptOnly = false; receiptUndo = null; }
        void OpenReceipts(Txn t)
        {
            receiptTxn = t; receiptSaid = null; receiptBig = false; newTxn = false; splitTxn = null; splitRows = null;
            ShowReceipt(t.Receipts == null ? null : t.Receipts[0]); BuildPage();
        }
        void ShowReceipt(ReceiptRef r)
        {
            receiptShown = r; receiptPic = null; receiptErr = null; if (r == null) return;
            if (SnapReceipt != null) { receiptPic = SnapReceipt(r); if (receiptPic == null && r.Kind != "pdf") receiptErr = "This receipt's file is missing."; return; }
            var b = c.ReadReceipt(r, out receiptErr); if (b == null || r.Kind == "pdf") return;
            try { receiptPic = Receipts.Show(b); } catch (Exception) { receiptErr = "Windows can't show this picture - save a copy and open it in another app."; }
        }
        void AddReceipts(Txn t, string[] files)
        {
            if (Snap.On || files == null || files.Length == 0) return;
            c.AddReceipts(t, files, m =>
            {
                Say(m); if (c.Locked) return;
                receiptTxn = t; newTxn = false; splitTxn = null; splitRows = null; receiptUndo = null;
                ShowReceipt(t.Receipts == null ? null : t.Receipts[t.Receipts.Count - 1]); receiptSaid = m; BuildPage();
            });
        }
        FrameworkElement ReceiptCard()
        {
            var d = c.D; var t = receiptTxn; var a = d.AccountById(t.AccountId); var cur = a == null ? Home : a.Currency;
            var box = new StackPanel(); int n = Receipts.Count(t);
            var head = new DockPanel(); var close = Ui.Btn("Close", () => { receiptTxn = null; ShowReceipt(null); BuildPage(); }); close.VerticalAlignment = VerticalAlignment.Top; close.Margin = new Thickness(8, 0, 0, 0); DockPanel.SetDock(close, Dock.Right); head.Children.Add(close);
            var add = Ui.Btn("Add a receipt...", () =>
            {
                if (Snap.On) return;
                var dlg = new Microsoft.Win32.OpenFileDialog { Title = "Add a receipt", Multiselect = true, Filter = "Pictures and PDFs|*.jpg;*.jpeg;*.jfif;*.png;*.webp;*.pdf|All files|*.*" };
                if (dlg.ShowDialog(this) == true) AddReceipts(t, dlg.FileNames);
            }, true); add.VerticalAlignment = VerticalAlignment.Top; add.Margin = new Thickness(8, 0, 0, 0); DockPanel.SetDock(add, Dock.Right); head.Children.Add(add);
            var hp = new StackPanel(); var ht = Ui.T("Receipts for " + (t.Description.Length > 0 ? t.Description : "this transaction"), 14, true, null, 2); ht.TextWrapping = TextWrapping.NoWrap; ht.TextTrimming = TextTrimming.CharacterEllipsis; hp.Children.Add(ht);
            hp.Children.Add(Ui.Muted(Dates.Nice(t.Date) + " \u00B7 " + (a == null ? "?" : a.Name) + " \u00B7 " + Money.Fmt(t.Amount, cur), 11.5)); head.Children.Add(hp);
            box.Children.Add(head); box.Children.Add(new Border { Height = 10 });
            if (n > 0)
            {
                var g = new Grid { Margin = new Thickness(0, 0, 0, 8) }; g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(300) }); g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(14) }); g.ColumnDefinitions.Add(new ColumnDefinition());
                var list = new StackPanel();
                foreach (var r in t.Receipts)
                {
                    var rr = r; bool on = r == receiptShown;
                    var row = new StackPanel { Orientation = Orientation.Horizontal, Width = 278 };   // (the button centres its content)
                    var ic = Icons.Make(r.Kind == "pdf" ? "file-export" : "receipt", 13, Ui.R(on ? "Lilac" : "Muted")); ic.VerticalAlignment = VerticalAlignment.Center; ic.Margin = new Thickness(0, 0, 9, 0); row.Children.Add(ic);
                    var tx = new StackPanel(); tx.Children.Add(new TextBlock { Text = r.Name, MaxWidth = 235, TextTrimming = TextTrimming.CharacterEllipsis, FontWeight = on ? FontWeights.SemiBold : FontWeights.Normal, HorizontalAlignment = HorizontalAlignment.Left });
                    tx.Children.Add(Ui.Muted((r.Kind == "pdf" ? "PDF" : "Picture") + " \u00B7 " + Receipts.Bytes2(r.Size) + " \u00B7 added " + Dates.Nice(r.Added), 10.5)); row.Children.Add(tx);
                    var b = new Button { Style = Ui.S("Ghost"), Content = row, HorizontalContentAlignment = HorizontalAlignment.Left, HorizontalAlignment = HorizontalAlignment.Stretch, Padding = new Thickness(10, 6, 8, 6), Margin = new Thickness(0, 0, 0, 2), ToolTip = r.Name };
                    if (on) b.Background = Ui.R("RowHover");
                    AutomationName(b, (on ? "Shown: " : "Show ") + r.Name); b.Click += (s, e) => { ShowReceipt(rr); receiptSaid = null; BuildPage(); };
                    list.Children.Add(b);
                }
                g.Children.Add(new ScrollViewer { Content = list, MaxHeight = receiptBig ? 520 : 250, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
                var view = new StackPanel(); Grid.SetColumn(view, 2);
                var sh = receiptShown;
                if (sh != null)
                {
                    if (receiptErr != null) view.Children.Add(W.Note(receiptErr + " Everything else is fine. " + "It may still be in an off-PC backup or an encrypted backup (restoring one brings its receipts back), or remove it here.", "Amber", "AmberBg", "triangle-exclamation"));
                    else if (receiptPic != null)
                    {
                        var im = new Image { Source = receiptPic, Stretch = Stretch.Uniform, StretchDirection = StretchDirection.DownOnly, MaxHeight = receiptBig ? 480 : 210, HorizontalAlignment = HorizontalAlignment.Left };
                        RenderOptions.SetBitmapScalingMode(im, BitmapScalingMode.HighQuality); AutomationName(im, "Receipt picture " + sh.Name);
                        view.Children.Add(new Border { Child = im, HorizontalAlignment = HorizontalAlignment.Left, CornerRadius = new CornerRadius(9), BorderBrush = Ui.R("CardLine"), BorderThickness = new Thickness(1), Padding = new Thickness(1) });
                    }
                    else view.Children.Add(Ui.T("PDFs aren't shown here. Save a copy to open it in your PDF app.", 12.5, false, Ui.R("TextSoft"), 0));
                    var acts = new WrapPanel { Margin = new Thickness(-10, 8, 0, 0) };
                    if (receiptPic != null) acts.Children.Add(Ui.Ghost(receiptBig ? "Smaller" : "Larger", () => { receiptBig = !receiptBig; BuildPage(); }));
                    if (receiptErr == null || receiptPic != null) acts.Children.Add(Ui.Ghost("Save a copy...", () => SaveReceipt(sh), "Saves this receipt as an ordinary file (not encrypted) where you choose"));
                    acts.Children.Add(Ui.Ghost("Remove receipt", () =>
                    {
                        receiptUndo = Receipts.Remove(t, sh); ShowReceipt(t.Receipts == null ? null : t.Receipts[0]); receiptSaid = null; Save("Receipt removed.");
                    }));
                    view.Children.Add(acts);
                }
                g.Children.Add(view); box.Children.Add(g);
            }
            if (receiptSaid != null) box.Children.Add(Ui.T(receiptSaid, 12, false, Ui.R("TextSoft"), 6));
            box.Children.Add(Ui.Muted((n == 0 ? "No receipts yet: add one, or drop pictures (JPG, PNG, WebP) or PDFs here or on a transaction in the list. " : "You can also drop files here or on a transaction in the list. ")
                + "Kept encrypted beside your vault. Pictures are saved again without their location, camera and time details, and scaled down when they're over " + Receipts.MaxSide + " pixels; PDFs are kept exactly as they are, up to " + Receipts.Bytes2(Receipts.MaxFile) + ".", 11));
            var card = Ui.Card(box, 14); card.Margin = new Thickness(0, 0, 0, 10); card.Background = Ui.R("PanelHi"); DropFiles(card, e => t, null); return card;
        }
        void SaveReceipt(ReceiptRef r)
        {
            if (Snap.On) return;
            var dlg = new Microsoft.Win32.SaveFileDialog { Title = "Save a copy (not encrypted)", FileName = r.Name, Filter = r.Kind.ToUpperInvariant() + "|*." + r.Kind, DefaultExt = r.Kind, AddExtension = true };
            if (dlg.ShowDialog(this) != true) return;
            string e; var b = c.ReadReceipt(r, out e); if (b == null) { Say(e); return; }
            try { Vault.WriteAtomic(dlg.FileName, b, false); Say("Saved a copy. It's an ordinary file - anyone who gets it can open it."); } catch (Exception x) { Say("Couldn't save the copy: " + x.Message); }
        }
        FrameworkElement ReceiptUndoBar()
        {
            var u = receiptUndo; var dp = new DockPanel();
            var row = new StackPanel { Orientation = Orientation.Horizontal }; DockPanel.SetDock(row, Dock.Right);
            row.Children.Add(Ui.Btn("Undo", () => { var ok = Receipts.Restore(c.D, u); receiptUndo = null; if (!ok) { Say("That transaction isn't here any more."); BuildPage(); return; } if (receiptTxn == u.Txn) ShowReceipt(u.Ref); Save("The receipt is back."); }, true));
            row.Children.Add(Ui.Btn("Done", () => { receiptUndo = null; BuildPage(); }));
            dp.Children.Add(row);
            dp.Children.Add(new TextBlock { Text = "Removed " + u.Ref.Name + " from " + u.Txn.Description + ". Its encrypted file is deleted for good after " + Receipts.KeepDays + " days.", TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center });
            return new Border { Background = Ui.R("LilacBg"), CornerRadius = new CornerRadius(12), Padding = new Thickness(12, 8, 8, 8), Margin = new Thickness(0, 0, 0, 10), Child = dp };
        }
        // the paperclip in a row: with the number of receipts, or a faint one to add the first
        Button Paperclip(Txn t)
        {
            int n = Receipts.Count(t);
            var p = new StackPanel { Orientation = Orientation.Horizontal, Opacity = n > 0 ? 1 : 0.35 };
            p.Children.Add(Icons.Make("paperclip", 13, Ui.R(n > 0 ? "Lilac" : "Muted")));
            if (n > 1) p.Children.Add(new TextBlock { Text = n.ToString(), FontSize = 11, FontFamily = Ui.Mono, Margin = new Thickness(5, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center });
            var b = new Button { Style = Ui.S("Ghost"), Content = p, Padding = new Thickness(7, 4, 7, 4), HorizontalAlignment = HorizontalAlignment.Left, ToolTip = n == 0 ? "Add a receipt" : n == 1 ? "1 receipt" : n + " receipts" };
            AutomationName(b, (n == 0 ? "Add a receipt to " : n == 1 ? "1 receipt on " : n + " receipts on ") + t.Description);
            b.Click += (s, e) => OpenReceipts(t); return b;
        }
        // files dropped on `el` go to the transaction `which` says (null = nowhere); over: called with it while dragging, null when it leaves
        void DropFiles(FrameworkElement el, Func<DragEventArgs, Txn> which, Action<DragEventArgs> over)
        {
            el.AllowDrop = true;
            DragEventHandler move = (s, e) => { var ok = e.Data.GetDataPresent(DataFormats.FileDrop) && c.Busy == null && which(e) != null; e.Effects = ok ? DragDropEffects.Copy : DragDropEffects.None; e.Handled = true; if (over != null) over(ok ? e : null); };
            el.DragEnter += move; el.DragOver += move; el.DragLeave += (s, e) => { if (over != null) over(null); };
            el.Drop += (s, e) =>
            {
                e.Handled = true; if (over != null) over(null); var t = c.Busy == null ? which(e) : null; if (t == null || !e.Data.GetDataPresent(DataFormats.FileDrop)) return;
                var files = e.Data.GetData(DataFormats.FileDrop) as string[]; Dispatcher.BeginInvoke(new Action(() => AddReceipts(t, files)));
            };
        }
        // the table: which row is under the mouse (row 0 is the header)
        static int RowAt(Grid table, double y)
        {
            for (int i = 0; i < table.RowDefinitions.Count; i++) { y -= table.RowDefinitions[i].ActualHeight; if (y < 0) return i - 1; }
            return -1;
        }
        void DropOnRows(Grid table)
        {
            Border lit = null;
            Func<DragEventArgs, int> at = e => { var i = RowAt(table, e.GetPosition(table).Y); return i >= 0 && i < rowTxns.Count ? i : -1; };
            table.Background = Brushes.Transparent;
            DropFiles(table, e => { var i = at(e); return i < 0 ? null : rowTxns[i]; }, e =>
            {
                if (lit != null) { lit.Background = Brushes.Transparent; lit = null; } if (e == null) return;
                var r = at(e) + 1; lit = table.Children.OfType<Border>().FirstOrDefault(b => Grid.GetRow(b) == r && Grid.GetColumnSpan(b) > 1); if (lit != null) lit.Background = Ui.R("LilacBg");
            });
        }
        void ReceiptsSettings(StackPanel p)
        {
            var d = c.D; var n = Receipts.All(d).Count();
            p.Children.Add(Ui.Muted("Receipts you add on the Transactions page are kept as separate encrypted files beside the vault, with the same key. The off-PC backup and the encrypted backup include them; the phone copy only says how many there are.", 11.5, 8));
            p.Children.Add(Ui.T(n == 0 ? "No receipts yet." : n + " receipt" + (n == 1 ? "" : "s") + ", " + Receipts.Bytes2(Receipts.Total(d)) + " of at most " + Receipts.Bytes2(Receipts.MaxTotal) + ".", 12, false, Ui.R("TextSoft"), 4));
            int g = d.ReceiptsGone.Count; if (g == 0) return;
            p.Children.Add(Ui.Muted(g + " removed one" + (g == 1 ? " is" : "s are") + " still kept (encrypted) so Undo and the daily backups work - deleted " + Receipts.KeepDays + " days after it was removed.", 11.5, 6));
            var del = Ui.Ghost("Delete them now", () =>
            {
                if (Snap.On || !Dialogs.Confirm(this, "Delete " + g + " removed receipt" + (g == 1 ? "" : "s") + " for good?", "This can't be undone. A backup from before they were removed will show them as missing (copies already in an off-PC backup stay there).", "Delete", true)) return;
                receiptUndo = null; Say(c.DeleteRemovedReceipts() ?? "Deleted."); BuildPage();
            }); del.HorizontalAlignment = HorizontalAlignment.Left; del.Margin = new Thickness(-10, 0, 0, 0); p.Children.Add(del);
        }

        // ================= your own exchange rates
        // what's converted, at what rate - on every page where something is - and the hint when a rate is old
        void ConvertedLine(Panel sp, double top = 0)
        {
            var n = Rates.Note(c.D); if (n == null) return;
            var l = Ui.Muted(n, 11.5, 0); l.Margin = new Thickness(0, top, 0, 4); sp.Children.Add(l);
            var o = Rates.OldNote(c.D, c.Today); if (o != null) sp.Children.Add(Ui.T(o, 11.5, false, Ui.R("Amber"), 4));
            sp.Children.Add(new Border { Height = 8 });
        }
        // an amount with, under it, what it comes to in the home currency
        FrameworkElement Balance(Account a, double size)
        {
            var bal = Balances.Now(c.D, a); var m = W.MoneyText(bal, a.Currency, size, false); var r = Rates.For(c.D, a.Currency); if (r == null) return m;
            var sp = new StackPanel { HorizontalAlignment = HorizontalAlignment.Right }; sp.Children.Add(m);
            var x = Ui.Muted("converted " + Money.Fmt(Rates.Convert(bal, r), Home), 10.5); x.HorizontalAlignment = HorizontalAlignment.Right; x.ToolTip = Rates.Label(r); sp.Children.Add(x); return sp;
        }
        void RatesSettings(StackPanel p)
        {
            var d = c.D; var curs = Rates.Currencies(d);
            p.Children.Add(Ui.Muted("Type what one unit of another currency is worth in " + Home + " and accounts in it count in net worth, spending, budgets, insights and the forecast, always marked as converted. Hallow Financials never looks a rate up. The amounts themselves never change, and earlier months use the same rate. Without a rate those accounts are listed but not added.", 11.5, 8));
            if (curs.Count == 0) { p.Children.Add(Ui.T("All your accounts are in " + Home + " - nothing to convert.", 12, false, Ui.R("TextSoft"), 0)); return; }
            foreach (var cur in curs)
            {
                var cc = cur; var r = Rates.For(d, cur); var row = new WrapPanel();
                var rate = Ui.Field(r == null ? "" : Rates.Num(r.Rate), 120); row.Children.Add(Pad(W.Labeled("1 " + cur + " in " + Home, rate, 4)));
                System.Windows.Automation.AutomationProperties.SetName(rate, "Rate: 1 " + cur + " in " + Home);
                var date = Ui.Field(Dates.Str(c.Today), 120); if (r != null) date.Text = r.Date; row.Children.Add(Pad(W.Labeled("From (yyyy-mm-dd)", date, 4)));
                System.Windows.Automation.AutomationProperties.SetName(date, "Date of the " + cur + " rate");
                var acts = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 0, 0, 12) };
                acts.Children.Add(Ui.Btn("Set", () =>
                {
                    var was = Rates.For(d, cc); var dt = date.Text; if (was != null && dt.Trim() == was.Date && rate.Text.Trim() != Rates.Num(was.Rate)) dt = Dates.Str(c.Today);   // a new number with the old date still there: it's from today
                    var e = Rates.Set(d, cc, rate.Text, dt, c.Today); if (e != null) { Say(e); return; }
                    Save(Rates.Label(Rates.For(d, cc)) + " - " + Money.Fmt(100m, cc) + " counts as " + Money.Fmt(Rates.Convert(100m, Rates.For(d, cc)), Home) + ".");
                }));
                if (r != null) acts.Children.Add(Ui.Ghost("Remove the rate", () => { Rates.Remove(d, cc); Save(cc + " accounts are listed but not added again."); }));
                row.Children.Add(acts); p.Children.Add(row);
                if (r != null)
                {
                    int age = Rates.Age(r, c.Today);
                    p.Children.Add(Ui.T(Rates.Label(r) + ": " + Money.Fmt(100m, cur) + " counts as " + Money.Fmt(Rates.Convert(100m, r), Home) + (age > Rates.OldDays ? (age == int.MaxValue ? ". It has no date" : ". It's " + age + " days old") + " - type a newer one when you like." : "."), 11.5, false, Ui.R(age > Rates.OldDays ? "Amber" : "Muted"), 10));
                }
            }
            p.Children.Add(Ui.Muted("Money you move between accounts in different currencies isn't paired by itself: put both sides in the Transfers category so they don't count as spending and income.", 11.5, 0));
        }
    }
}
