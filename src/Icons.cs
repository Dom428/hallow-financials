// Hallow Financials - Font Awesome icons (path data in Icons.g.cs). Buttons get their icon from their label,
// so a label that changes ("Mute" -> "Muted") changes its icon too.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using System.Windows.Shapes;

namespace HallowFinancials
{
    public static partial class Icons
    {
        static readonly Dictionary<string, Geometry> cache = new Dictionary<string, Geometry>();

        // exact label -> icon
        static readonly Dictionary<string, string> Labels = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) {
            { "Cancel", "xmark" }, { "Check for updates", "arrows-rotate" }, { "Open data folder", "folder-open" }, { "Show details", "eye" }, { "Open folder", "folder-open" }, { "OK", "check" },
            { "Set", "check" }, { "Save", "floppy-disk" }, { "Update", "download" }, { "Unlock", "lock-open" }, { "Lock now", "lock" }, { "Settings", "gear" }, { "Windows Hello", "fingerprint" }, { "Create vault", "key" },
            { "Add account", "plus" }, { "Add bill", "plus" }, { "Add budget", "plus" }, { "Add rule", "plus" }, { "Add", "plus" }, { "Add an account", "plus" }, { "Add cash / manual", "plus" },
            { "Delete", "trash-can" }, { "Edit", "pen" }, { "Import", "file-import" }, { "Import a statement", "file-import" }, { "Choose a file...", "folder-open" }, { "Undo", "rotate-left" },
            { "Copy", "copy" }, { "I've saved it - continue", "check" }, { "Always", "check" }, { "Just this one", "xmark" }, { "Run rules again", "arrows-rotate" },
            { "Mark cancelled", "ban" }, { "Hide", "eye-slash" }, { "Not cancelled", "rotate-left" }, { "Make a bill", "calendar-days" }, { "Not a subscription", "eye-slash" }, { "Show them again", "eye" },
            { "Set up", "link" }, { "Sync now", "cloud-arrow-down" }, { "Forget bank connection", "link-slash" }, { "Export transactions (CSV)...", "file-export" }, { "Save encrypted backup...", "lock" },
            { "Restore from backup...", "rotate-left" }, { "Write it now", "cloud-arrow-down" }, { "Check now", "arrows-rotate" }, { "Another phone...", "plus" }, { "Add anyway", "plus" }, { "Dismiss", "xmark" }, { "Choose a different folder...", "folder-open" }, { "Change master password", "key" }, { "Show Secret Key (Emergency Kit)", "eye" }, { "Hide Secret Key", "eye-slash" }, { "Restore", "rotate-left" },
            { "Add a receipt...", "paperclip" }, { "Save a copy...", "download" }, { "Has a receipt", "paperclip" }, { "Remove receipt", "trash-can" },
        };
        static readonly string[][] Prefixes = { new[] { "Update to", "download" }, new[] { "Import ", "file-import" } };
        public static string ForLabel(string label)
        {
            if (string.IsNullOrEmpty(label)) return null;
            string n; if (Labels.TryGetValue(label.Trim(), out n)) return n;
            foreach (var p in Prefixes) if (label.StartsWith(p[0], StringComparison.OrdinalIgnoreCase)) return p[1];
            return null;
        }

        public static Geometry Get(string name)
        {
            if (name == null) return null;
            Geometry g;
            if (!cache.TryGetValue(name, out g))
            {
                string d; if (!Data.TryGetValue(name, out d)) return null;
                g = Geometry.Parse(d); g.Freeze(); cache[name] = g;
            }
            return g;
        }

        // A standalone icon (strip headers, the header bar).
        public static FrameworkElement Make(string name, double size, Brush fill)
        {
            return new Path { Data = Get(name), Fill = fill, Stretch = Stretch.Uniform, Width = size, Height = size, SnapsToDevicePixels = true };
        }
        // Icon + text for places that aren't styled buttons.
        public static FrameworkElement WithText(string name, string text, double size, Brush fill)
        {
            var sp = new StackPanel { Orientation = Orientation.Horizontal };
            var ic = Make(name, size, fill); ic.Margin = new Thickness(0, 0, 7, 0); ic.VerticalAlignment = VerticalAlignment.Center;
            sp.Children.Add(ic); sp.Children.Add(new TextBlock { Text = text, VerticalAlignment = VerticalAlignment.Center });
            return sp;
        }
    }

    // Used by the button styles in Theme.xaml.
    public class IconConv : IValueConverter
    {
        public object Convert(object v, Type t, object p, CultureInfo c) { return Icons.Get(Icons.ForLabel(v as string)); }
        public object ConvertBack(object v, Type t, object p, CultureInfo c) { throw new NotSupportedException(); }
    }
    public class IconVis : IValueConverter
    {
        public object Convert(object v, Type t, object p, CultureInfo c) { return Icons.ForLabel(v as string) != null ? Visibility.Visible : Visibility.Collapsed; }
        public object ConvertBack(object v, Type t, object p, CultureInfo c) { throw new NotSupportedException(); }
    }
    // Space between icon and text (none when the text is hidden).
    public class IconGap : IValueConverter
    {
        public object Convert(object v, Type t, object p, CultureInfo c)
        {
            var s = v as string;
            return s != null && s.Length > 1 ? new Thickness(0, 0, 7, 0) : new Thickness(0);
        }
        public object ConvertBack(object v, Type t, object p, CultureInfo c) { throw new NotSupportedException(); }
    }
    // Hides the text of one-character labels that have an icon ("+", "x").
    public class LabelVis : IValueConverter
    {
        public object Convert(object v, Type t, object p, CultureInfo c)
        {
            var s = v as string;
            return s != null && s.Length == 1 && Icons.ForLabel(s) != null ? Visibility.Collapsed : Visibility.Visible;
        }
        public object ConvertBack(object v, Type t, object p, CultureInfo c) { throw new NotSupportedException(); }
    }
}
