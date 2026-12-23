using System;
using System.Drawing;
using System.Threading.Tasks;
using System.Windows.Automation;

namespace TrAI
{
    public enum Field { Unknown, Text, NotText, OffLimits }
    public struct FieldInfo { public Field Kind; public Rectangle Bounds; }

    /// <summary>Asks Windows what kind of box has the cursor, so TrAI writes only in real text boxes and never in passwords or address bars.</summary>
    static class FieldGuard
    {
        static readonly string[] SkipIds = { "omnibox", "urlbar", "addressbar" };
        static readonly string[] SkipNames = { "address and search bar", "search or enter address", "search google or type a url" };

        public static Task<FieldInfo> Look()
        {
            return Task.Run(async () =>
            {
                if (Native.FocusIsPasswordEdit()) return new FieldInfo { Kind = Field.OffLimits };
                try { return await Ask().ConfigureAwait(false); }
                catch (Exception) { return new FieldInfo(); }   // accessibility service missing or broken
            });
        }

        static async Task<FieldInfo> Ask()
        {
            var info = Read();
            // Browsers and Electron apps switch their accessibility data on at the first question, so ask again once.
            if (info.Kind == Field.Unknown) { await Task.Delay(350).ConfigureAwait(false); info = Read(); }
            return info;
        }

        /// <summary>Games, web pages and lists take key presses too; only a box you can write in counts.</summary>
        static Field Writable(AutomationElement el, ControlType type)
        {
            object v; bool hasValue = el.TryGetCurrentPattern(ValuePattern.Pattern, out v);
            if (hasValue && ((ValuePattern)v).Current.IsReadOnly) return Field.NotText;
            if (type == ControlType.Edit || type == ControlType.ComboBox) return Field.Text;
            object t; bool hasText = el.TryGetCurrentPattern(TextPattern.Pattern, out t);
            if (type == ControlType.Document) return hasValue || hasText ? Field.Text : Field.NotText;
            if (type == ControlType.Window || type == ControlType.Pane) return Field.Unknown;
            return hasText && hasValue ? Field.Text : Field.NotText;
        }

        static FieldInfo Read()
        {
            var info = new FieldInfo();
            try
            {
                var el = AutomationElement.FocusedElement;
                if (el == null) return info;
                var c = el.Current;
                var type = c.ControlType;
                if (c.IsPassword) { info.Kind = Field.OffLimits; return info; }
                string id = ((c.AutomationId ?? "") + " " + (c.ClassName ?? "")).ToLowerInvariant(), name = (c.Name ?? "").ToLowerInvariant();
                foreach (var s in SkipIds) if (id.Contains(s)) { info.Kind = Field.OffLimits; return info; }
                foreach (var s in SkipNames) if (name.StartsWith(s)) { info.Kind = Field.OffLimits; return info; }
                info.Kind = Writable(el, type);
                if (info.Kind != Field.Text) return info;
                var r = c.BoundingRectangle;
                if (!r.IsEmpty && r.Width > 20 && r.Height > 8) info.Bounds = new Rectangle((int)r.X, (int)r.Y, (int)r.Width, (int)r.Height);
            }
            catch (Exception) { }
            return info;
        }
    }
}
