using System;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace TrAI
{
    /// <summary>The live preview that floats above the chat box. Never takes focus or clicks.</summary>
    sealed class BubbleForm : Form
    {
        BubbleState state; readonly Font main = Look.Body(17, true), hint = Look.Body(13); readonly System.Windows.Forms.Timer fade = new System.Windows.Forms.Timer();
        public BubbleForm()
        {
            FormBorderStyle = FormBorderStyle.None; ShowInTaskbar = false; StartPosition = FormStartPosition.Manual; BackColor = Look.Ink; DoubleBuffered = true; Text = "TrAI preview"; AccessibleRole = AccessibleRole.Alert;
            fade.Tick += (o, e) => { fade.Stop(); Hide(); };
        }
        protected override bool ShowWithoutActivation { get { return true; } }
        protected override CreateParams CreateParams { get { var c = base.CreateParams; c.ExStyle |= 0x08000000 | 0x80 | 0x8 | 0x20 | 0x80000; return c; } }
        protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); Native.RoundCorners(Handle); Opacity = .97; }

        public void Display(BubbleState s)
        {
            fade.Stop(); state = s; if (s == null) { Hide(); return; }
            Native.RECT r; Native.GetWindowRect(s.Window, out r); var win = Rectangle.FromLTRB(r.L, r.T, r.R, r.B); if (win.Width < 50) win = Screen.PrimaryScreen.WorkingArea;
            var near = s.Near.IsEmpty || !win.IntersectsWith(s.Near) ? new Rectangle(win.X + win.Width / 4, win.Bottom - Look.S(90), win.Width / 2, Look.S(40)) : s.Near;
            int p = Look.S(16), room = Math.Max(Look.S(260), Math.Min(Look.S(560), Math.Max(near.Width, Look.S(420))));
            var a = TextRenderer.MeasureText(s.Main, main, new Size(room - 2 * p, 9999), Look.Wrap); var b = TextRenderer.MeasureText(s.Hint, hint);
            int h = Math.Min(a.Height, Look.S(120)) + b.Height + Look.S(24), w = Math.Min(room, Math.Max(a.Width, b.Width) + 2 * p + Look.S(4));
            var area = Screen.FromRectangle(near).WorkingArea; int y = near.Top - h - Look.S(10); if (y < area.Top) y = near.Bottom + Look.S(10);
            Bounds = new Rectangle(Math.Max(area.Left, Math.Min(near.Left, area.Right - w)), Math.Min(y, area.Bottom - h), w, h);
            Invalidate(); if (!Visible) Show(); 
            if (s.Error || s.Mine && !s.Busy) { fade.Interval = 4000; fade.Start(); }
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            if (state == null) return; int p = Look.S(16), hh = TextRenderer.MeasureText(state.Hint, hint).Height;
            TextRenderer.DrawText(e.Graphics, state.Main, main, new Rectangle(p, Look.S(10), Width - 2 * p, Height - hh - Look.S(22)), state.Error ? Look.Bad : state.Mine ? Look.You : Look.They, Look.Wrap);
            TextRenderer.DrawText(e.Graphics, state.Hint, hint, new Rectangle(p, Height - hh - Look.S(9), Width - 2 * p, hh), Look.Muted, Look.Left);
        }
    }

    /// <summary>What they wrote, in your language. Sits at the top of the conversation, never takes the cursor, and can be dragged or closed.</summary>
    sealed class TheirsForm : Form
    {
        const int Keep = 4; readonly System.Collections.Generic.List<Heard> all = new System.Collections.Generic.List<Heard>(); string error; IntPtr window; bool moved; Point grab; bool overClose;
        readonly Font main = Look.Body(16, true), small = Look.Body(13); readonly System.Windows.Forms.Timer fade = new System.Windows.Forms.Timer { Interval = 30000 };
        public TheirsForm()
        {
            FormBorderStyle = FormBorderStyle.None; ShowInTaskbar = false; StartPosition = FormStartPosition.Manual; BackColor = Look.Ink; DoubleBuffered = true; Text = "TrAI: what they wrote"; AccessibleRole = AccessibleRole.Alert;
            fade.Tick += (o, e) => { if (!Bounds.Contains(Cursor.Position)) { fade.Stop(); Hide(); } };
        }
        protected override bool ShowWithoutActivation { get { return true; } }
        protected override CreateParams CreateParams { get { var c = base.CreateParams; c.ExStyle |= 0x08000000 | 0x80 | 0x8 | 0x80000; return c; } }
        protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); Native.RoundCorners(Handle); Opacity = .97; }
        protected override void WndProc(ref System.Windows.Forms.Message m) { if (m.Msg == 0x21) { m.Result = new IntPtr(3); return; } base.WndProc(ref m); }     // a click never moves the cursor out of the chat

        Rectangle CloseBox { get { return new Rectangle(Width - Look.S(36), Look.S(6), Look.S(28), Look.S(28)); } }
        int P { get { return Look.S(16); } }
        int TextHeight(string s, Font f, int most) { return Math.Min(TextRenderer.MeasureText(s, f, new Size(Width - 2 * P, 9999), Look.Wrap).Height, most); }
        int RowHeight(Heard h) { return TextHeight(h.Text, main, Look.S(110)) + TextHeight(h.Original, small, Look.S(18)) + Look.S(14); }

        public void Display(TheirState s)
        {
            if (s == null) { Hide(); return; }
            if (s.Window != window) { all.Clear(); moved = false; window = s.Window; }
            error = s.Error; all.AddRange(s.Messages); if (all.Count > Keep) all.RemoveRange(0, all.Count - Keep);
            if (Native.GetForegroundWindow() != window) return;
            Width = Math.Min(Look.S(380), Math.Max(Look.S(240), s.Area.Width - Look.S(24)));
            int most = Math.Max(Look.S(150), s.Area.Height * 6 / 10), h; while ((h = Look.S(40) + all.Sum(RowHeight) + (error == null ? 0 : Look.S(30))) > most && all.Count > 1) all.RemoveAt(0);
            Height = h + Look.S(4);
            if (!moved) { var area = Screen.FromRectangle(s.Area).WorkingArea; Location = new Point(Math.Max(area.Left, Math.Min(s.Area.Right - Width - Look.S(22), area.Right - Width)), Math.Max(area.Top, s.Area.Top + Look.S(10))); }
            AccessibleName = "They wrote: " + string.Join(". ", all.Select(m => m.Text)) + error;
            Invalidate(); if (!Visible) Show(); fade.Stop(); fade.Start();
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; int y = Look.S(40), w = Width - 2 * P; string from = all.Count > 0 ? Language.Find(all[all.Count - 1].From).Name : ""; if (from == Language.Auto.Name) from = "";
            TextRenderer.DrawText(g, from == "" ? "They wrote" : "They wrote in " + from, small, new Rectangle(P, Look.S(10), w - Look.S(30), Look.S(20)), Look.They, Look.Left);
            Glyphs.Draw(g, "close", CloseBox, overClose ? Look.Text : Look.Muted);
            foreach (var h in all)
            {
                int a = TextHeight(h.Text, main, Look.S(110)), b = TextHeight(h.Original, small, Look.S(18));
                TextRenderer.DrawText(g, h.Text, main, new Rectangle(P, y, w, a), Look.Text, Look.Wrap); TextRenderer.DrawText(g, h.Original.Replace('\n', ' '), small, new Rectangle(P, y + a + Look.S(1), w, b), Look.Muted, Look.Left); y += a + b + Look.S(14);
            }
            if (error != null) TextRenderer.DrawText(g, error, small, new Rectangle(P, y, w, Look.S(24)), Look.Bad, Look.Left);
        }
        protected override void OnMouseDown(MouseEventArgs e) { if (CloseBox.Contains(e.Location)) { all.Clear(); Hide(); } else grab = e.Location; }
        protected override void OnMouseMove(MouseEventArgs e)
        {
            bool over = CloseBox.Contains(e.Location); if (over != overClose) { overClose = over; Invalidate(CloseBox); }
            if (e.Button == MouseButtons.Left && !over && (moved || Math.Abs(e.X - grab.X) + Math.Abs(e.Y - grab.Y) > 5)) { moved = true; Location = new Point(Left + e.X - grab.X, Top + e.Y - grab.Y); }
        }
        protected override void OnMouseLeave(EventArgs e) { overClose = false; Invalidate(); }
    }
}
