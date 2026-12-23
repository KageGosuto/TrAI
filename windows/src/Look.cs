using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace TrAI
{
    /// <summary>One palette with a meaning: apricot is always your words, ice blue is always what they read.</summary>
    static class Look
    {
        public static readonly Color Base = C(0x12262E), Surface = C(0x1A343E), Raised = C(0x244652), Line = C(0x36606F),
            Text = C(0xF0F7F7), Muted = C(0xA3BDC4), You = C(0xFFB27D), They = C(0x9ADFFF), Ink = C(0x0D1C22), Bad = C(0xFF9B9B);
        static Color C(int rgb) { return Color.FromArgb(255, (rgb >> 16) & 255, (rgb >> 8) & 255, rgb & 255); }

        static readonly PrivateFontCollection fonts = new PrivateFontCollection();
        static readonly float scale;
        static readonly string body;

        static Look()
        {
            using (var g = Graphics.FromHwnd(IntPtr.Zero)) scale = g.DpiX / 96f;
            try
            {
                using (var s = typeof(Look).Assembly.GetManifestResourceStream("display.ttf"))
                {
                    var b = new byte[s.Length]; s.Read(b, 0, b.Length);
                    IntPtr p = Marshal.AllocHGlobal(b.Length); Marshal.Copy(b, 0, p, b.Length); // GDI+ needs it for the life of the app
                    fonts.AddMemoryFont(p, b.Length);
                }
            }
            catch (Exception) { }
            using (var f = new Font("Segoe UI Variable Text", 9)) body = f.Name == "Segoe UI Variable Text" ? f.Name : "Segoe UI";
        }

        public static int S(double v) { return (int)Math.Round(v * scale); }
        public static Font Display(float px) { return fonts.Families.Length > 0 ? new Font(fonts.Families[0], px * scale, FontStyle.Regular, GraphicsUnit.Pixel) : new Font(body, px * scale, FontStyle.Bold, GraphicsUnit.Pixel); }
        public static Font Body(float px, bool bold = false) { return new Font(body, px * scale, bold ? FontStyle.Bold : FontStyle.Regular, GraphicsUnit.Pixel); }
        public static Image Icon(int size)
        {
            using (var big = Image.FromStream(typeof(Look).Assembly.GetManifestResourceStream("icon.png")))
            {
                var b = new Bitmap(size, size);
                using (var g = Graphics.FromImage(b)) { g.InterpolationMode = InterpolationMode.HighQualityBicubic; g.PixelOffsetMode = PixelOffsetMode.HighQuality; g.DrawImage(big, 0, 0, size, size); }
                return b;
            }
        }
        public static Icon AppIcon() { return new Icon(typeof(Look).Assembly.GetManifestResourceStream("app.ico")); }

        public static GraphicsPath Round(RectangleF r, float rad, bool sharpBottomLeft = false, bool sharpBottomRight = false)
        {
            var p = new GraphicsPath(); float d = Math.Max(1, Math.Min(rad * 2, Math.Min(r.Width, r.Height))), s = Math.Min(d, S(8));
            p.AddArc(r.X, r.Y, d, d, 180, 90); p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            float a = sharpBottomRight ? s : d, b = sharpBottomLeft ? s : d;
            p.AddArc(r.Right - a, r.Bottom - a, a, a, 0, 90); p.AddArc(r.X, r.Bottom - b, b, b, 90, 90);
            p.CloseFigure(); return p;
        }
        public static void Fill(Graphics g, RectangleF r, float rad, Color c, Color? border = null)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias; g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            using (var p = Round(r, rad)) using (var b = new SolidBrush(c)) g.FillPath(b, p);
            if (border != null)
                using (var p = Round(RectangleF.Inflate(r, -0.75f, -0.75f), rad)) using (var pen = new Pen(border.Value, 1.5f)) g.DrawPath(pen, p);
        }
        public static Color Mix(Color a, Color b, double t) { return Color.FromArgb((int)(a.R + (b.R - a.R) * t), (int)(a.G + (b.G - a.G) * t), (int)(a.B + (b.B - a.B) * t)); }

        public const TextFormatFlags Left = TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding;
        public const TextFormatFlags Centre = TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding;
        public const TextFormatFlags Wrap = TextFormatFlags.Left | TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding;
    }

    /// <summary>Base for everything we draw ourselves: hover, press, keyboard focus and screen-reader role in one place.</summary>
    abstract class Drawn : Control
    {
        protected bool Hot, Pressed;
        protected Drawn()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw | ControlStyles.Selectable | ControlStyles.SupportsTransparentBackColor, true);
            BackColor = Look.Base; ForeColor = Look.Text; Font = Look.Body(14); Cursor = Cursors.Hand; TabStop = true;
        }
        protected override void OnMouseEnter(EventArgs e) { Hot = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { Hot = Pressed = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e) { Pressed = true; if (TabStop) Focus(); Invalidate(); base.OnMouseDown(e); }
        protected override void OnMouseUp(MouseEventArgs e) { Pressed = false; Invalidate(); base.OnMouseUp(e); }
        protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
        protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }
        protected override void OnTextChanged(EventArgs e) { AccessibleName = Text; Invalidate(); base.OnTextChanged(e); }
        protected override void OnKeyDown(KeyEventArgs e) { if (e.KeyCode == Keys.Space || e.KeyCode == Keys.Enter) { e.Handled = e.SuppressKeyPress = true; OnClick(EventArgs.Empty); } base.OnKeyDown(e); }
        protected void FocusRing(Graphics g, RectangleF r, float rad)
        {
            if (!Focused || !ShowFocusCues) return;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (var p = Look.Round(RectangleF.Inflate(r, -1.5f, -1.5f), rad)) using (var pen = new Pen(Look.Text, Look.S(2))) g.DrawPath(pen, p);
        }
    }

    sealed class Btn : Drawn
    {
        public Color Fore = Look.Text, Back = Look.Raised; public bool Quiet; public string Glyph;
        public Btn(string text) { Text = text; AccessibleName = text; AccessibleRole = AccessibleRole.PushButton; Font = Look.Body(14, true); }
        public int Fit() { return TextRenderer.MeasureText(Text, Font).Width + Look.S(28); }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; var r = new RectangleF(0, 0, Width, Height); float rad = Look.S(10);
            Color b = Quiet ? (Hot ? Look.Raised : Parent.BackColor) : Pressed ? Look.Mix(Back, Color.Black, .12) : Hot ? Look.Mix(Back, Color.White, .10) : Back;
            Look.Fill(g, r, rad, b);
            if (Glyph != null) Glyphs.Draw(g, Glyph, ClientRectangle, Fore); else TextRenderer.DrawText(g, Text, Font, ClientRectangle, Fore, Look.Centre);
            FocusRing(g, r, rad);
        }
    }

    static class Glyphs
    {
        public static void Draw(Graphics g, string name, Rectangle r, Color c)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias; float x = r.X + r.Width / 2f, y = r.Y + r.Height / 2f, u = Look.S(1);
            using (var p = new Pen(c, 1.8f * u) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
                switch (name)
                {
                    case "close": g.DrawLine(p, x - 5 * u, y - 5 * u, x + 5 * u, y + 5 * u); g.DrawLine(p, x + 5 * u, y - 5 * u, x - 5 * u, y + 5 * u); break;
                    case "min": g.DrawLine(p, x - 5 * u, y, x + 5 * u, y); break;
                    case "down": g.DrawLines(p, new[] { new PointF(x - 5 * u, y - 2 * u), new PointF(x, y + 3 * u), new PointF(x + 5 * u, y - 2 * u) }); break;
                    case "back": g.DrawLines(p, new[] { new PointF(x + 3 * u, y - 6 * u), new PointF(x - 3 * u, y), new PointF(x + 3 * u, y + 6 * u) }); break;
                    case "swap":
                        g.DrawLine(p, x - 8 * u, y - 4 * u, x + 8 * u, y - 4 * u); g.DrawLines(p, new[] { new PointF(x + 4 * u, y - 8 * u), new PointF(x + 8 * u, y - 4 * u), new PointF(x + 4 * u, y) });
                        g.DrawLine(p, x - 8 * u, y + 5 * u, x + 8 * u, y + 5 * u); g.DrawLines(p, new[] { new PointF(x - 4 * u, y + 1 * u), new PointF(x - 8 * u, y + 5 * u), new PointF(x - 4 * u, y + 9 * u) }); break;
                }
        }
    }

    sealed class Toggle : Drawn
    {
        bool value; double at; readonly Timer anim = new Timer { Interval = 12 };
        public event Action<bool> Changed;
        public bool Value { get { return value; } set { this.value = value; at = value ? 1 : 0; Invalidate(); } }
        public Toggle(string text)
        {
            Text = text; AccessibleRole = AccessibleRole.CheckButton; Font = Look.Body(14);
            anim.Tick += (o, e) => { double to = this.value ? 1 : 0; at += (to - at) * .35; if (Math.Abs(to - at) < .02) { at = to; anim.Stop(); } Invalidate(); };
        }
        protected override AccessibleObject CreateAccessibilityInstance() { return new Acc(this); }
        sealed class Acc : ControlAccessibleObject { readonly Toggle t; public Acc(Toggle t) : base(t) { this.t = t; } public override AccessibleStates State { get { return base.State | (t.value ? AccessibleStates.Checked : 0); } } }
        protected override void OnClick(EventArgs e) { value = !value; if (SystemInformation.IsMenuAnimationEnabled) anim.Start(); else at = value ? 1 : 0; Invalidate(); if (Changed != null) Changed(value); base.OnClick(e); }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; g.Clear(Parent.BackColor); int w = Look.S(40), h = Look.S(24); float y = (Height - h) / 2f, x = Width - w - 1;
            TextRenderer.DrawText(g, Text, Font, new Rectangle(0, 0, (int)x - Look.S(12), Height), value ? Look.Text : Look.Muted, Look.Left);
            var r = new RectangleF(x, y, w, h);
            Look.Fill(g, r, h / 2f, Look.Mix(Hot ? Look.Line : Look.Raised, Look.They, at), at < .5 ? Look.Line : (Color?)null);
            float k = h - Look.S(8); using (var b = new SolidBrush(Look.Mix(Look.Muted, Look.Ink, at))) g.FillEllipse(b, x + Look.S(4) + (float)((w - h) * at), y + Look.S(4), k, k);
            FocusRing(g, RectangleF.Inflate(r, 1, 1), h / 2f);
        }
    }

    /// <summary>The one switch: a large power button with its state written beside it.</summary>
    sealed class Power : Drawn
    {
        bool value; public event Action<bool> Changed; readonly Font big = Look.Display(26), small = Look.Body(15);
        public bool Value { get { return value; } set { this.value = value; Text = value ? "TrAI is on" : "TrAI is off"; Invalidate(); } }
        public Power() { AccessibleRole = AccessibleRole.CheckButton; }
        protected override AccessibleObject CreateAccessibilityInstance() { return new Acc(this); }
        sealed class Acc : ControlAccessibleObject { readonly Power t; public Acc(Power t) : base(t) { this.t = t; } public override AccessibleStates State { get { return base.State | (t.value ? AccessibleStates.Checked : 0); } } }
        protected override void OnClick(EventArgs e) { Value = !value; if (Changed != null) Changed(value); base.OnClick(e); }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; g.Clear(Parent.BackColor); var r = new RectangleF(0, 0, Width, Height); Look.Fill(g, r, Look.S(24), Hot ? Look.Mix(Look.Surface, Look.Raised, .5) : Look.Surface);
            float d = Look.S(92), x = Look.S(24), y = (Height - d) / 2f; if (Pressed) { x += d * .02f; y += d * .02f; d *= .96f; }
            Color fill = value ? Look.They : Look.Raised, ink = value ? Look.Ink : Look.Muted;
            using (var b = new SolidBrush(fill)) g.FillEllipse(b, x, y, d, d);
            if (!value) using (var p = new Pen(Look.Line, Look.S(2))) g.DrawEllipse(p, x + 1, y + 1, d - 2, d - 2);
            float k = d * .36f, cx = x + d / 2, cy = y + d / 2 + d * .02f;
            using (var p = new Pen(ink, d * .062f) { StartCap = LineCap.Round, EndCap = LineCap.Round }) { g.DrawArc(p, cx - k / 1.45f, cy - k / 1.45f, k * 1.38f, k * 1.38f, -52, 284); g.DrawLine(p, cx, cy - k * .92f, cx, cy - k * .12f); }
            int tx = (int)(Look.S(24) + Look.S(92) + Look.S(24)); g.TextRenderingHint = TextRenderingHint.AntiAlias;
            using (var b = new SolidBrush(value ? Look.Text : Look.Muted)) g.DrawString(Text, big, b, tx - Look.S(4), Height / 2f - Look.S(42));
            TextRenderer.DrawText(g, value ? "Whatever you type, in any app, is translated. Press to turn it off." : "Your typing is left as it is. Press to turn it on.", small, new Rectangle(tx, Height / 2 + Look.S(2), Width - tx - Look.S(20), Look.S(44)), Look.Muted, Look.Wrap);
            FocusRing(g, r, Look.S(24));
        }
    }

    sealed class Segments : Drawn
    {
        readonly string[] items; int index; public event Action<int> Changed;
        public int Index { get { return index; } set { index = value; AccessibleDescription = items[value]; Invalidate(); } }
        public Segments(string name, params string[] items) { this.items = items; AccessibleName = name; AccessibleRole = AccessibleRole.RadioButton; Font = Look.Body(14, true); }
        protected override bool IsInputKey(Keys k) { return k == Keys.Left || k == Keys.Right || base.IsInputKey(k); }
        protected override void OnKeyDown(KeyEventArgs e) { if (e.KeyCode == Keys.Left && index > 0) Pick(index - 1); else if (e.KeyCode == Keys.Right && index < items.Length - 1) Pick(index + 1); else if (e.KeyCode != Keys.Space && e.KeyCode != Keys.Enter) base.OnKeyDown(e); }
        protected override void OnMouseDown(MouseEventArgs e) { base.OnMouseDown(e); Pick(Math.Max(0, Math.Min(items.Length - 1, e.X * items.Length / Math.Max(1, Width)))); }
        void Pick(int i) { if (i == index) return; Index = i; if (Changed != null) Changed(i); }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; float rad = Look.S(10); Look.Fill(g, new RectangleF(0, 0, Width, Height), rad, Look.Surface);
            float w = Width / (float)items.Length; int m = Look.S(4);
            Look.Fill(g, new RectangleF(index * w + m, m, w - 2 * m, Height - 2 * m), Look.S(7), Look.Line);
            for (int i = 0; i < items.Length; i++) TextRenderer.DrawText(g, items[i], Font, Rectangle.Round(new RectangleF(i * w + m, 0, w - 2 * m, Height)), i == index ? Look.Text : Look.Muted, Look.Centre);
            FocusRing(g, new RectangleF(0, 0, Width, Height), rad);
        }
    }

    /// <summary>The big coloured language name that opens the picker.</summary>
    sealed class LangButton : Drawn
    {
        readonly string label; readonly Color colour; string code; readonly bool auto; readonly Settings settings;
        public event Action<string> Picked;
        public string Code { get { return code; } set { code = value; Text = label + " " + Language.Find(value).Name; Invalidate(); } }
        public LangButton(string label, Color colour, bool auto, Settings s) { this.label = label; this.colour = colour; this.auto = auto; settings = s; AccessibleRole = AccessibleRole.ButtonDropDown; }
        protected override void OnClick(EventArgs e)
        {
            base.OnClick(e);
            LanguagePicker.Open(this, settings, code, auto, colour, c => { Code = c; settings.Use(c); if (Picked != null) Picked(c); });
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; g.Clear(Parent.BackColor); if (Hot) Look.Fill(g, new RectangleF(0, 0, Width, Height), Look.S(12), Look.Surface);
            int p = Look.S(12); g.TextRenderingHint = TextRenderingHint.AntiAlias;
            using (var f = Look.Body(14)) TextRenderer.DrawText(g, label, f, new Rectangle(p, Look.S(8), Width - p, Look.S(20)), Look.Muted, Look.Left);
            string name = Language.Find(code).Name; float size = 34, room = Width - p * 2 - Look.S(26); Font big = Look.Display(size);
            while (size > 18 && g.MeasureString(name, big, 9999, StringFormat.GenericTypographic).Width > room) { big.Dispose(); big = Look.Display(size -= 2); }
            float w = g.MeasureString(name, big, 9999, StringFormat.GenericTypographic).Width;
            using (var b = new SolidBrush(colour)) using (var sf = new StringFormat(StringFormat.GenericTypographic) { LineAlignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoWrap | StringFormatFlags.NoClip }) g.DrawString(name, big, b, new RectangleF(p, Look.S(28), Width, Look.S(46)), sf);
            big.Dispose();
            Glyphs.Draw(g, "down", new Rectangle((int)(p + w + Look.S(8)), Look.S(30), Look.S(18), Look.S(46)), colour);
            FocusRing(g, new RectangleF(0, 0, Width, Height), Look.S(12));
        }
    }
}
