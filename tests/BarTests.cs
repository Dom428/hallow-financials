// Hallow Financials 1.7 unit tests - the Graphite look's icon bar: every page has an icon, and the whole bar fits the smallest window.
// The window is a snap-mode one over a made-up household; no vault, setting or file is opened.
using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Markup;

namespace HallowFinancials.Tests
{
    public static partial class Run
    {
        static void BarTests()
        {
            Exception err = null;
            var t = new Thread(() => { try { Bar(); } catch (Exception e) { err = e; } finally { System.Windows.Threading.Dispatcher.CurrentDispatcher.InvokeShutdown(); } });
            t.SetApartmentState(ApartmentState.STA); t.Start(); t.Join();
            Check("the bar was drawn without an error", err == null, err == null ? null : err.ToString());
            Check("the version is 1.7 (file version 1.7.0.0)", Program.Version == "1.7" && System.Diagnostics.FileVersionInfo.GetVersionInfo(typeof(Program).Assembly.Location).FileVersion == "1.7.0.0");
        }
        static void Bar()
        {
            var app = Application.Current ?? new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            string dark; using (var s = typeof(Program).Assembly.GetManifestResourceStream("HallowFinancials.Theme.xaml")) using (var r = new StreamReader(s)) dark = r.ReadToEnd();
            dark = dark.Replace("assembly=HallowFinancials", "assembly=" + typeof(Run).Assembly.GetName().Name);
            foreach (var light in new[] { false, true })
            {
                app.Resources.MergedDictionaries.Clear();
                app.Resources.MergedDictionaries.Add((ResourceDictionary)XamlReader.Parse(Accent.ApplyTo(light ? Look.ToLight(dark) : dark, light ? Look.DarkAccent(Accent.Default) : Accent.Default)));
                var how = light ? " (light)" : " (dark)"; var today = new DateTime(2026, 6, 15);
                var c = new Controller(true, true) { SnapToday = today }; c.SnapHasVault = true; c.V = Vault.Pretend(FakeHousehold.Make(today));
                var w = new MainWindow(c); var root = (FrameworkElement)w.Content;
                double ww = w.MinWidth - 16, hh = w.MinHeight - 40;   // the smallest window, less its frame and title bar
                root.Measure(new Size(ww, hh)); root.Arrange(new Rect(0, 0, ww, hh)); root.UpdateLayout();
                var rail = ((DockPanel)root).Children.OfType<Rail>().Single();
                var all = rail.Pages.Children.OfType<RailButton>().Concat(rail.End.Children.OfType<RailButton>()).ToList();
                Check("every page has one button in the bar" + how, MainWindow.Pages.All(p => all.Count(b => (string)b.Content == p[1]) == 1));
                Check("every button has an icon, a tooltip and a name for screen readers" + how, all.All(b => b.Icon != null && b.ToolTip != null && AutomationProperties.GetName(b) == (string)b.Content));
                var ys = all.Select(b => b.TransformToAncestor(root).Transform(new Point(0, 0)).Y).ToList();
                Check("all of them fit the smallest window without overlapping" + how, all.Select((b, i) => new { b, y = ys[i], i }).All(a => a.b.ActualHeight >= 34 && a.y >= 0 && a.y + a.b.ActualHeight <= (a.i + 1 < ys.Count ? ys[a.i + 1] : hh)));
                w.Show("rules"); Check("only the open page is marked" + how, (string)all.Single(b => b.IsChecked == true).Content == "Categories & rules");
                w.Show("settings"); Check("Settings is marked while it's open" + how, (string)all.Single(b => b.IsChecked == true).Content == "Settings");
            }
        }
    }
}
