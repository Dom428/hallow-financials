// Hallow Financials - light and dark mode (the Hallow family spec). %APPDATA%\Hallow\theme.json "mode" = "dark" | "light" | "system"
// (missing = dark, today's look); Settings > Look can override it for Hallow Financials only (Follow Hallow / Light / Dark). "system"
// follows Windows' "apps use light theme" (HKCU ...\Themes\Personalize AppsUseLightTheme), checked every few seconds. The dark
// palette is Theme.xaml as it is; light swaps only the values of the same resource keys. On light backgrounds the accent is
// darkened (HSL) until text in it reads at 4.5:1 on white; the status colours use the family's text-safe values.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;
using Microsoft.Win32;

namespace HallowFinancials
{
    public static class Look
    {
        // ---- the switch
        // theme.json "mode": "dark" (also when missing or unknown), "light" or "system"
        public static string ReadMode()
        {
            try
            {
                if (!File.Exists(Accent.FilePath)) return "dark";
                string text = null;
                for (int i = 0; i < 3 && text == null; i++) { try { text = File.ReadAllText(Accent.FilePath); } catch (IOException) { System.Threading.Thread.Sleep(50); } }
                return ModeOf(text);
            }
            catch { return "dark"; }
        }
        public static string ModeOf(string json)
        {
            try
            {
                var d = new JavaScriptSerializer().Deserialize<Dictionary<string, object>>(json ?? ""); object m;
                var s = d != null && d.TryGetValue("mode", out m) ? (m as string ?? "").Trim().ToLowerInvariant() : "";
                return s == "light" || s == "system" ? s : "dark";
            }
            catch { return "dark"; }
        }
        // Windows' own app mode: true = light, false = dark, null = not known (treated as dark)
        public static bool? WindowsLight()
        {
            try
            {
                using (var k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize"))
                {
                    var v = k == null ? null : k.GetValue("AppsUseLightTheme");
                    if (v is int) return (int)v == 1;
                }
            }
            catch { }
            return null;
        }
        // per-app Look ("hallow" = follow Hallow, "light", "dark") wins; then theme.json's mode; "system" asks Windows
        public static bool Resolve(string hallowMode, string appLook, Func<bool?> windowsLight)
        {
            var a = (appLook ?? "").Trim().ToLowerInvariant();
            if (a == "light") return true;
            if (a == "dark") return false;
            var m = (hallowMode ?? "").Trim().ToLowerInvariant();
            if (m == "light") return true;
            if (m == "system") { var w = windowsLight == null ? null : windowsLight(); return w == true; }
            return false;
        }
        public static bool NeedsWindows(string hallowMode, string appLook)
        {
            var a = (appLook ?? "").Trim().ToLowerInvariant();
            return a != "light" && a != "dark" && (hallowMode ?? "").Trim().ToLowerInvariant() == "system";
        }
        public static bool Current(FinSettings s) { return Resolve(ReadMode(), s.Look, WindowsLight); }

        // ---- the light palette (same keys as Theme.xaml; #F07820 / its alpha forms are swapped for the darkened accent later)
        public static readonly Dictionary<string, string> Light = new Dictionary<string, string> {
            { "Bg", "#F5F6F8" }, { "Side", "#FFFFFF" }, { "Panel", "#FFFFFF" }, { "PanelHi", "#EBEDF1" }, { "Well", "#FFFFFF" },
            { "Line", "#D9DDE3" }, { "LineDim", "#E0E3E8" }, { "BarLine", "#E0E3E8" }, { "BtnBg", "#FFFFFF" }, { "BtnLine", "#B4BAC4" },
            { "Text", "#16181C" }, { "TextSoft", "#363B44" }, { "Muted", "#5F6570" }, { "Faint", "#6B717C" }, { "SwitchOff", "#7D838E" },
            { "AccentGlow", "#26F07820" }, { "Lilac", "#4A505A" }, { "LilacDim", "#B4BAC4" },
            { "Green", "#1B7A44" }, { "Amber", "#8F5B00" }, { "Red", "#C2333F" },
            { "RedBg", "#1AC2333F" }, { "AmberBg", "#1FA66A00" }, { "GreenBg", "#1A1E8E4F" }, { "LilacBg", "#0F16181C" },
            { "RowSel", "#2EF07820" }, { "RowHover", "#0A16181C" }, { "RowChild", "#0816181C" },
            { "GraphBg", "#FBFBFC" }, { "GraphGrid", "#EBEDF1" }, { "CardLine", "#E0E3E8" },
            { "Chart2", "#7A5CC0" }, { "Chart3", "#1E8E4F" }, { "Chart4", "#1F6FB4" }, { "Chart5", "#A66A00" }, { "Chart6", "#C2333F" },
            { "Chart7", "#0F7F78" }, { "Chart8", "#A2489A" }, { "Chart9", "#6B6478" }, { "ChartFill", "#26F07820" }, { "ChartFill2", "#267A5CC0" },
            { "Estimate", "#6E50B5" }, { "EstimateFill", "#1A7A5CC0" },
            { "TileBg", "#E2E5EA" }, { "TileText", "#4A505A" }, { "CheckedBg", "#26F07820" } };
        public static string ToLight(string xaml)
        {
            foreach (var kv in Light)
                xaml = Regex.Replace(xaml, "(x:Key=\"" + kv.Key + "\" Color=\")#[0-9A-Fa-f]{6,8}(\")", "${1}" + kv.Value + "${2}");
            // the Accent button's text: dark text on the light accent tint (better than accent-on-accent); the soft accent = the text-safe one
            xaml = xaml.Replace("<Setter Property=\"Foreground\" Value=\"#F59A50\"/>", "<Setter Property=\"Foreground\" Value=\"{StaticResource Text}\"/>");
            return Regex.Replace(xaml, "#F59A50", "#F07820", RegexOptions.IgnoreCase);
        }

        // ---- contrast (WCAG 2)
        public static double[] Rgba(string hex)
        {
            var h = hex.TrimStart('#'); double a = 1;
            if (h.Length == 8) { a = int.Parse(h.Substring(0, 2), NumberStyles.HexNumber) / 255.0; h = h.Substring(2); }
            return new[] { int.Parse(h.Substring(0, 2), NumberStyles.HexNumber) / 255.0, int.Parse(h.Substring(2, 2), NumberStyles.HexNumber) / 255.0, int.Parse(h.Substring(4, 2), NumberStyles.HexNumber) / 255.0, a };
        }
        // a see-through colour over an opaque one
        public static string Over(string top, string under)
        {
            var t = Rgba(top); var u = Rgba(under);
            Func<int, string> ch = i => ((int)Math.Round((t[i] * t[3] + u[i] * (1 - t[3])) * 255)).ToString("X2");
            return "#" + ch(0) + ch(1) + ch(2);
        }
        public static double Luminance(string hex)
        {
            var c = Rgba(hex); Func<double, double> f = v => v <= 0.03928 ? v / 12.92 : Math.Pow((v + 0.055) / 1.055, 2.4);
            return 0.2126 * f(c[0]) + 0.7152 * f(c[1]) + 0.0722 * f(c[2]);
        }
        public static double Contrast(string a, string b)
        {
            double x = Luminance(a), y = Luminance(b);
            return (Math.Max(x, y) + 0.05) / (Math.Min(x, y) + 0.05);
        }
        // the accent for text and thin lines on light backgrounds: darkened in HSL until it reads at 4.5:1 on white - and on the
        // darkest light surface it sits on (#EBEDF1, a raised surface), so the sort arrows pass too
        public static string DarkAccent(string accent)
        {
            try
            {
                var c = Rgba(accent); double h, s, l; ToHsl(c[0], c[1], c[2], out h, out s, out l);
                var hex = accent.ToUpperInvariant();
                while ((Contrast(hex, "#FFFFFF") < 4.5 || Contrast(hex, "#EBEDF1") < 4.5) && l > 0) { l = Math.Max(0, l - 0.01); hex = FromHsl(h, s, l); }
                return hex;
            }
            catch { return "#B85410"; }
        }
        static void ToHsl(double r, double g, double b, out double h, out double s, out double l)
        {
            double max = Math.Max(r, Math.Max(g, b)), min = Math.Min(r, Math.Min(g, b)); l = (max + min) / 2;
            if (max == min) { h = 0; s = 0; return; }
            double d = max - min; s = l > 0.5 ? d / (2 - max - min) : d / (max + min);
            if (max == r) h = (g - b) / d + (g < b ? 6 : 0); else if (max == g) h = (b - r) / d + 2; else h = (r - g) / d + 4;
            h /= 6;
        }
        static string FromHsl(double h, double s, double l)
        {
            Func<double, double, double, double> hue = (p, q, t) => { if (t < 0) t += 1; if (t > 1) t -= 1; if (t < 1.0 / 6) return p + (q - p) * 6 * t; if (t < 0.5) return q; if (t < 2.0 / 3) return p + (q - p) * (2.0 / 3 - t) * 6; return p; };
            double r, g, b;
            if (s == 0) r = g = b = l;
            else { double q = l < 0.5 ? l * (1 + s) : l + s - l * s, p = 2 * l - q; r = hue(p, q, h + 1.0 / 3); g = hue(p, q, h); b = hue(p, q, h - 1.0 / 3); }
            Func<double, string> x = v => ((int)Math.Round(Math.Max(0, Math.Min(1, v)) * 255)).ToString("X2");
            return "#" + x(r) + x(g) + x(b);
        }

        // every text / background pair the light palette uses: name, text colour, background, minimum (4.5 for text, 3 for icons and big text)
        public static List<object[]> LightPairs(string accent)
        {
            var A = DarkAccent(accent); Func<string, string> L = k => Light[k].Replace("F07820", A.Substring(1));
            var panel = L("Panel"); var bg = L("Bg"); var hi = L("PanelHi"); var side = L("Side");
            var list = new List<object[]>();
            foreach (var surface in new[] { new[] { "Bg", bg }, new[] { "Panel", panel }, new[] { "PanelHi", hi }, new[] { "Side", side }, new[] { "RowChild", Over(L("RowChild"), panel) } })
                foreach (var t in new[] { "Text", "TextSoft", "Muted", "Lilac", "Green", "Amber", "Red" })
                    list.Add(new object[] { t + " on " + surface[0], L(t), surface[1], 4.5 });
            list.Add(new object[] { "accent text (sort arrow) on Panel", A, panel, 4.5 });
            list.Add(new object[] { "accent text on Bg", A, bg, 4.5 });
            list.Add(new object[] { "accent text on Side", A, side, 4.5 });
            list.Add(new object[] { "a chip that is on (page colour on the text colour)", bg, L("Text"), 4.5 });
            list.Add(new object[] { "text on the selected row", L("Text"), Over(L("RowSel"), panel), 4.5 });
            foreach (var p in new[] { new[] { "Green", "GreenBg" }, new[] { "Amber", "AmberBg" }, new[] { "Red", "RedBg" }, new[] { "Lilac", "LilacBg" } })
                list.Add(new object[] { p[0] + " pill text on " + p[1], L(p[0]), Over(L(p[1]), panel), 4.5 });
            list.Add(new object[] { "text on the Danger button", L("Text"), Over(L("RedBg"), panel), 4.5 });
            list.Add(new object[] { "letter tile", L("TileText"), L("TileBg"), 4.5 });
            list.Add(new object[] { "on-accent text on a filled accent", Accent.OnAccent(A), A, 4.5 });
            foreach (var g in new[] { "Chart2", "Chart3", "Chart4", "Chart5", "Chart6", "Chart7", "Chart8", "Chart9", "Estimate" })
            { list.Add(new object[] { g + " bar / line on the chart", L(g), L("GraphBg"), 3.0 }); list.Add(new object[] { g + " on a panel", L(g), panel, 3.0 }); }
            list.Add(new object[] { "Chart1 (accent) on the chart", A, L("GraphBg"), 3.0 });
            return list;
        }
    }
}
