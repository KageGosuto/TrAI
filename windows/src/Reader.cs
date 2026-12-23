using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace TrAI
{
    /// <summary>One element of an app's window, as the app describes it to screen readers.</summary>
    public interface INode { string Id { get; } string Name { get; } string Kind { get; } Rectangle Box { get; } INode Parent { get; } IList<INode> Children { get; } INode Whole(); }

    public static class Finder
    {
        /// <summary>The conversation is the big area right above the box the person writes in.</summary>
        public static INode Above(INode box)
        {
            var b = box.Box; if (b.Width < 40) return null; var at = box;
            for (int up = 0; up < 14 && (at = at.Parent) != null; up++)
            {
                INode best = null; long size = 0;
                foreach (var c in at.Children)
                {
                    var r = c.Box; int wide = Math.Min(r.Right, b.Right) - Math.Max(r.Left, b.Left);
                    if (r.Height < 90 || r.Bottom > b.Top + b.Height / 2 + 12 || wide < Math.Min(r.Width, b.Width) * .6) continue;
                    if ((long)r.Width * r.Height > size) { size = (long)r.Width * r.Height; best = c; }
                }
                if (best != null) return best;
            }
            return null;
        }

        static readonly HashSet<string> Skip = new HashSet<string> { "Button", "Edit", "ComboBox", "ToolBar", "MenuBar", "Menu", "MenuItem", "ScrollBar", "Image", "CheckBox", "Slider", "ProgressBar" };
        static readonly HashSet<string> Items = new HashSet<string> { "ListItem", "DataItem", "TreeItem" };

        /// <summary>The text on show in a conversation, in reading order. Takes the area already loaded in full.</summary>
        public static List<Piece> Read(INode area, Rectangle view) { var all = new List<Piece>(); int n = 0; Walk(area, "", false, view, all, ref n, 0); return all; }
        static bool Mention(string s) { return s != null && s.Length > 1 && (s[0] == '@' || s[0] == '#'); }      // Discord makes these buttons
        static void Walk(INode e, string group, bool exact, Rectangle view, List<Piece> all, ref int n, int deep)
        {
            if (deep > 60 || all.Count > 3000) return; string kind = e.Kind; if (deep > 0 && Skip.Contains(kind) && !(group != "" && kind == "Button" && Mention(e.Name))) return;
            string id = e.Id ?? ""; var r = e.Box;
            if (id.StartsWith("message-content-", StringComparison.Ordinal)) { group = id; exact = true; }      // Discord names every message
            else if (!exact && Items.Contains(kind)) group = "item" + n++;
            if (r.Height > 0 && (r.Bottom <= view.Top || r.Top >= view.Bottom)) return;
            var kids = e.Children;
            if (kids.Count == 0) { string t = e.Name; if (!string.IsNullOrWhiteSpace(t) && r.Width > 0 && (kind == "Text" || kind == "Button" || Items.Contains(kind) || exact)) all.Add(new Piece { Group = group, Exact = exact, Text = t, Box = r }); return; }
            foreach (var c in kids) Walk(c, group, exact, view, all, ref n, deep + 1);
        }
    }

    public sealed class Heard { public string Original, Text, From; }
    public sealed class TheirState { public List<Heard> Messages; public string Error; public IntPtr Window; public Rectangle Area; }

    /// <summary>Follows the conversation in front, translates what the other person writes, and stays out of anything that is not a chat.</summary>
    public sealed class Reader : IDisposable
    {
        public interface IScreen { Reader.View Look(IntPtr window, bool mustBeEmptyBox); }
        public sealed class View { public List<Piece> Pieces = new List<Piece>(); public Rectangle Area; public string Place = ""; public bool Empty; }

        readonly Settings settings; readonly Translator translator; readonly IScreen screen; readonly Thread thread; readonly AutoResetEvent wake = new AutoResetEvent(false);
        readonly Incoming talk = new Incoming(); readonly object gate = new object(); readonly HashSet<string> chats = new HashSet<string>(); readonly List<string> sent = new List<string>();
        IntPtr window; string app = ""; bool on, complained; int check; volatile bool stop; DateTime rest; List<Said> pending = new List<Said>(); string at;
        public event Action<TheirState> Heard;      // null hides. Raised on the reader's thread.

        public Reader(Settings s, Translator t, IScreen screen) { settings = s; translator = t; this.screen = screen; thread = new Thread(Run) { IsBackground = true, Name = "TrAI reader" }; }
        public void Start() { thread.Start(); }
        public void Dispose() { stop = true; wake.Set(); }

        /// <summary>The engine reports which window is in front, and whether TrAI works there.</summary>
        public void Front(IntPtr w, string exe, bool active)
        {
            bool moved; lock (gate) { moved = w != window || !active; if (w != window) check = 0; window = w; app = exe; on = active; }
            if (moved && Heard != null) Heard(null);
            wake.Set();
        }
        /// <summary>The person pressed Enter on this text. If that empties the box and the text turns up above it, this is a chat even if we never heard of the app.</summary>
        public void Sent(string text) { lock (gate) { sent.Add(text); check = 3; } wake.Set(); }

        static readonly Regex Known = new Regex(@"\b(discord|whatsapp|messenger|telegram|slack|microsoft teams|google chat|instagram.*(chat|direct|messages))\b", RegexOptions.IgnoreCase);
        static readonly HashSet<string> Browsers = new HashSet<string> { "chrome", "msedge", "firefox", "brave", "opera", "vivaldi", "arc", "chromium", "librewolf", "waterfox", "zen" };
        public static bool ChatPage(string exe, string title) { return Browsers.Contains(exe) && Known.IsMatch(title ?? ""); }
        /// <summary>A browser is many places at once, so remember the page and not just the window. Unread counts come and go.</summary>
        static string PlaceOf(IntPtr w, string exe) { return w + "|" + (Browsers.Contains(exe) ? Regex.Replace(Native.TitleOf(w), @"[\d()•*●\s]+", " ").Trim() : ""); }

        void Run()
        {
            int next = 1000;
            while (!stop)
            {
                wake.WaitOne(next); if (stop) return; next = 1000;
                try { next = Once(); } catch (Exception) { next = 3000; }     // a window that closed halfway through a look
            }
        }

        int Once()
        {
            IntPtr w; string exe; bool look, justSent; lock (gate) { w = window; exe = app; look = on; justSent = check > 0; if (justSent) check--; foreach (var s in sent) talk.Sent(s); sent.Clear(); }
            if (!look || !settings.ReadTheirs || w == IntPtr.Zero) return Timeout.Infinite;
            string place = PlaceOf(w, exe); bool chat = Settings.IsChat(exe) || (Browsers.Contains(exe) && ChatPage(exe, Native.TitleOf(w))) || chats.Contains(place);
            if (chat) lock (gate) check = 0;
            if (!chat && !justSent) return Browsers.Contains(exe) ? 1500 : Timeout.Infinite;     // a browser can turn to a chat without changing window
            if (justSent) Thread.Sleep(350);
            var clock = System.Diagnostics.Stopwatch.StartNew(); var view = screen.Look(w, !chat);
            if (!chat) { if (view == null || !view.Empty || !Incoming.Messages(view.Pieces).Any(talk.Mine)) return 900; chats.Add(place); }
            if (view == null) return 2000;
            int wait = (int)Math.Max(900, Math.Min(6000, clock.ElapsedMilliseconds * 6));       // never more than a small share of the computer's time
            if (DateTime.UtcNow < rest) return wait;
            if (at != place + view.Place) { at = place + view.Place; pending.Clear(); }
            var fresh = pending.Concat(talk.Look(at, Incoming.Messages(view.Pieces))).ToList(); pending.Clear(); if (fresh.Count == 0) return wait;

            var got = new List<Heard>(); string error = null;
            for (int i = 0; i < fresh.Count; i++)
            {
                var m = fresh[i];
                try
                {
                    var h = translator.Hear(m.Text, settings.Mine, settings.To, settings.Engine, settings.Key, CancellationToken.None).GetAwaiter().GetResult();
                    if (h.From != settings.Mine && Incoming.Plain(h.Text) != Incoming.Plain(m.Text)) got.Add(h);
                    complained = false;
                }
                catch (Exception e) { error = Translator.Explain(e); rest = DateTime.UtcNow.AddSeconds(20); pending = fresh.Skip(Math.Max(i, fresh.Count - 6)).ToList(); break; }
                lock (gate) if (w != window || !on || !settings.ReadTheirs) return 200;
            }
            if (error != null) { if (complained) error = null; complained = true; }      // say it once, then keep trying quietly
            if ((got.Count > 0 || error != null) && Heard != null) Heard(new TheirState { Messages = got, Error = got.Count > 0 ? null : error, Window = w, Area = view.Area });
            return wait;
        }
    }
}
