using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Automation;

namespace TrAI
{
    /// <summary>Runs TrAI against a real browser on real Windows: live browser.exe page.html TrAI.exe picturefolder</summary>
    static class Live
    {
        delegate bool Each(IntPtr h, IntPtr l);
        [DllImport("user32.dll")] static extern bool EnumWindows(Each f, IntPtr l);
        [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
        [DllImport("user32.dll")] static extern bool SetCursorPos(int x, int y);
        [DllImport("user32.dll")] static extern void mouse_event(uint f, int x, int y, uint d, IntPtr e);
        static int bad; static string shots;
        static void Ok(bool good, string what, string got = "") { Console.WriteLine((good ? "ok   " : "FAIL ") + what + (good && got == "" ? "" : "   [" + got + "]")); if (!good) bad++; }
        static IntPtr Find(string title, bool visible = true) { IntPtr hit = IntPtr.Zero; EnumWindows((h, l) => { if (Native.TitleOf(h).StartsWith(title) && (!visible || IsWindowVisible(h))) hit = h; return hit == IntPtr.Zero; }, IntPtr.Zero); return hit; }
        static bool Until(Func<bool> f, int ms) { var s = Stopwatch.StartNew(); while (s.ElapsedMilliseconds < ms) { try { if (f()) return true; } catch (Exception) { } Thread.Sleep(150); } return false; }
        static void Shot(string name) { var b = System.Windows.Forms.Screen.PrimaryScreen.Bounds; using (var i = new Bitmap(b.Width, b.Height)) using (var g = Graphics.FromImage(i)) { g.CopyFromScreen(b.Location, Point.Empty, b.Size); i.Save(Path.Combine(shots, name + ".png")); using (var half = new Bitmap(i, 640, 480)) using (var m = new MemoryStream()) { half.Save(m, System.Drawing.Imaging.ImageFormat.Jpeg); Console.WriteLine("picture " + name + " " + Convert.ToBase64String(m.ToArray())); } } }
        static void Click(int x, int y) { SetCursorPos(x, y); Thread.Sleep(60); mouse_event(2, 0, 0, 0, IntPtr.Zero); mouse_event(4, 0, 0, 0, IntPtr.Zero); Thread.Sleep(250); }
        static void Type(string s) { foreach (char c in s) { var l = new List<Native.INPUT>(); if (c == '\n') Native.AddPress(l, 13, IntPtr.Zero); else if (c == ' ') Native.AddPress(l, 32, IntPtr.Zero); else Native.AddPress(l, char.ToUpperInvariant(c), IntPtr.Zero); Native.Send(l); Thread.Sleep(35); } }
        static string Said(Reader.IScreen s, IntPtr w) { var v = s.Look(w, false); return v == null ? "(nothing)" : string.Join("|", Incoming.Messages(v.Pieces).Select(m => m.Text)); }
        static string Panel() { var h = Find("TrAI: what they wrote"); return h == IntPtr.Zero ? "" : AutomationElement.FromHandle(h).Current.Name; }

        static void Dump(AutomationElement e, int deep) { var c = e.Current; Console.WriteLine("tree: " + new string(' ', deep * 2) + c.ControlType.ProgrammaticName + " id=" + c.AutomationId + " [" + c.Name + "] control=" + c.IsControlElement); for (var k = TreeWalker.RawViewWalker.GetFirstChild(e); k != null; k = TreeWalker.RawViewWalker.GetNextSibling(k)) Dump(k, deep + 1); }

        [STAThread]
        static int Main(string[] a)
        {
            Console.OutputEncoding = Encoding.UTF8; shots = a[3]; Directory.CreateDirectory(shots); string profile = Path.Combine(Path.GetTempPath(), "p" + Guid.NewGuid().ToString("N"));
            Process.Start(a[0], "--user-data-dir=\"" + profile + "\" --no-first-run --no-default-browser-check --disable-sync --window-position=40,40 --window-size=900,680 --app=\"file:///" + a[1].Replace('\\', '/') + "\"");
            IntPtr w = IntPtr.Zero; if (!Until(() => (w = Find("Discord")) != IntPtr.Zero, 40000)) { Shot("nowindow"); Ok(false, "browser opened"); return 1; }
            Thread.Sleep(2500); Native.SetForegroundWindow(w); Native.RECT r; Native.GetWindowRect(w, out r); Console.WriteLine("window " + Native.AppOf(w) + " " + r.L + "," + r.T + "," + r.R + "," + r.B);

            var screen = new UiaScreen(); string said = "";
            Ok(Until(() => (said = Said(screen, w)).EndsWith("¿Vienes a jugar @bob esta noche?|Trae a tu hermana"), 15000), "reads messages before the text box has the cursor", said);
            Click((r.L + r.R) / 2 + 80, r.B - 45); Ok(Until(() => (said = Said(screen, w)).EndsWith("|Trae a tu hermana"), 5000), "reads them with the cursor in the box", said);
            Ok(!said.Contains("PM") && !said.Contains("Reply") && !said.Contains("Lucía") && !said.Contains("Servers"), "leaves out names, times and buttons");
            var rows = AutomationElement.FromHandle(w).FindAll(TreeScope.Descendants, new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.ListItem)); if (rows.Count > 1) Dump(rows[rows.Count - 2], 0);
            var t = Stopwatch.StartNew(); for (int i = 0; i < 5; i++) Said(screen, w); Console.WriteLine("area " + screen.Look(w, false).Area + " in " + Native.TitleOf(w)); Console.WriteLine("one look takes " + t.ElapsedMilliseconds / 5 + " ms"); Ok(t.ElapsedMilliseconds < 5000, "looking is quick");

            var app = Process.Start(a[2], "--tray"); Thread.Sleep(3500); Native.SetForegroundWindow(w); Click((r.L + r.R) / 2 + 80, r.B - 45); string p = "";
            Ok(Until(() => (p = Panel()).Contains("In English: Trae a tu hermana"), 12000), "shows their messages in my language", p); Shot("panel");
            Type("hello friend"); Func<string> box = () => { var e = AutomationElement.FocusedElement; object v; return e.TryGetCurrentPattern(TextPattern.Pattern, out v) ? ((TextPattern)v).DocumentRange.GetText(-1).Trim() : ((ValuePattern)e.GetCurrentPattern(ValuePattern.Pattern)).Current.Value; };
            string b = ""; Ok(Until(() => (b = box()).Contains("«HELLO FRIEND» ñ"), 6000), "still translates my typing", b); Shot("typing");
            Type("\n"); Ok(Until(() => (said = Said(screen, w)).Contains("«HELLO FRIEND» ñ"), 5000), "sends it", said.Substring(Math.Max(0, said.Length - 80)));
            Ok(Until(() => (p = Panel()).Contains("In English: perfecto, nos vemos"), 9000), "their reply appears by itself", p); Ok(!p.Contains("HELLO"), "my own message is not repeated to me"); Shot("reply");
            var h = Find("TrAI: what they wrote"); if (h != IntPtr.Zero)
            {
                Native.RECT q; Native.GetWindowRect(h, out q); SetCursorPos(q.L + 60, q.T + 20); Thread.Sleep(80); mouse_event(2, 0, 0, 0, IntPtr.Zero); for (int i = 1; i <= 8; i++) { SetCursorPos(q.L + 60 - i * 15, q.T + 20 + i * 5); Thread.Sleep(25); } mouse_event(4, 0, 0, 0, IntPtr.Zero); Thread.Sleep(200);
                Native.RECT z; Native.GetWindowRect(h, out z); Ok(z.L < q.L - 80, "the card can be dragged", q.L + " to " + z.L); Ok(Native.GetForegroundWindow() == w, "and the chat keeps the cursor");
                Type("ok then"); Ok(Until(() => (b = box()).Contains("«OK THEN» ñ"), 6000), "typing goes on after touching the card", b);
                Click(z.R - 22, z.T + 20); Ok(Until(() => Find("TrAI: what they wrote") == IntPtr.Zero, 2000), "the cross closes it");
            }
            var note = Process.Start("notepad.exe"); Thread.Sleep(2500); var nw = Native.GetForegroundWindow(); Type("plain note\nsecond"); Thread.Sleep(3500); Ok(Panel() == "", "no card over " + Native.AppOf(nw), Panel()); Shot("notepad");
            Console.WriteLine("TrAI is " + (app.HasExited ? "GONE" : "running, using " + app.TotalProcessorTime.TotalSeconds.ToString("0.0") + " s of processor time")); Ok(!app.HasExited, "TrAI kept running"); try { app.Kill(); note.Kill(); } catch (Exception) { }
            Console.WriteLine(bad == 0 ? "ALL PASSED" : bad + " FAILED"); return bad;
        }
    }
}
