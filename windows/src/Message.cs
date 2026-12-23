using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace TrAI
{
    /// <summary>Delete this many characters before the caret, then type Text.</summary>
    public struct Edit
    {
        public int Backspaces;
        public string Text;
        public Edit(int b, string t) { Backspaces = b; Text = t; }
    }

    /// <summary>
    /// The run of text being written right now. Source is what the person typed in their own language;
    /// Box is what those characters currently look like in the chat box (translation + anything typed since).
    /// </summary>
    public sealed class Message
    {
        string rendered = "";      // translation currently in the box
        int renderedUpTo;          // how much of Source that translation covers
        string revertedSource;     // set after the person backspaces to get their original back

        public string Source { get; private set; } = "";
        public string Tail { get { return Source.Substring(renderedUpTo); } }
        public string Box { get { return rendered + Tail; } }
        public bool IsEmpty { get { return Source.Length == 0; } }
        public bool HasUntranslated { get { return Tail.Trim().Length > 0; } }
        public bool ShowsTranslation { get { return renderedUpTo > 0; } }
        /// <summary>The original was just restored for editing, so do not swap it straight back on a pause.</summary>
        public bool JustReverted { get { return revertedSource != null && revertedSource == Source; } }

        public void Clear() { Source = ""; rendered = ""; renderedUpTo = 0; revertedSource = null; }

        public void Type(string s) { Source += s; }

        /// <summary>Handles Backspace. Returns null when the key should simply go through to the app.</summary>
        public Edit? Backspace()
        {
            if (Source.Length == 0) return null;
            if (renderedUpTo > 0 && renderedUpTo == Source.Length) return Revert();
            int cut = TextUnits.LastUnitLength(Source);
            Source = Source.Substring(0, Math.Max(renderedUpTo, Source.Length - cut));
            return null;
        }

        public Edit Revert()
        {
            var e = new Edit(TextUnits.Count(Box), Source);
            rendered = ""; renderedUpTo = 0; revertedSource = Source;
            return e;
        }

        public Edit? Apply(string translation)
        {
            string before = Box;
            rendered = translation; renderedUpTo = Source.Length;
            if (before == translation) return null;
            // Keep the part that is already right so the box flickers as little as possible.
            int same = TextUnits.CommonPrefix(before, translation);
            return new Edit(TextUnits.Count(before.Substring(same)), translation.Substring(same));
        }
    }

    public static class TextUnits
    {
        static bool Joins(int cp)
        {
            return cp == 0x200D || (cp >= 0xFE00 && cp <= 0xFE0F) || (cp >= 0x1F3FB && cp <= 0x1F3FF) || cp == 0x20E3;
        }
        static bool IsFlag(int cp) { return cp >= 0x1F1E6 && cp <= 0x1F1FF; }

        /// <summary>
        /// Start index of every unit that one press of Backspace removes: a code point,
        /// except that emoji sequences and flags go as a whole.
        /// </summary>
        public static List<int> Starts(string s)
        {
            var starts = new List<int>();
            int prev = 0, flags = 0;
            for (int i = 0; i < s.Length;)
            {
                int cp = char.IsHighSurrogate(s[i]) && i + 1 < s.Length && char.IsLowSurrogate(s[i + 1])
                    ? char.ConvertToUtf32(s[i], s[i + 1]) : s[i];
                bool glue = i > 0 && (Joins(cp) || prev == 0x200D || (IsFlag(cp) && flags % 2 == 1));
                if (!glue) starts.Add(i);
                flags = IsFlag(cp) ? flags + 1 : 0;
                prev = cp;
                i += cp > 0xFFFF ? 2 : 1;
            }
            return starts;
        }

        public static int Count(string s) { return Starts(s).Count; }

        public static int LastUnitLength(string s)
        {
            var st = Starts(s);
            return st.Count == 0 ? 0 : s.Length - st[st.Count - 1];
        }

        public static int CommonPrefix(string a, string b)
        {
            int n = 0;
            while (n < a.Length && n < b.Length && a[n] == b[n]) n++;
            if (n == a.Length && n == b.Length) return n;
            // Only cut where both strings have a unit boundary, and never in front of a combining mark.
            var sa = new HashSet<int>(Starts(a)) { a.Length };
            var sb = new HashSet<int>(Starts(b)) { b.Length };
            while (n > 0 && !(sa.Contains(n) && sb.Contains(n) && !Mark(a, n) && !Mark(b, n))) n--;
            return n;
        }

        static bool Mark(string s, int i)
        {
            if (i >= s.Length) return false;
            var c = CharUnicodeInfo.GetUnicodeCategory(s, i);
            return c == UnicodeCategory.NonSpacingMark || c == UnicodeCategory.SpacingCombiningMark || c == UnicodeCategory.EnclosingMark;
        }
    }

    /// <summary>Splits out things that must never be translated: links, @mentions, #channels, :emoji:, code.</summary>
    public static class Protect
    {
        static readonly Regex Token = new Regex(
            @"https?://\S+|www\.\S+|<[@#:a][^>\s]*>|```[\s\S]*?```|`[^`\n]+`|(?<!\S)[@#][\w.\-]+|:[A-Za-z0-9_+\-]{2,}:",
            RegexOptions.Compiled);

        public struct Piece { public string Text; public bool Translate; }

        public static List<Piece> Split(string s)
        {
            var list = new List<Piece>();
            int at = 0;
            foreach (Match m in Token.Matches(s))
            {
                if (m.Index > at) Add(list, s.Substring(at, m.Index - at));
                list.Add(new Piece { Text = m.Value });
                at = m.Index + m.Length;
            }
            if (at < s.Length) Add(list, s.Substring(at));
            return list;
        }

        static void Add(List<Piece> list, string t)
        {
            bool letters = false;
            foreach (char c in t) if (char.IsLetter(c) || char.IsSurrogate(c)) { letters = true; break; }
            if (!letters) { list.Add(new Piece { Text = t }); return; }
            int a = 0, b = t.Length;
            while (a < b && char.IsWhiteSpace(t[a])) a++;
            while (b > a && char.IsWhiteSpace(t[b - 1])) b--;
            if (a > 0) list.Add(new Piece { Text = t.Substring(0, a) });
            list.Add(new Piece { Text = t.Substring(a, b - a), Translate = true });
            if (b < t.Length) list.Add(new Piece { Text = t.Substring(b) });
        }
    }
}
