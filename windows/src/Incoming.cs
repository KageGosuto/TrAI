using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace TrAI
{
    /// <summary>A bit of text on screen. Group ties the bits of one message together; Exact means the app itself marks the message.</summary>
    public sealed class Piece { public string Group = "", Text = ""; public Rectangle Box; public bool Exact; }
    public sealed class Said { public string Key, Text; }

    /// <summary>
    /// Works out what the other person just wrote from what is on screen above the text box, one look after another.
    /// Only the last few looks are kept, in memory.
    /// </summary>
    public sealed class Incoming
    {
        public const int AtOpening = 3; const int Longest = 1500;
        string place; List<Said> before = new List<Said>(); readonly List<string> mine = new List<string>(); readonly HashSet<string> shown = new HashSet<string>();

        static readonly Regex Clock = new Regex(@"^\W*((today|yesterday)\b[\s,]*(at\b)?)?\W*(\d{1,4}[/.-]\d{1,2}([/.-]\d{1,4})?)?[\s,]*(\d{1,2}[:.]\d{2}([:.]\d{2})?\s*([ap]\.?\s?m\.?)?)?\W*$", RegexOptions.IgnoreCase);
        public static bool IsClock(string s) { return s.Any(char.IsDigit) && Clock.IsMatch(s); }

        /// <summary>One Latin letter is a stray label. One character of Chinese or a single Thai word can be a whole answer.</summary>
        public static bool HasWords(string s) { int n = 0; foreach (char c in s) if (char.IsLetter(c)) { if (c > 0x2E7F) return true; if (++n > 1) return true; } return false; }

        /// <summary>Letters and digits only: apps redraw emoji, bold and spacing in their own way.</summary>
        public static string Plain(string s) { var b = new StringBuilder(); foreach (char c in s.Normalize(NormalizationForm.FormKC)) if (char.IsLetterOrDigit(c)) b.Append(char.ToLowerInvariant(c)); return b.ToString(); }

        /// <summary>Puts the bits back together into messages, in the order they appear.</summary>
        public static List<Said> Messages(IList<Piece> pieces)
        {
            bool exact = pieces.Any(p => p.Exact); var all = new List<Said>();
            for (int i = 0; i < pieces.Count; )
            {
                var g = pieces[i].Group; int j = i; var rows = new List<string>(); var row = new StringBuilder(); bool clock = false, header = false; Rectangle last = Rectangle.Empty;
                Action end = () => { string s = row.ToString().Trim(); if (s != "") { rows.Add(s); if (rows.Count == 1) header = clock; } row.Clear(); };
                for (; j < pieces.Count && pieces[j].Group == g && (g != "" || j == i || SameRow(last, pieces[j].Box)); j++)
                {
                    var p = pieces[j]; if (!last.IsEmpty && !SameRow(last, p.Box)) end();
                    last = p.Box; if (IsClock(p.Text)) { if (rows.Count == 0) clock = true; continue; }
                    if (row.Length > 0 && !char.IsWhiteSpace(row[row.Length - 1]) && p.Text.Length > 0 && !char.IsWhiteSpace(p.Text[0]) && !p.Exact) row.Append(' ');
                    row.Append(p.Text);
                }
                end(); bool ok = !exact || pieces[i].Exact; string key = pieces[i].Exact ? g : null; i = j;
                if (header && rows.Count > 1) rows.RemoveAt(0);              // the name and time above the message
                string text = string.Join("\n", rows);
                if (ok && HasWords(text) && text.Length <= Longest) all.Add(new Said { Key = key, Text = text });
            }
            return all;
        }
        static bool SameRow(Rectangle a, Rectangle b) { int top = Math.Max(a.Top, b.Top), bottom = Math.Min(a.Bottom, b.Bottom); return bottom - top > Math.Min(a.Height, b.Height) / 2; }

        /// <summary>The person sent this, so it is not news when it turns up in the conversation.</summary>
        public void Sent(string text) { string p = Plain(text); if (p == "") return; mine.Add(p); if (mine.Count > 40) mine.RemoveAt(0); }
        public bool Mine(Said s)
        {
            string p = Plain(s.Text); return mine.Any(m => p == m || (m.Length > 7 && p.Length - m.Length < 40 && p.EndsWith(m, StringComparison.Ordinal)));   // some apps put the sender's name in front
        }

        static bool Same(Said a, Said b) { return a.Key != null || b.Key != null ? a.Key == b.Key : a.Text == b.Text; }

        /// <summary>What is new since the last look at this conversation. A conversation just opened gives its last few messages.</summary>
        public List<Said> Look(string where, List<Said> now)
        {
            if (now.Count == 0) return now;
            int from = where == place ? After(before, now) : -1;
            if (where != place) shown.Clear();
            place = where; before = now;
            if (from < 0) from = Math.Max(0, now.Count - AtOpening);
            var fresh = now.Skip(from).Where(s => !Mine(s) && (s.Key == null || !shown.Contains(s.Key))).ToList();
            foreach (var s in fresh) if (s.Key != null) shown.Add(s.Key);
            return fresh.Count > 6 ? fresh.Skip(fresh.Count - 6).ToList() : fresh;
        }
        public void Forget() { place = null; before = new List<Said>(); shown.Clear(); }

        /// <summary>Index of the first message not seen last time, or -1 when the two looks have nothing in common.</summary>
        static int After(List<Said> old, List<Said> now)
        {
            int tail = Math.Min(3, old.Count);
            for (int n = 0; n + tail <= now.Count; n++)          // the same word sent twice is still two messages
            {
                bool all = true; for (int k = 1; k <= tail && all; k++) all = Same(old[old.Count - k], now[now.Count - n - k]);
                if (all) return now.Count - n;
            }
            for (int i = now.Count - 1; i >= 0; i--) if (old.Any(o => Same(o, now[i]))) return i + 1;
            return -1;
        }
    }
}
