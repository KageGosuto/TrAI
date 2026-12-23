using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Windows.Forms;

namespace TrAI
{
    sealed class LanguagePicker : Form
    {
        readonly TextBox search = new TextBox { BorderStyle = BorderStyle.None, BackColor = Look.Raised, ForeColor = Look.Text, Font = Look.Body(16), AccessibleName = "Search languages" };
        readonly ListBox list = new ListBox { BorderStyle = BorderStyle.None, BackColor = Look.Surface, ForeColor = Look.Text, DrawMode = DrawMode.OwnerDrawFixed, ItemHeight = Look.S(40), IntegralHeight = false, Font = Look.Body(15), AccessibleName = "Languages" };
        readonly Settings settings; readonly bool auto; readonly Action<string> done; readonly Color colour; readonly string current; int recents;

        public static void Open(Control at, Settings s, string current, bool auto, Color colour, Action<string> done)
        {
            var p = new LanguagePicker(s, current, auto, colour, done);
            var o = at.PointToScreen(new Point(0, at.Height + Look.S(4))); var area = Screen.FromControl(at).WorkingArea;
            p.Location = new Point(Math.Max(area.Left, Math.Min(o.X, area.Right - p.Width)), Math.Max(area.Top, Math.Min(o.Y, area.Bottom - p.Height)));
            p.Show(at.FindForm());
        }

        LanguagePicker(Settings s, string current, bool auto, Color colour, Action<string> done)
        {
            settings = s; this.auto = auto; this.done = done; this.colour = colour; this.current = current;
            FormBorderStyle = FormBorderStyle.None; StartPosition = FormStartPosition.Manual; ShowInTaskbar = false; BackColor = Look.Surface; Text = "Choose a language"; KeyPreview = true;
            Size = new Size(Look.S(360), Look.S(440)); int m = Look.S(12);
            var box = new Panel { BackColor = Look.Raised, Bounds = new Rectangle(m, m, Width - 2 * m, Look.S(42)) };
            search.SetBounds(Look.S(12), Look.S(10), box.Width - Look.S(24), Look.S(24)); box.Controls.Add(search);
            list.SetBounds(m, box.Bottom + Look.S(8), Width - 2 * m + Look.S(6), Height - box.Bottom - Look.S(16));
            Controls.Add(box); Controls.Add(list); Native.DarkScrollbars(list.Handle);
            Native.SendMessage(search.Handle, 0x1501, new IntPtr(1), "Search " + Language.All.Count + " languages");
            search.TextChanged += (o, e) => Fill(); list.DrawItem += DrawRow; list.MouseMove += (o, e) => { int i = list.IndexFromPoint(e.Location); if (i >= 0 && i != list.SelectedIndex) list.SelectedIndex = i; };
            list.MouseClick += (o, e) => { if (list.IndexFromPoint(e.Location) >= 0) Choose(); };
            Fill(); int cur = list.Items.Cast<Language>().ToList().FindLastIndex(l => l.Code == current); if (cur >= 0) { list.SelectedIndex = cur; list.TopIndex = recents > 0 ? 0 : Math.Max(0, cur - 3); }
        }
        protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); Native.RoundCorners(Handle); }
        protected override void OnShown(EventArgs e) { base.OnShown(e); search.Focus(); }
        protected override void OnDeactivate(EventArgs e) { base.OnDeactivate(e); if (!IsDisposed) BeginInvoke(new Action(Close)); }
        protected override CreateParams CreateParams { get { var c = base.CreateParams; c.ClassStyle |= 0x20000; return c; } }

        protected override bool ProcessCmdKey(ref System.Windows.Forms.Message m, Keys k)
        {
            if (k == Keys.Escape) { Close(); return true; }
            if (k == Keys.Enter) { Choose(); return true; }
            int step = k == Keys.Down ? 1 : k == Keys.Up ? -1 : k == Keys.PageDown ? 8 : k == Keys.PageUp ? -8 : 0;
            if (step != 0 && list.Items.Count > 0) { list.SelectedIndex = Math.Max(0, Math.Min(list.Items.Count - 1, list.SelectedIndex + step)); return true; }
            return base.ProcessCmdKey(ref m, k);
        }

        static string Plain(string s)
        {
            return new string(s.Normalize(NormalizationForm.FormD).Where(c => CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark).ToArray()).ToLowerInvariant();
        }
        void Fill()
        {
            string q = Plain(search.Text.Trim()); IEnumerable<Language> hits = Language.All; recents = 0;
            var rows = new List<Language>();
            if (q == "")
            {
                if (auto) rows.Add(Language.Auto);
                rows.AddRange(settings.Recent.Select(Language.Find).Where(l => l != Language.Auto)); recents = rows.Count;
            }
            else hits = hits.Where(l => Plain(l.Name).Contains(q) || Plain(l.Native).Contains(q) || l.Code.ToLowerInvariant() == q).OrderBy(l => Plain(l.Name).StartsWith(q) || Plain(l.Native).StartsWith(q) ? 0 : 1);
            rows.AddRange(hits);
            list.BeginUpdate(); list.Items.Clear(); list.Items.AddRange(rows.ToArray()); if (rows.Count > 0) list.SelectedIndex = 0; list.EndUpdate(); list.Invalidate();
        }
        void Choose() { var l = list.SelectedItem as Language; if (l == null) return; Close(); done(l.Code); }

        void DrawRow(object o, DrawItemEventArgs e)
        {
            if (e.Index < 0 || e.Index >= list.Items.Count) return;
            var l = (Language)list.Items[e.Index]; bool sel = (e.State & DrawItemState.Selected) != 0; var r = e.Bounds; int p = Look.S(12);
            using (var b = new SolidBrush(Look.Surface)) e.Graphics.FillRectangle(b, r);
            if (sel) Look.Fill(e.Graphics, new RectangleF(r.X, r.Y + 1, r.Width - Look.S(4), r.Height - 2), Look.S(8), Look.Raised);
            int w = Math.Min(TextRenderer.MeasureText(l.Name, list.Font).Width, r.Width - p * 2);
            TextRenderer.DrawText(e.Graphics, l.Name, list.Font, new Rectangle(r.X + p, r.Y, w, r.Height), l.Code == current ? colour : Look.Text, Look.Left);
            if (l.Native != l.Name) TextRenderer.DrawText(e.Graphics, l.Native, list.Font, new Rectangle(r.X + p + w + Look.S(6), r.Y, Math.Max(0, r.Width - w - p * 2 - Look.S(10)), r.Height), Look.Muted, Look.Left);
            if (recents > 0 && e.Index == recents - 1) using (var pen = new Pen(Look.Line)) e.Graphics.DrawLine(pen, r.X + p, r.Bottom - 1, r.Right - p, r.Bottom - 1);
        }
    }
}
