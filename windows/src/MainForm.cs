using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Threading;
using System.Windows.Forms;

namespace TrAI
{
    /// <summary>Your bubble and theirs. Type in yours and watch the other one follow.</summary>
    sealed class Conversation : Panel
    {
        public readonly TextBox Input = new TextBox { Multiline = true, BorderStyle = BorderStyle.None, BackColor = Look.Surface, ForeColor = Look.You, Font = Look.Body(17), AccessibleName = "Try it: write a message" };
        readonly Translator translator; readonly Settings settings; readonly System.Windows.Forms.Timer pause = new System.Windows.Forms.Timer { Interval = 350 };
        string theirs = ""; bool bad, busy; CancellationTokenSource work; readonly Font font = Look.Body(17);

        public Conversation(Settings s, Translator t)
        {
            settings = s; translator = t; DoubleBuffered = true; ResizeRedraw = true; BackColor = Look.Base; Controls.Add(Input);
            Input.Text = "Hey! Are you free to play tonight?";
            Input.TextChanged += (o, e) => Again(); Input.MaxLength = 400;
            pause.Tick += async (o, e) => { pause.Stop(); await Go(); };
            Input.KeyDown += (o, e) => { if (e.KeyCode == Keys.Tab) { e.SuppressKeyPress = true; Parent.SelectNextControl(this, !e.Shift, true, true, true); } };
        }
        RectangleF Yours { get { return new RectangleF(0, 0, Width * .66f, Look.S(76)); } }
        RectangleF Theirs { get { float w = Width * .66f; return new RectangleF(Width - w, Look.S(88), w, Look.S(76)); } }
        protected override void OnLayout(LayoutEventArgs e) { base.OnLayout(e); var r = Yours; int p = Look.S(18); Input.SetBounds(p, Look.S(14), (int)r.Width - 2 * p, (int)r.Height - Look.S(24)); }
        public void Again() { if (work != null) work.Cancel(); busy = Input.Text.Trim() != ""; if (!busy) theirs = ""; Invalidate(); pause.Stop(); if (busy) pause.Start(); }
        async System.Threading.Tasks.Task Go()
        {
            var c = work = new CancellationTokenSource();
            try { string t = await translator.Translate(Input.Text.Trim(), settings.From, settings.To, settings.Engine, settings.Key, c.Token); if (c.IsCancellationRequested) return; theirs = t; bad = false; }
            catch (Exception e) { if (c.IsCancellationRequested) return; theirs = Translator.Explain(e); bad = true; }
            busy = false; if (!IsDisposed) Invalidate();
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias; float rad = Look.S(20); int p = Look.S(18);
            using (var a = Look.Round(Yours, rad, true)) using (var b = new SolidBrush(Look.Surface)) g.FillPath(b, a);
            Color fill = bad ? Look.Raised : busy ? Look.Mix(Look.They, Look.Base, .25) : Look.They; var t = Theirs;
            using (var a = Look.Round(t, rad, false, true)) using (var b = new SolidBrush(fill)) g.FillPath(b, a);
            var inner = Rectangle.Round(new RectangleF(t.X + p, t.Y + Look.S(13), t.Width - 2 * p, t.Height - Look.S(22)));
            TextRenderer.DrawText(g, theirs == "" && !busy ? "They read your message here" : theirs, font, inner, bad ? Look.Bad : Look.Ink, Look.Wrap);
        }
    }

    sealed class Tip : Label
    {
        public Tip(string t, float px = 14) { Text = t; Font = Look.Body(px); ForeColor = Look.Muted; BackColor = Color.Transparent; AutoSize = false; UseMnemonic = false; }
        protected override void OnPaint(PaintEventArgs e) { TextRenderer.DrawText(e.Graphics, Text, Font, ClientRectangle, ForeColor, Look.Wrap); }
    }

    sealed class MainForm : Form
    {
        readonly Settings settings; readonly Updater updater; readonly Action changed, install; Tip updateTip; Btn updateBtn; readonly Conversation talk; readonly LangButton from, to; readonly Power power = new Power();
        readonly Panel home = new Panel { BackColor = Look.Base }, more = new Panel { BackColor = Look.Base, Visible = false };
        readonly Font title = Look.Display(20), section = Look.Display(18); readonly Image icon = Look.Icon(Look.S(28));
        readonly Segments when, wait; readonly Tip waitLabel; TextBox key; Panel keyBox; Tip serviceTip; Btn keyLink; const int M = 32;
        public bool ReallyClose;

        public MainForm(Settings s, Translator t, Updater u, Action install, Action changed)
        {
            settings = s; updater = u; this.install = install; this.changed = changed; Text = "TrAI"; Icon = Look.AppIcon(); BackColor = Look.Base; FormBorderStyle = FormBorderStyle.None; StartPosition = FormStartPosition.CenterScreen; DoubleBuffered = true;
            ClientSize = new Size(Look.S(820), Math.Min(Look.S(664), Screen.PrimaryScreen.WorkingArea.Height - Look.S(20)));
            int W = Look.S(820), m = Look.S(M), inner = W - 2 * m;

            var close = new Btn("Close") { Glyph = "close", Quiet = true, Bounds = new Rectangle(W - Look.S(48), Look.S(10), Look.S(36), Look.S(34)) }; close.Click += (o, e) => Close();
            var min = new Btn("Minimise") { Glyph = "min", Quiet = true, Bounds = new Rectangle(W - Look.S(88), Look.S(10), Look.S(36), Look.S(34)) }; min.Click += (o, e) => WindowState = FormWindowState.Minimized;
            power.Changed += v => { settings.Enabled = v; Commit(); };

            // ---- home
            home.SetBounds(0, Look.S(56), W, ClientSize.Height - Look.S(56)); more.Bounds = home.Bounds;
            int col = (inner - Look.S(56)) / 2;
            from = new LangButton("You write", Look.You, true, s) { Bounds = new Rectangle(m - Look.S(12), 0, col + Look.S(12), Look.S(82)) };
            to = new LangButton("They read", Look.They, false, s) { Bounds = new Rectangle(W - m - col, 0, col, Look.S(82)) };
            from.Picked += c => { settings.From = c; Commit(); talk.Again(); }; to.Picked += c => { settings.To = c; Commit(); talk.Again(); };
            var swap = new Btn("Swap languages") { Glyph = "swap", Bounds = new Rectangle(m + col + Look.S(6), Look.S(28), Look.S(44), Look.S(44)) };
            swap.Click += (o, e) => { if (settings.From == "auto") return; string f = settings.From; settings.From = settings.To; settings.To = f; Commit(); Sync(); talk.Again(); };
            talk = new Conversation(s, t) { Bounds = new Rectangle(m, Look.S(96), inner, Look.S(166)) };

            int y = Look.S(284);
            home.Controls.Add(new Tip("Swap my words") { Bounds = new Rectangle(m, y, col, Look.S(22)) });
            when = new Segments("Swap my words", "While I type", "When I press Enter") { Bounds = new Rectangle(m, y + Look.S(26), col, Look.S(44)) };
            waitLabel = new Tip("After a pause that is") { Bounds = new Rectangle(W - m - col, y, col, Look.S(22)) };
            wait = new Segments("Pause before swapping", "Short", "Medium", "Long") { Bounds = new Rectangle(W - m - col, y + Look.S(26), col, Look.S(44)) };
            when.Changed += i => { settings.AsIType = i == 0; Commit(); Sync(); }; wait.Changed += i => { settings.PauseMs = new[] { 600, 900, 1600 }[i]; Commit(); };

            y += Look.S(96); power.SetBounds(m, y, inner, Look.S(140)); y = power.Bottom + Look.S(20);
            var note = new Tip("TrAI keeps running when you close this window.") { Bounds = new Rectangle(m, y + Look.S(10), inner - Look.S(180), Look.S(22)) };
            var moreBtn = new Btn("More settings") { Bounds = new Rectangle(W - m - Look.S(140), y, Look.S(140), Look.S(40)) }; moreBtn.Click += (o, e) => { more.Visible = true; home.Visible = false; };
            home.Controls.AddRange(new Control[] { from, swap, to, talk, when, waitLabel, wait, power, note, moreBtn }); home.AutoScroll = ClientSize.Height < Look.S(664);
            BuildMore(W, m, inner); Native.DarkScrollbars(home.Handle);
            Controls.AddRange(new Control[] { min, close, home, more });
            int tab = 0; foreach (Control c in new Control[] { from, swap, to, talk, when, wait, power, moreBtn }) c.TabIndex = tab++;
            Sync(); talk.Again(); ActiveControl = power;
            foreach (var p in new Control[] { this }) p.MouseDown += (o, e) => { if (e.Button == MouseButtons.Left && e.Y < Look.S(56)) { Native.ReleaseCapture(); Native.SendMessage(Handle, 0xA1, new IntPtr(2), IntPtr.Zero); } };
        }

        void BuildMore(int W, int m, int inner)
        {
            var back = new Btn("Back") { Glyph = "back", Quiet = true, Bounds = new Rectangle(m - Look.S(10), 0, Look.S(36), Look.S(36)) }; back.Click += (o, e) => { more.Visible = false; home.Visible = true; talk.Again(); };
            Func<string, int, Label> head = (s, y) => new Label { Text = s, Font = section, ForeColor = Look.Text, BackColor = Look.Base, Bounds = new Rectangle(m - Look.S(3), y, inner, Look.S(28)), UseCompatibleTextRendering = true };
            var h = head("More settings", Look.S(4)); h.Left = m + Look.S(30);
            var engines = new[] { "free", "google", "deepl" };
            var service = new Segments("Translation service", "Free, no account", "Google Cloud key", "DeepL key") { Bounds = new Rectangle(m, Look.S(92), inner, Look.S(44)) };
            serviceTip = new Tip("") { Bounds = new Rectangle(m, Look.S(146), inner, Look.S(44)) };
            keyBox = new Panel { BackColor = Look.Surface, Bounds = new Rectangle(m, Look.S(194), inner - Look.S(140), Look.S(44)) };
            key = new TextBox { BorderStyle = BorderStyle.None, BackColor = Look.Surface, ForeColor = Look.Text, Font = Look.Body(15), UseSystemPasswordChar = true, AccessibleName = "Service key", Bounds = new Rectangle(Look.S(14), Look.S(12), keyBox.Width - Look.S(28), Look.S(22)) };
            keyBox.Controls.Add(key); key.TextChanged += (o, e) => { if (key.Focused) { settings.Key = key.Text.Trim(); Commit(); } };
            keyLink = new Btn("Get a key") { Bounds = new Rectangle(W - m - Look.S(128), Look.S(194), Look.S(128), Look.S(44)) };
            keyLink.Click += (o, e) => { try { System.Diagnostics.Process.Start(settings.Engine == "deepl" ? "https://www.deepl.com/pro-api" : "https://docs.cloud.google.com/translate/docs/setup"); } catch (Exception) { } };
            service.Changed += i => { settings.Engine = engines[i]; Commit(); Service(); };

            more.Controls.Add(head("Translation service", Look.S(56)));
            var start = new Toggle("Start TrAI when Windows starts") { Bounds = new Rectangle(m, Look.S(284), inner, Look.S(40)), Value = Settings.StartsWithWindows }; start.Changed += v => Settings.StartsWithWindows = v;
            var read = new Toggle("Translate what they write to me") { Bounds = new Rectangle(m, Look.S(242), inner, Look.S(40)), Value = settings.ReadTheirs }; read.Changed += v => { settings.ReadTheirs = v; Commit(); }; more.Controls.Add(read);
            var auto = new Toggle("Install updates automatically") { Bounds = new Rectangle(m, Look.S(326), inner, Look.S(40)), Value = settings.AutoUpdate }; auto.Changed += v => { settings.AutoUpdate = v; Commit(); Updates(); };
            updateTip = new Tip("") { Bounds = new Rectangle(m, Look.S(378), inner - Look.S(190), Look.S(42)) }; updateBtn = new Btn("Check for updates") { Bounds = new Rectangle(W - m - Look.S(180), Look.S(368), Look.S(180), Look.S(40)) };
            updateBtn.Click += async (o, e) => { if (updater.Ready != null) install(); else await updater.Check(); };
            updater.Changed += () => { if (IsHandleCreated) BeginInvoke(new Action(Updates)); }; more.Controls.AddRange(new Control[] { auto, updateTip, updateBtn }); Updates();
            more.Controls.Add(head("What leaves your computer", Look.S(428)));
            more.Controls.Add(new Tip("While TrAI is on, what you type in any text box is sent to the service above to be translated. That includes documents and emails, so turn it off for anything private. In chats, the messages you receive are sent too, unless you switch that off here. Passwords, web addresses and command windows are never sent, and TrAI saves none of it. To find updates, TrAI asks GitHub for the newest version.\n\nTrAI by Shaun Rustage. Open source.") { Bounds = new Rectangle(m, Look.S(460), inner, Look.S(146)) });
            more.Controls.AddRange(new Control[] { back, h, service, serviceTip, keyBox, keyLink, start });
            service.Index = Math.Max(0, Array.IndexOf(engines, settings.Engine)); Service();
        }
        void Updates()
        {
            updateTip.Text = "Version " + Updater.Current + ". " + updater.Status + "." + (updater.Ready != null && settings.AutoUpdate ? " It installs when you stop typing for a moment." : ""); updateTip.Invalidate();
            updateBtn.Text = updater.Ready != null ? "Install " + updater.Ready.Version : "Check for updates";
        }

        void Service()
        {
            bool own = settings.Engine != "free"; keyBox.Visible = keyLink.Visible = own;
            serviceTip.Text = settings.Engine == "free" ? "Works straight away in " + Language.All.Count + " languages. It is a shared public service, so it can slow down or pause when you translate a lot."
                : settings.Engine == "google" ? "Google's official service. Steadier than the free one, and needs a Google Cloud account and key." : "Often the most natural wording for European and East Asian languages. Covers fewer languages, and needs a DeepL account and key.";
            if (own) key.Text = settings.Key;
        }
        void Commit() { settings.Save(); changed(); }

        /// <summary>Brings every control in line with the settings, which the tray menu can also change.</summary>
        public void Sync()
        {
            power.Value = settings.Enabled; from.Code = settings.From; to.Code = settings.To;
            when.Index = settings.AsIType ? 0 : 1; wait.Index = settings.PauseMs <= 600 ? 0 : settings.PauseMs <= 900 ? 1 : 2; wait.Visible = waitLabel.Visible = settings.AsIType;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e); var g = e.Graphics; g.DrawImage(icon, Look.S(M), Look.S(14)); g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAlias;
            using (var b = new SolidBrush(Look.Text)) g.DrawString("TrAI", title, b, Look.S(M + 36), Look.S(15));
        }
        protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); Native.RoundCorners(Handle); }
        protected override CreateParams CreateParams { get { var c = base.CreateParams; c.Style |= 0x20000; c.ClassStyle |= 0x20000; return c; } } // taskbar minimise, drop shadow
        protected override void OnFormClosing(FormClosingEventArgs e) { if (!ReallyClose && e.CloseReason == CloseReason.UserClosing) { e.Cancel = true; Hide(); } base.OnFormClosing(e); }
    }
}
