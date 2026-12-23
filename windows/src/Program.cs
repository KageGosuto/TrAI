using System;
using System.Drawing;
using System.Linq;
using System.Threading;
using System.Windows.Forms;

namespace TrAI
{
    static class Program
    {
        [STAThread]
        static void Main(string[] args)
        {
            bool first; using (var one = new Mutex(true, "TrAI.ChatTranslator", out first)) using (var show = new EventWaitHandle(false, EventResetMode.AutoReset, "TrAI.ChatTranslator.Show"))
            {
                // Straight after an update the old copy is still closing, so wait for it.
                if (!first && args.Contains("--updated")) try { first = one.WaitOne(15000); } catch (AbandonedMutexException) { first = true; }
                if (!first) { show.Set(); return; }
                Application.EnableVisualStyles(); Application.SetCompatibleTextRenderingDefault(false);
                Application.Run(new Tray(args.Contains("--tray"), show));
            }
        }
    }

    sealed class Tray : ApplicationContext
    {
        readonly Updater updater = new Updater(Application.ExecutablePath); readonly System.Windows.Forms.Timer clock = new System.Windows.Forms.Timer { Interval = 15000 }; DateTime nextCheck = DateTime.UtcNow.AddSeconds(10), nextInstall;
        readonly Settings settings = Settings.Load(); readonly Translator translator = new Translator(); readonly Engine engine; readonly NotifyIcon icon; readonly MainForm form; readonly BubbleForm bubble = new BubbleForm(); readonly TheirsForm theirs = new TheirsForm(); readonly Reader reader;

        public Tray(bool quiet, EventWaitHandle show)
        {
            engine = new Engine(settings, translator); IntPtr h = bubble.Handle;
            engine.Bubble += b => bubble.BeginInvoke(new Action(() => bubble.Display(b)));
            reader = new Reader(settings, translator, MakeScreen()); h = theirs.Handle; reader.Heard += t => theirs.BeginInvoke(new Action(() => theirs.Display(t))); engine.Front += reader.Front; engine.Sent += reader.Sent;
            engine.Problem += m => bubble.BeginInvoke(new Action(() => icon.ShowBalloonTip(8000, "TrAI", m, ToolTipIcon.Warning)));
            form = new MainForm(settings, translator, updater, () => InstallNow(true), () => { engine.Refresh(); Menu(); });
            icon = new NotifyIcon { Icon = Look.AppIcon(), Text = "TrAI chat translator", Visible = true }; icon.MouseClick += (o, e) => { if (e.Button == MouseButtons.Left) Open(); };
            Menu(); reader.Start(); engine.Start(); h = form.Handle;
            ThreadPool.RegisterWaitForSingleObject(show, (o, t) => form.BeginInvoke(new Action(Open)), null, -1, false);
            if (!quiet) Open();
            updater.CleanUp(); clock.Tick += (o, e) => Tick(); clock.Start();
        }

        /// <summary>Check every few hours. Install only when nobody is typing, so an update never lands mid-message.</summary>
        async void Tick()
        {
            if (!settings.AutoUpdate) return;
            if (updater.Ready == null && DateTime.UtcNow >= nextCheck) { nextCheck = DateTime.UtcNow.AddHours(4); await updater.Check(); }
            if (updater.Ready != null && Updater.IdleSeconds >= 30 && Form.ActiveForm == null && DateTime.UtcNow >= nextInstall) { nextInstall = DateTime.UtcNow.AddHours(4); InstallNow(form.Visible); }
        }
#if FAKE && !LIVE    // end-to-end tests only: the conversation comes from a file
        static Reader.IScreen MakeScreen() { return new FileScreen(); }
        sealed class FileScreen : Reader.IScreen { public Reader.View Look(IntPtr w, bool must) { var v = new Reader.View { Area = new System.Drawing.Rectangle(70, 110, 680, 260), Empty = true }; int y = 0; foreach (var l in System.IO.File.ReadAllLines("C:\\incoming.txt")) v.Pieces.Add(new Piece { Text = l, Group = "g" + y, Box = new System.Drawing.Rectangle(0, y += 20, 100, 18) }); return v; } }
#else
        static Reader.IScreen MakeScreen() { return new UiaScreen(); }
#endif
        void InstallNow(bool window) { if (updater.Install(window)) Quit(); }
        void Quit() { clock.Stop(); icon.Visible = false; reader.Dispose(); engine.Dispose(); form.ReallyClose = true; ExitThread(); }
        void Open() { form.Sync(); form.Show(); if (form.WindowState == FormWindowState.Minimized) form.WindowState = FormWindowState.Normal; form.Activate(); }

        void Menu()
        {
            if (icon == null) return;
            var m = new ContextMenuStrip { Renderer = new ToolStripProfessionalRenderer(new MenuColours()) { RoundedEdges = false }, BackColor = Look.Surface, ForeColor = Look.Text, Font = Look.Body(14) };
            m.HandleCreated += (o, e) => Native.RoundCorners(m.Handle); m.Items.Add("Open TrAI", null, (o, e) => Open());
            icon.Text = settings.Enabled ? "TrAI is on" : "TrAI is off";
            m.Items.Add(new ToolStripSeparator());
            foreach (var c in new[] { settings.To }.Concat(settings.Recent).Distinct().Where(c => c != "auto").Take(5))
            { var code = c; m.Items.Add(new ToolStripMenuItem("They read " + Language.Find(c).Name, null, (o, e) => { settings.To = code; settings.Use(code); settings.Save(); engine.Refresh(); form.Sync(); Menu(); }) { Checked = c == settings.To }); }
            m.Items.Add(new ToolStripSeparator()); m.Items.Add("Quit TrAI", null, (o, e) => Quit());
            var old = icon.ContextMenuStrip; icon.ContextMenuStrip = m; if (old != null) form.BeginInvokeIfReady(old.Dispose);
        }
    }

    sealed class MenuColours : ProfessionalColorTable
    {
        public override Color MenuItemSelected { get { return Look.Raised; } }
        public override Color MenuItemBorder { get { return Look.Raised; } }
        public override Color MenuBorder { get { return Look.Line; } }
        public override Color ToolStripDropDownBackground { get { return Look.Surface; } }
        public override Color ImageMarginGradientBegin { get { return Look.Surface; } }
        public override Color ImageMarginGradientMiddle { get { return Look.Surface; } }
        public override Color ImageMarginGradientEnd { get { return Look.Surface; } }
        public override Color SeparatorDark { get { return Look.Line; } }
        public override Color SeparatorLight { get { return Look.Surface; } }
        public override Color CheckBackground { get { return Look.They; } }
        public override Color CheckSelectedBackground { get { return Look.They; } }
        public override Color ButtonSelectedBorder { get { return Look.They; } }
    }

    static class Ext { public static void BeginInvokeIfReady(this Control c, Action a) { if (c != null && c.IsHandleCreated) c.BeginInvoke(a); } }
}
