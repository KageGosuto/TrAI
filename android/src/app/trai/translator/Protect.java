package app.trai.translator;

import java.util.ArrayList;
import java.util.List;
import java.util.regex.Matcher;
import java.util.regex.Pattern;

/** Splits out things that must never be translated: links, @mentions, #channels, :emoji:, code. Same rules as the Windows app. */
final class Protect {
    static final class Piece { final String text; final boolean translate; Piece(String t, boolean tr) { text = t; translate = tr; } }

    private static final Pattern TOKEN = Pattern.compile("https?://\\S+|www\\.\\S+|<[@#:a][^>\\s]*>|```[\\s\\S]*?```|`[^`\\n]+`|(?<!\\S)[@#][\\p{L}\\p{N}_.\\-]+|:[A-Za-z0-9_+\\-]{2,}:");

    static List<Piece> split(String s) {
        List<Piece> out = new ArrayList<Piece>();
        Matcher m = TOKEN.matcher(s); int at = 0;
        while (m.find()) { if (m.start() > at) add(out, s.substring(at, m.start())); out.add(new Piece(m.group(), false)); at = m.end(); }
        if (at < s.length()) add(out, s.substring(at));
        return out;
    }
    private static void add(List<Piece> out, String t) {
        boolean letters = false;
        for (int i = 0; i < t.length() && !letters; i++) letters = Character.isLetter(t.charAt(i)) || Character.isSurrogate(t.charAt(i));
        if (!letters) { out.add(new Piece(t, false)); return; }
        int a = 0, b = t.length();
        while (a < b && Character.isWhitespace(t.charAt(a))) a++;
        while (b > a && Character.isWhitespace(t.charAt(b - 1))) b--;
        if (a > 0) out.add(new Piece(t.substring(0, a), false));
        out.add(new Piece(t.substring(a, b), true));
        if (b < t.length()) out.add(new Piece(t.substring(b), false));
    }
}
