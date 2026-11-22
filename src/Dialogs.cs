// Hallow Financials - the few small dialogs (a question before deleting or replacing anything, a message) and the crash notice. Each is
// a Window built in code that follows light / dark; everything else happens inside the main window.
using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;

namespace HallowFinancials
{
    public static class Dialogs
    {
        static Window Make(string title, double width)
        {
            var w = new Window(); Ui.Dress(w, title, width);
            w.ResizeMode = ResizeMode.NoResize; w.ShowInTaskbar = false; w.WindowStartupLocation = WindowStartupLocation.CenterScreen;
            return w;
        }
        static void Own(Window w, Window owner) { if (owner != null && owner.IsVisible) { w.Owner = owner; w.WindowStartupLocation = WindowStartupLocation.CenterOwner; } }
        public static Window ConfirmWindow(string title, string text, string okLabel, bool danger, Action<bool> done)
        {
            var w = Make("Hallow Financials", 460); var sp = new StackPanel { Margin = new Thickness(22, 18, 22, 18) }; w.Content = sp;
            sp.Children.Add(Ui.T(title, 15, true, null, 6)); sp.Children.Add(Ui.Muted(text, 12.5));
            var row = new WrapPanel { Margin = new Thickness(0, 16, 0, 0), HorizontalAlignment = HorizontalAlignment.Right }; sp.Children.Add(row);
            bool answer = false;
            row.Children.Add(Ui.Btn("Cancel", () => w.Close()));
            var ok = danger ? Ui.Danger(okLabel, () => { answer = true; w.Close(); }) : Ui.Btn(okLabel, () => { answer = true; w.Close(); }, true); ok.Margin = new Thickness(0); ok.MinWidth = 90;
            row.Children.Add(ok);
            w.Closed += (s, e) => { if (done != null) done(answer); };
            w.Loaded += (s, e) => ((Button)row.Children[0]).Focus();   // Cancel has the focus: Enter never deletes anything by accident
            return w;
        }
        public static bool Confirm(Window owner, string title, string text, string okLabel, bool danger)
        {
            bool r = false; var w = ConfirmWindow(title, text, okLabel, danger, a => r = a); Own(w, owner); w.ShowDialog(); return r;
        }
        public static Window InfoWindow(string title, string text)
        {
            var w = Make("Hallow Financials", 460); var sp = new StackPanel { Margin = new Thickness(22, 18, 22, 18) }; w.Content = sp;
            sp.Children.Add(Ui.T(title, 15, true, null, 6)); sp.Children.Add(Ui.Muted(text, 12.5));
            var ok = Ui.Btn("OK", () => w.Close(), true); ok.HorizontalAlignment = HorizontalAlignment.Right; ok.Margin = new Thickness(0, 16, 0, 0); ok.MinWidth = 80; sp.Children.Add(ok);
            return w;
        }
        public static void Info(Window owner, string title, string text) { var w = InfoWindow(title, text); Own(w, owner); w.ShowDialog(); }
    }

    public static class CrashNotice
    {
        public static Window Make(string file)
        {
            var w = new Window(); Ui.Dress(w, "Hallow Financials", 440);
            w.ResizeMode = ResizeMode.NoResize; w.WindowStartupLocation = WindowStartupLocation.CenterScreen;
            var sp = new StackPanel { Margin = new Thickness(22, 18, 22, 18) };
            sp.Children.Add(Ui.T("Hallow Financials closed unexpectedly last time", 15, true, null, 6));
            DateTime when = DateTime.Now; try { if (File.Exists(file)) when = File.GetLastWriteTime(file); } catch { }
            sp.Children.Add(Ui.Muted("On " + when.ToString("d MMM yyyy, HH:mm") + ". A report was saved on this PC (no amounts, merchants or account details are in it) - nothing was sent anywhere.", 12.5, 14));
            var row = new WrapPanel();
            row.Children.Add(Ui.Btn("Show details", () => { try { System.Diagnostics.Process.Start("notepad.exe", "\"" + file + "\""); } catch { } }));
            row.Children.Add(Ui.Btn("Open folder", () => { try { System.Diagnostics.Process.Start("explorer.exe", "/select,\"" + file + "\""); } catch { } }));
            var ok = Ui.Btn("OK", () => w.Close(), true); ok.MinWidth = 70; row.Children.Add(ok);
            sp.Children.Add(row); w.Content = sp;
            return w;
        }
    }
}
