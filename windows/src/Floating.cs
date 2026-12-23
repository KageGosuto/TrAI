using System;
using System.Drawing;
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
}
