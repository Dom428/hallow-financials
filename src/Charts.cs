// Hallow Financials - charts drawn here (no chart library): bars, a donut and lines, straight on their card (v1.1: no well or frame) with a faint
// grid, labelled with their values. Every chart also says what it shows in words (its accessible name, read by screen readers), and
// the pages list the same numbers as text next to it. Colours are theme keys (Chart1..Chart9), so light and dark both work.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Media;

namespace HallowFinancials
{
    public abstract class ChartBase : FrameworkElement
    {
        public string Currency = "USD";
        protected static readonly string[] Palette = { "Chart1", "Chart2", "Chart3", "Chart4", "Chart5", "Chart6", "Chart7", "Chart8", "Chart9" };
        public static string Color(int i) { return Palette[Math.Max(0, i) % Palette.Length]; }
        protected FormattedText Text(string s, double size, string brush, bool bold = false)
        {
            var tf = new Typeface(Ui.Mono, FontStyles.Normal, bold ? FontWeights.SemiBold : FontWeights.Normal, FontStretches.Normal);
            return new FormattedText(s ?? "", CultureInfo.InvariantCulture, FlowDirection.LeftToRight, tf, size, Ui.R(brush), 1.0);
        }
        protected void Well(DrawingContext dc, Rect r)
        {
            // v1.1: calm - the chart sits on its card; only a transparent hit area so the tooltip still works
            dc.DrawRectangle(Brushes.Transparent, null, r);
        }
        public void Describe(string words) { AutomationProperties.SetName(this, words); ToolTip = words; }
        protected static decimal Nice(decimal max)
        {
            if (max <= 0) return 1; var p = (decimal)Math.Pow(10, Math.Floor(Math.Log10((double)max)));
            foreach (var m in new[] { 1m, 2m, 2.5m, 5m, 10m }) if (max <= m * p) return m * p;
            return 10 * p;
        }
    }

    // vertical bars, one per label; Highlight = the bar drawn in the accent (e.g. this month), the rest in the second colour
    public class BarChart : ChartBase
    {
        public List<string> Labels = new List<string>(); public List<decimal> Values = new List<decimal>();
        public int Highlight = -1; public string BarBrush = "Chart2", HighlightBrush = "Chart1"; public List<string> BarColors;
        protected override void OnRender(DrawingContext dc)
        {
            double w = ActualWidth, h = ActualHeight; if (w < 40 || h < 40) return;
            var r = new Rect(0, 0, w, h); Well(dc, r);
            int n = Values.Count; if (n == 0) { dc.DrawText(Text("No data yet", 12, "Muted"), new Point(14, h / 2 - 8)); return; }
            double left = 52, bottom = 22, top = 18;
            var max = Nice(Math.Max(1, Values.Max()) / 4) * 4; var min = Math.Min(0, Values.Min()); var range = (double)(max - min);
            var grid = new Pen(Ui.R("GraphGrid"), 1);
            for (int i = 0; i <= 4; i++)
            {
                var v = min + (max - min) * i / 4; double y = Math.Round(top + (h - top - bottom) * (1 - i / 4.0)) + 0.5;
                dc.DrawLine(grid, new Point(left, y), new Point(w - 6, y));
                var t = Text(Money.Short(v, Currency), 10, "Muted"); dc.DrawText(t, new Point(left - 6 - t.Width, y - t.Height / 2));
            }
            double slot = (w - left - 8) / n, bw = Math.Max(4, Math.Min(46, slot * 0.62));
            double zero = top + (h - top - bottom) * (double)(max / (max - min));
            for (int i = 0; i < n; i++)
            {
                double x = left + slot * i + (slot - bw) / 2; var v = Values[i];
                double y = top + (h - top - bottom) * (double)((max - v) / (decimal)range);
                var brush = BarColors != null && i < BarColors.Count ? BarColors[i] : i == Highlight ? HighlightBrush : BarBrush;
                var rect = new Rect(x, Math.Min(y, zero), bw, Math.Max(1, Math.Abs(zero - y)));
                dc.DrawRoundedRectangle(Ui.R(brush), null, rect, Math.Min(4, bw / 4), Math.Min(4, bw / 4));
                if (n <= 14 && v != 0) { var vt = Text(Money.Short(v, Currency), 10, i == Highlight ? "Text" : "Muted", i == Highlight); if (vt.Width <= slot + 6) dc.DrawText(vt, new Point(x + bw / 2 - vt.Width / 2, Math.Max(2, rect.Top - vt.Height - 1))); }
                var lt = Text(i < Labels.Count ? Labels[i] : "", 10, i == Highlight ? "Text" : "Muted", i == Highlight);
                if (lt.Width <= slot + 4 || i % 2 == 0) dc.DrawText(lt, new Point(x + bw / 2 - lt.Width / 2, h - bottom + 4));
            }
        }
    }

    // a donut with the total in the middle; the legend is drawn by the page (text, with the same colours)
    public class DonutChart : ChartBase
    {
        public List<string> Labels = new List<string>(); public List<decimal> Values = new List<decimal>(); public string Center = "";
        protected override void OnRender(DrawingContext dc)
        {
            double w = ActualWidth, h = ActualHeight; double size = Math.Min(w, h); if (size < 40) return;
            var c = new Point(w / 2, h / 2); double ro = size / 2 - 4, ri = ro * 0.62;
            var total = Values.Where(v => v > 0).Sum();
            if (total <= 0) { dc.DrawEllipse(null, new Pen(Ui.R("GraphGrid"), ro - ri), c, (ro + ri) / 2, (ro + ri) / 2); var e = Text("No spending", 12, "Muted"); dc.DrawText(e, new Point(c.X - e.Width / 2, c.Y - e.Height / 2)); return; }
            double a0 = -Math.PI / 2;
            for (int i = 0; i < Values.Count; i++)
            {
                if (Values[i] <= 0) continue;
                double sweep = 2 * Math.PI * (double)(Values[i] / total); if (sweep >= 2 * Math.PI) sweep = 2 * Math.PI - 0.0001;
                double a1 = a0 + sweep;
                var g = new StreamGeometry();
                using (var ctx = g.Open())
                {
                    ctx.BeginFigure(P(c, ro, a0), true, true);
                    ctx.ArcTo(P(c, ro, a1), new Size(ro, ro), 0, sweep > Math.PI, SweepDirection.Clockwise, true, false);
                    ctx.LineTo(P(c, ri, a1), true, false);
                    ctx.ArcTo(P(c, ri, a0), new Size(ri, ri), 0, sweep > Math.PI, SweepDirection.Counterclockwise, true, false);
                }
                g.Freeze(); dc.DrawGeometry(Ui.R(Color(i)), new Pen(Ui.R("Panel"), 2), g);
                a0 = a1;
            }
            var t = Text(Center, 15, "Text", true); dc.DrawText(t, new Point(c.X - t.Width / 2, c.Y - t.Height / 2 - 6));
            var s = Text("spent", 10.5, "Muted"); dc.DrawText(s, new Point(c.X - s.Width / 2, c.Y + 6));
        }
        static Point P(Point c, double r, double a) { return new Point(c.X + r * Math.Cos(a), c.Y + r * Math.Sin(a)); }
    }

    // lines over time; series 0 is filled. EstimateFrom = the index where the line turns into an estimate (dashed, with a band label)
    public class LineChart : ChartBase
    {
        public class Series { public string Name; public List<decimal> Values = new List<decimal>(); public string Brush = "Chart1"; public string Fill; public bool Dashed; }
        public List<Series> Lines = new List<Series>(); public List<string> XLabels = new List<string>(); public int EstimateFrom = -1; public bool ZeroLine = true;
        protected override void OnRender(DrawingContext dc)
        {
            double w = ActualWidth, h = ActualHeight; if (w < 40 || h < 40) return;
            Well(dc, new Rect(0, 0, w, h));
            var all = Lines.SelectMany(l => l.Values).ToList(); if (all.Count == 0) { dc.DrawText(Text("No data yet", 12, "Muted"), new Point(14, h / 2 - 8)); return; }
            double left = 60, bottom = 22, top = 14, right = 10;
            decimal max = all.Max(), min = all.Min(); if (ZeroLine) { max = Math.Max(max, 0); min = Math.Min(min, 0); }
            var span = Nice(Math.Max(1, max - min)); var step = span / 4;
            var lo = Math.Floor(min / step) * step; var hi = lo + step * 4; while (hi < max) { hi += step; }
            Func<decimal, double> Y = v => top + (h - top - bottom) * (double)((hi - v) / (hi - lo));
            int n = Lines.Max(l => l.Values.Count); Func<int, double> X = i => n <= 1 ? left : left + (w - left - right) * i / (n - 1);
            var grid = new Pen(Ui.R("GraphGrid"), 1);
            int rows = (int)Math.Round((double)((hi - lo) / step));
            for (int i = 0; i <= rows; i++)
            {
                var v = lo + step * i; double y = Math.Round(Y(v)) + 0.5;
                dc.DrawLine(v == 0 ? new Pen(Ui.R("Line"), 1) : grid, new Point(left, y), new Point(w - right, y));
                var t = Text(Money.Short(v, Currency), 10, "Muted"); dc.DrawText(t, new Point(left - 6 - t.Width, y - t.Height / 2));
            }
            if (EstimateFrom >= 0 && EstimateFrom < n)
            {
                double x0 = X(EstimateFrom); dc.DrawRectangle(Ui.R("EstimateFill"), null, new Rect(x0, top, Math.Max(0, w - right - x0), h - top - bottom));
                var et = Text("ESTIMATE", 10, "Estimate", true); dc.DrawText(et, new Point(Math.Min(w - right - et.Width - 4, x0 + 6), top + 4));
            }
            foreach (var l in Lines)
            {
                if (l.Values.Count < 1) continue;
                var pts = l.Values.Select((v, i) => new Point(X(i), Y(v))).ToList();
                if (l.Fill != null && pts.Count > 1)
                {
                    var area = new StreamGeometry(); double zy = Y(Math.Max(lo, Math.Min(hi, 0)));
                    using (var g = area.Open()) { g.BeginFigure(new Point(pts[0].X, zy), true, true); g.PolyLineTo(pts, true, true); g.LineTo(new Point(pts[pts.Count - 1].X, zy), true, true); }
                    area.Freeze(); dc.DrawGeometry(Ui.R(l.Fill), null, area);
                }
                var pen = new Pen(Ui.R(l.Brush), 2) { LineJoin = PenLineJoin.Round }; if (l.Dashed) pen.DashStyle = new DashStyle(new double[] { 3, 2 }, 0);
                if (pts.Count == 1) dc.DrawEllipse(Ui.R(l.Brush), null, pts[0], 3, 3);
                else
                {
                    var geo = new StreamGeometry(); using (var g = geo.Open()) { g.BeginFigure(pts[0], false, false); g.PolyLineTo(pts.Skip(1).ToList(), true, true); } geo.Freeze();
                    dc.DrawGeometry(null, pen, geo);
                    if (n <= 24) foreach (var p in pts) dc.DrawEllipse(Ui.R(l.Brush), null, p, 2.2, 2.2);
                }
            }
            if (XLabels.Count > 0)
            {
                int every = Math.Max(1, (int)Math.Ceiling(XLabels.Count * 48.0 / Math.Max(1, w - left)));
                for (int i = 0; i < XLabels.Count; i += every) { var t = Text(XLabels[i], 10, "Muted"); dc.DrawText(t, new Point(Math.Max(left - t.Width / 2, Math.Min(w - right - t.Width, X(i) - t.Width / 2)), h - bottom + 4)); }
            }
            // the newest value of the first line, labelled at its end
            var f = Lines[0]; if (f.Values.Count > 0) { var lt = Text(Money.Short(f.Values[f.Values.Count - 1], Currency), 10.5, "Text", true); var lp = new Point(X(f.Values.Count - 1), Y(f.Values[f.Values.Count - 1])); dc.DrawText(lt, new Point(Math.Min(w - right - lt.Width - 2, lp.X - lt.Width / 2), Math.Max(top, lp.Y - lt.Height - 4))); }
        }
    }

    // a budget-style progress bar: green under 80%, amber to 100%, red over
    public class Meter : FrameworkElement
    {
        public double Fraction; public string Brush;
        protected override void OnRender(DrawingContext dc)
        {
            double w = ActualWidth, h = ActualHeight; if (w < 4) return;
            dc.DrawRoundedRectangle(Ui.R("GraphGrid"), null, new Rect(0, 0, w, h), h / 2, h / 2);
            var f = Math.Max(0, Math.Min(1, Fraction));
            var b = Brush ?? (Fraction > 1 ? "Red" : Fraction >= 0.8 ? "Amber" : "Green");
            if (f > 0) dc.DrawRoundedRectangle(Ui.R(b), null, new Rect(0, 0, Math.Max(h, w * f), h), h / 2, h / 2);
        }
    }
}
