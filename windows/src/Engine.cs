using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace TrAI
{
    public sealed class BubbleState
    {
        public string Main = "", Hint = "";
        public bool Error, Busy, Mine;     // Mine: Main shows the person's own words, not the translation
        public Rectangle Near; public IntPtr Window;
    }

    /// <summary>
    /// Watches typing in every app and swaps it for the translation.
    /// Everything except network and accessibility calls runs on this class's own thread,
    /// so key events, timers and results can never interleave. Typed text is never stored or logged.
    /// </summary>
    public sealed class Engine : IDisposable
    {
        const int VK_BACK = 8, VK_TAB = 9, VK_RETURN = 13, VK_ESC = 27, VK_CAPS = 20;
        const int HoldLimitMs = 7000;

        readonly Settings settings; readonly Translator translator;
        readonly Message msg = new Message();
        readonly HashSet<int> mods = new HashSet<int>();
        readonly HashSet<int> swallowed = new HashSet<int>();   // pressed, eaten, not yet let go
        readonly HashSet<int> waiting = new HashSet<int>();     // pressed while keys are held back
        readonly HashSet<int> lateDown = new HashSet<int>();
        readonly List<Native.INPUT> queued = new List<Native.INPUT>(), late = new List<Native.INPUT>();
        bool replaying;
        readonly Thread thread; SynchronizationContext loop; ApplicationContext ctx;
        Native.HookProc kbProc, mouseProc; Native.WinEventProc winProc;
        IntPtr kbHook, mouseHook, evForeground;
        System.Windows.Forms.Timer pause;

        readonly uint ownPid = (uint)System.Diagnostics.Process.GetCurrentProcess().Id;
        IntPtr window; string app = ""; bool on, caps, capsDown, ime;
        bool holding; int holdId;
        bool leftover;     // earlier text in this box was left untranslated because the cursor moved
        bool token;        // inside an @mention, #channel or :emoji:, where the app shows its own picker
        bool command;      // the message is a /command
        bool selectedAll; bool fresh = true;
        bool fixing;       // the arrow keys moved the cursor back into the message
        string dead;       // accent waiting for its letter
        Task<FieldInfo> field; Rectangle near;
        CancellationTokenSource work; string readyFor, ready; bool sendAnyway;

        public event Action<BubbleState> Bubble;   // null hides it. Raised on the engine thread.
        public event Action<string> Problem;
        public event Action<IntPtr, string, bool> Front;   // window, app, whether TrAI works there
        public event Action<string> Sent;                  // what went out when Enter was pressed
        void Sending(string text) { if (text.Trim() != "" && Sent != null) Sent(text); }

        public Engine(Settings s, Translator t)
        {
            settings = s; translator = t;
            thread = new Thread(Run) { IsBackground = true, Name = "TrAI engine" };
            thread.SetApartmentState(ApartmentState.STA);
        }
        public void Start() { thread.Start(); }
        public void Refresh() { if (loop != null) loop.Post(_ => { StartOver(true); LookAtWindow(); }, null); }
        public void Dispose() { if (loop != null) loop.Send(_ => { Unhook(); ctx.ExitThread(); }, null); }

        void Run()
        {
            SynchronizationContext.SetSynchronizationContext(loop = new WindowsFormsSynchronizationContext());
            ctx = new ApplicationContext();
            pause = new System.Windows.Forms.Timer(); pause.Tick += (o, e) => { pause.Stop(); Paused(); };
            caps = (Native.GetKeyState(VK_CAPS) & 1) != 0;
            kbProc = Keyboard; mouseProc = Mouse; winProc = Foreground;
            IntPtr mod = Native.GetModuleHandle(null);
            kbHook = Native.SetWindowsHookEx(Native.WH_KEYBOARD_LL, kbProc, mod, 0);
            mouseHook = Native.SetWindowsHookEx(Native.WH_MOUSE_LL, mouseProc, mod, 0);
            evForeground = Native.SetWinEventHook(3, 3, IntPtr.Zero, winProc, 0, 0, 0);
            if (kbHook == IntPtr.Zero && Problem != null) Problem("Windows did not let TrAI watch the keyboard. Restart TrAI, or check your security software.");
            LookAtWindow();
            Application.Run(ctx);
        }
        void Unhook() { Native.UnhookWindowsHookEx(kbHook); Native.UnhookWindowsHookEx(mouseHook); Native.UnhookWinEvent(evForeground); }

        // ---- which app is in front ------------------------------------------------------------

        void Foreground(IntPtr h, uint ev, IntPtr hwnd, int o, int c, uint t, uint tm) { LookAtWindow(); }

        void LookAtWindow()
        {
            var h = Native.GetForegroundWindow();
            if (h != window) { if (holding) Release(false); StartOver(true); }
            window = h; app = h == IntPtr.Zero ? "" : Native.AppOf(h);
            uint pid; Native.GetWindowThreadProcessId(h, out pid);
            on = settings.IsOn(app) && pid != ownPid;     // our own window has its own live preview
            if (Front != null) Front(h, app, on);
            ime = h != IntPtr.Zero && IsIme(Native.LayoutOf(h));
            mods.Clear();
            foreach (int k in new[] { 0xA0, 0xA1, 0xA2, 0xA3, 0xA4, 0xA5, 0x5B, 0x5C }) if (Native.GetAsyncKeyState(k) < 0) mods.Add(k);
        }
        static bool IsIme(IntPtr hkl) { int lang = (int)(hkl.ToInt64() & 0x3FF); return lang == 0x04 || lang == 0x11 || lang == 0x12; }

        // ---- keyboard --------------------------------------------------------------------------

        IntPtr Keyboard(int code, IntPtr w, IntPtr l)
        {
            if (code >= 0)
            {
                var k = (Native.KBD)Marshal.PtrToStructure(l, typeof(Native.KBD));
                bool eat = false;
                try { if (k.extra != Native.OwnTag) eat = Key(k, (k.flags & 0x80) == 0); }
                catch (Exception) { holding = false; StartOver(true); }
                if (eat) return new IntPtr(1);
            }
            return Native.CallNextHookEx(kbHook, code, w, l);
        }

        static bool IsMod(int vk) { return (vk >= 0xA0 && vk <= 0xA5) || vk == 0x5B || vk == 0x5C || (vk >= 0x10 && vk <= 0x12); }
        bool Held(int a, int b) { return mods.Contains(a) || mods.Contains(b); }

        /// <summary>Returns true to keep the key from reaching the app.</summary>
        bool Key(Native.KBD k, bool down)
        {
            int vk = (int)k.vk;
            if (vk == VK_CAPS && k.extra != Native.ReplayTag) { if (down && !capsDown) caps = !caps; capsDown = down; }

            // The window-change notice can arrive late; never act on a key with the previous app's rules.
            if (down && Native.GetForegroundWindow() != window) LookAtWindow();

            if (replaying && k.extra != Native.ReplayTag)
            {   // Held-back keys are still going out; anything pressed now belongs after them.
                if (down || lateDown.Contains(vk)) { if (down) lateDown.Add(vk); else lateDown.Remove(vk); Keep(late, k, vk, down); return true; }
            }
            if (holding)
            {
                if (down && vk == VK_ESC) { swallowed.Add(vk); Release(false); return true; }
                if (down || waiting.Contains(vk))
                {
                    if (down) waiting.Add(vk); else waiting.Remove(vk);
                    Keep(queued, k, vk, down);
                    return true;
                }
            }
            if (IsMod(vk)) { if (down) mods.Add(vk); else mods.Remove(vk); return false; }
            if (!down) return swallowed.Remove(vk);
            if (!on) return false;

            bool eat = Down(k, vk);
            if (eat) swallowed.Add(vk);
            return eat;
        }

        static void Keep(List<Native.INPUT> list, Native.KBD k, int vk, bool down)
        {
            if (vk == 0xE7) { if (down) Native.AddText(list, ((char)k.scan).ToString(), Native.ReplayTag); }
            else if (list.Count < 400) Native.AddKey(list, vk, down, Native.ReplayTag, k.scan, (k.flags & 1) != 0);
        }

        bool Down(Native.KBD k, int vk)
        {
            bool ctrl = Held(0xA2, 0xA3), alt = Held(0xA4, 0xA5), shift = Held(0xA0, 0xA1), win = Held(0x5B, 0x5C);

            if (ctrl && !alt && vk == VK_RETURN)
            {
                if (msg.IsEmpty || !msg.ShowsTranslation) { StartOver(true); return false; }
                Hold(() => SwapThen(msg.Revert(), l => Native.AddPress(l, VK_RETURN, Native.OwnTag), true));
                return true;
            }
            string typed = null;
            if (vk == 0xE7) typed = ((char)k.scan).ToString();
            else if (!win && ctrl == alt && vk != VK_RETURN && vk != VK_BACK && vk != VK_TAB && vk != VK_ESC) typed = Text(k, shift, ctrl, alt);

            if (typed == null && (ctrl || alt || win))
            {
                if (ctrl && !alt && vk == 'C') return false;
                if (ctrl && !alt && vk == 'A') { selectedAll = true; return false; }
                if (ctrl && !alt && vk == 'V' && NeedsSwap())
                {
                    TranslateThen(l => { Native.AddKey(l, 0xA2, true, Native.OwnTag); Native.AddPress(l, 'V', Native.OwnTag); Native.AddKey(l, 0xA2, false, Native.OwnTag); }, false);
                    return true;
                }
                Break(); return false;
            }

            if (vk == VK_RETURN)
            {
                if (shift) { if (!token && !command) Typed("\n"); return false; }
                if (command || token) { bool pick = token; token = false; if (!pick) StartOver(true); return false; }
                if (sendAnyway) { Sending(msg.Box); StartOver(true); return false; }
                if (ime) { Sending("·"); StartOver(true); return false; }
                if (leftover && Settings.IsChat(app)) { Resync(); return true; }
                if (NeedsSwap()) { TranslateThen(l => Native.AddPress(l, VK_RETURN, Native.OwnTag), true); return true; }
                Sending(msg.Box); StartOver(true); return false;
            }
            if (vk == VK_BACK)
            {
                dead = null; sendAnyway = false;
                if (selectedAll) { StartOver(true); return false; }
                if (msg.IsEmpty) return false;
                var back = msg.Backspace();
                Changed();
                if (back == null) return false;
                Hold(() => SwapThen(back.Value, null, false));
                return true;
            }
            if (vk == 0x2E && selectedAll) { StartOver(true); return false; }
            if (vk == VK_TAB || (vk >= 0x21 && vk <= 0x28) || vk == 0x2E || vk == 0x2D) { bool mid = fixing || !msg.IsEmpty; Break(); fixing = mid; if (mid) leftover = true; return false; }
            if (typed == null) return false;
            if (typed.Length == 0) return false;     // an accent is waiting for its letter

            if (ime) { return false; }
            if (selectedAll) StartOver(true);
            sendAnyway = false;
            if (command) return false;
            char c = typed[0];
            bool wordStart = msg.IsEmpty || char.IsWhiteSpace(msg.Source[msg.Source.Length - 1]);
            if (fresh && c == '/') { command = true; fresh = false; return false; }
            if (token) { if (char.IsWhiteSpace(c)) token = false; return false; }
            if (wordStart && (c == '@' || c == '#' || c == ':'))
            {
                fresh = false;
                if (NeedsSwap())
                {
                    TranslateThen(l => Native.AddText(l, typed, Native.OwnTag), false, () => token = true);
                    return true;
                }
                msg.Clear(); token = true; Hide(); return false;
            }
            Typed(typed);
            return false;
        }

        string Text(Native.KBD k, bool shift, bool ctrl, bool alt)
        {
            string t; int n = Native.KeyToText(k.vk, k.scan, shift, ctrl, alt, caps, Native.LayoutOf(window), out t);
            if (n < 0) { dead = t; return ""; }
            if (n == 0 || t.Length == 0 || char.IsControl(t[0])) return null;
            if (dead == null) return t;
            string d = dead; dead = null;
            return Compose(d, t);
        }

        public static string Compose(string accent, string letter)
        {
            if (letter == " ") return accent;
            const string from = "`´^¨~¯˘˙˚˝ˇ¸˛'\"", to = "\u0300\u0301\u0302\u0308\u0303\u0304\u0306\u0307\u030A\u030B\u030C\u0327\u0328\u0301\u0308";
            int i = from.IndexOf(accent[0]);
            if (i >= 0) { string s = (letter + to[i]).Normalize(NormalizationForm.FormC); if (s.Length == 1) return s; }
            return accent + letter;
        }

        IntPtr Mouse(int code, IntPtr w, IntPtr l)
        {
            int m = w.ToInt32();
            if (code >= 0 && on && (m == 0x201 || m == 0x204 || m == 0x207)) loop.Post(_ => { if (!holding) { selectedAll = false; Break(); } }, null);
            return Native.CallNextHookEx(mouseHook, code, w, l);
        }

        // ---- the message being written -----------------------------------------------------------

        void Typed(string s)
        {
            if (msg.IsEmpty) { field = FieldGuard.Look(); near = Rectangle.Empty; }
            fresh = false;
            msg.Type(s); Changed();
        }

        void Changed()
        {
            if (work != null) { work.Cancel(); work = null; }
            pause.Stop();
            if (msg.IsEmpty) { Hide(); return; }
            // Preview quickly in "when I press Enter" mode; wait for a real pause before changing text under the cursor.
            pause.Interval = settings.AsIType ? Math.Max(300, settings.PauseMs) : 300;
            pause.Start();
        }

        /// <summary>The cursor probably moved. What follows is a new run of text.</summary>
        void Break()
        {
            if (msg.HasUntranslated) leftover = true;
            msg.Clear(); token = false; dead = null; sendAnyway = false; selectedAll = false; fixing = false;
            if (work != null) { work.Cancel(); work = null; }
            pause.Stop(); Hide();
        }
        void StartOver(bool isFresh) { msg.Clear(); Break(); leftover = false; command = false; fresh = isFresh; }

        bool NeedsSwap() { return !token && !command && msg.HasUntranslated && !SmallFix && !NotWriting; }
        /// <summary>A letter or two put right in the middle of the message, not a new sentence.</summary>
        bool SmallFix { get { return fixing && msg.Source.Trim().IndexOf(' ') < 0; } }

        async void Paused()
        {
            if (holding || msg.Source.Trim().Length == 0) return;
            if (SmallFix) return;
            string source = msg.Source;
            var cts = work = new CancellationTokenSource();
            try
            {
                if (!await Allowed()) return;
                if (cts.IsCancellationRequested || msg.Source != source) return;
                string t = await Get(source, settings.From, cts.Token);
                if (cts.IsCancellationRequested || holding || msg.Source != source) return;
                readyFor = source; ready = t;
                if (!settings.AsIType || msg.JustReverted)
                { Show(new BubbleState { Main = t.Trim(), Hint = "Enter sends this in " + Language.Find(settings.To).Name }); return; }
                if (mods.Count > 0) { pause.Interval = 150; pause.Start(); return; }
                holding = true; int id = ++holdId;          // keep keys back for the instant the swap takes
                Swap(msg.Apply(t)); 
                Show(new BubbleState { Main = source.Trim(), Mine = true, Hint = "Backspace brings your words back" });
                if (id == holdId) Release(true);
            }
            catch (Exception e)
            {
                if (!cts.IsCancellationRequested && msg.Source == source) Show(new BubbleState { Main = Translator.Explain(e), Error = true, Hint = "Keep typing to try again" });
            }
        }

        async Task<bool> Allowed()
        {
            // Look at the box as it is now: some apps move the cursor into it only once typing starts.
            field = FieldGuard.Look();
            var f = await Task.WhenAny(field, Task.Delay(1500).ContinueWith(_ => new FieldInfo())).Unwrap();
            if (!f.Bounds.IsEmpty) near = f.Bounds;
            return Writable(f);
        }

        /// <summary>When Windows cannot say what has the cursor, go ahead only in a known chat app or where a text cursor is showing. Games have neither.</summary>
        bool Writable(FieldInfo f) { return f.Kind == Field.Text || (f.Kind == Field.Unknown && (Settings.IsChat(app) || !Native.CaretOf(window).IsEmpty)); }

        /// <summary>Already known not to be a text box, so keys such as Enter go straight through with no delay.</summary>
        bool NotWriting { get { return !Settings.IsChat(app) && field != null && field.Status == TaskStatus.RanToCompletion && !Writable(field.Result); } }

        Task<string> Get(string source, string from, CancellationToken ct)
        {
            if (readyFor == source && ready != null && from == settings.From) return Task.FromResult(ready);
            return translator.Translate(source, from, settings.To, settings.Engine, settings.Key, ct);
        }

        // ---- holding keys back while text is swapped ------------------------------------------------

        void Hold(Action then)
        {
            holding = true; int id = ++holdId;
            loop.Post(_ => { if (id == holdId) then(); }, null);
            var limit = new System.Windows.Forms.Timer { Interval = HoldLimitMs };
            limit.Tick += (o, e) => { limit.Dispose(); if (holding && id == holdId) { Show(new BubbleState { Main = "Translation took too long", Error = true, Hint = "Press Enter again to send your own words" }); sendAnyway = true; Release(true); } };
            limit.Start();
        }

        /// <summary>Translate what has been typed, swap it in, then press whatever key was held back.</summary>
        void TranslateThen(Action<List<Native.INPUT>> after, bool sends, Action afterwards = null)
        {
            if (work != null) { work.Cancel(); work = null; }
            pause.Stop();
            Hold(async () =>
            {
                int id = holdId; string source = msg.Source;
                try
                {
                    if (!await Allowed()) { if (id == holdId) SwapThen(null, after, sends, afterwards); return; }
                    if (readyFor != source) Show(new BubbleState { Main = source.Trim(), Mine = true, Busy = true, Hint = "Translating to " + Language.Find(settings.To).Name });
                    string t = await Get(source, settings.From, CancellationToken.None);
                    if (id == holdId) SwapThen(msg.Apply(t), after, sends, afterwards);
                }
                catch (Exception e)
                {
                    if (id != holdId) return;
                    Show(new BubbleState { Main = Translator.Explain(e), Error = true, Hint = "Press Enter again to send your own words" });
                    sendAnyway = true; Release(true);
                }
            });
        }

        void SwapThen(Edit? edit, Action<List<Native.INPUT>> after, bool sends, Action afterwards = null, string sending = null)
        {
            int id = holdId;
            WhenModifiersUp(id, async () =>
            {
                Swap(edit);
                if (after != null)
                {
                    if (edit != null) await Task.Delay(40);   // let the app take in the new text before Enter
                    if (id != holdId) return;
                    var l = new List<Native.INPUT>(); after(l); Native.Send(l);
                    if (sends) { Sending(sending ?? msg.Box); StartOver(true); } else { msg.Clear(); Hide(); }
                }
                if (afterwards != null) afterwards();
                Release(true);
            });
        }

        void WhenModifiersUp(int id, Action then)
        {
            if (mods.Count == 0) { then(); return; }
            var t = new System.Windows.Forms.Timer { Interval = 20 };
            t.Tick += (o, e) => { if (id != holdId) { t.Dispose(); return; } if (mods.Count == 0) { t.Dispose(); then(); } };
            t.Start();
        }

        static void Swap(Edit? edit)
        {
            if (edit == null) return;
            var l = new List<Native.INPUT>();
            for (int i = 0; i < edit.Value.Backspaces; i++) Native.AddPress(l, VK_BACK, Native.OwnTag);
            Native.AddText(l, edit.Value.Text, Native.OwnTag);
            Native.Send(l);
        }

        void Release(bool replay)
        {
            while (true)
            {
                holding = false; holdId++; waiting.Clear();
                var batch = queued.ToList(); queued.Clear();
                if (!replay || batch.Count == 0) return;
                replaying = true;
                try { Native.Send(batch); } finally { replaying = false; }
                if (late.Count == 0) return;
                queued.AddRange(late); late.Clear();
                if (holding) { waiting.UnionWith(lateDown); lateDown.Clear(); return; }   // the replay reached another Enter
                lateDown.Clear();
            }
        }

        /// <summary>
        /// The person edited in the middle of the message, so our copy no longer matches the box.
        /// Read the box itself (select all, copy), translate that, and put it back.
        /// </summary>
        void Resync()
        {
            Hold(() => WhenModifiersUp(holdId, async () =>
            {
                int id = holdId; string saved = null, text = null;
                try
                {
                    field = FieldGuard.Look();
                    if (!await Allowed()) { SwapThen(null, l => Native.AddPress(l, VK_RETURN, Native.OwnTag), true); return; }
                    try { if (Clipboard.ContainsText()) saved = Clipboard.GetText(); } catch (ExternalException) { }
                    uint seq = Native.GetClipboardSequenceNumber();
                    var l1 = new List<Native.INPUT>();
                    Native.AddKey(l1, 0xA2, true, Native.OwnTag); Native.AddPress(l1, 'A', Native.OwnTag); Native.AddPress(l1, 'C', Native.OwnTag); Native.AddKey(l1, 0xA2, false, Native.OwnTag);
                    Native.Send(l1);
                    for (int i = 0; i < 20 && Native.GetClipboardSequenceNumber() == seq; i++) await Task.Delay(20);
                    if (Native.GetClipboardSequenceNumber() != seq) try { text = Clipboard.GetText(); } catch (ExternalException) { }
                    if (saved != null) try { Clipboard.SetText(saved); } catch (ExternalException) { }
                    if (id != holdId) return;
                    if (string.IsNullOrWhiteSpace(text) || text.Length > 2000)
                    {   // Nothing readable, or this is a document rather than a chat box: drop the selection and leave it alone.
                        var l2 = new List<Native.INPUT>(); Native.AddPress(l2, 0x27, Native.OwnTag); Native.Send(l2);
                        leftover = false; msg.Clear(); sendAnyway = true;
                        Show(new BubbleState { Main = "TrAI could not read this message", Error = true, Hint = "Press Enter again to send it as it is" });
                        Release(true); return;
                    }
                    text = text.Replace("\r\n", "\n").TrimEnd('\n');
                    Show(new BubbleState { Main = text.Trim(), Mine = true, Busy = true, Hint = "Translating to " + Language.Find(settings.To).Name });
                    string t = await translator.Translate(text, "auto", settings.To, settings.Engine, settings.Key, CancellationToken.None);
                    if (id == holdId) SwapThen(new Edit(1, t), l => Native.AddPress(l, VK_RETURN, Native.OwnTag), true, null, t);
                }
                catch (Exception e)
                {
                    if (id != holdId) return;
                    var l3 = new List<Native.INPUT>(); Native.AddPress(l3, 0x27, Native.OwnTag); Native.Send(l3);
                    Show(new BubbleState { Main = Translator.Explain(e), Error = true, Hint = "Press Enter again to send your own words" });
                    sendAnyway = true; Release(true);
                }
            }));
        }

        void Hide() { if (Bubble != null) Bubble(null); }
        void Show(BubbleState b)
        {
            b.Window = window; b.Near = near.IsEmpty ? Native.CaretOf(window) : near;
            if (Bubble != null) Bubble(b);
        }
    }
}
