package app.trai.translator;

import java.text.Normalizer;
import java.util.ArrayList;
import java.util.HashSet;
import java.util.List;
import java.util.Set;
import java.util.regex.Pattern;

/** Works out what the other person just wrote from what is on screen above the text box, one look after another. Kept in memory only. */
final class Incoming {
    /** A bit of text on screen. Bits with the same group belong to one message. */
    static final class Piece { final int group, top, bottom; final String text; Piece(int g, String t, int top, int bottom) { group = g; text = t; this.top = top; this.bottom = bottom; } }
    static final int AT_OPENING = 3, LONGEST = 1500;
    private static final Pattern CLOCK = Pattern.compile("^\\W*((today|yesterday)\\b[\\s,]*(at\\b)?)?\\W*(\\d{1,4}[/.-]\\d{1,2}([/.-]\\d{1,4})?)?[\\s,]*(\\d{1,2}[:.]\\d{2}([:.]\\d{2})?\\s*([ap]\\.?\\s?m\\.?)?)?\\W*$", Pattern.CASE_INSENSITIVE);

    private String place; private List<String> before = new ArrayList<String>(); private final List<String> mine = new ArrayList<String>();

    static boolean clock(String s) { boolean digit = false; for (int i = 0; i < s.length(); i++) digit |= Character.isDigit(s.charAt(i)); return digit && CLOCK.matcher(s).matches(); }
    static boolean hasWords(String s) { int n = 0; for (int i = 0; i < s.length(); i++) { char c = s.charAt(i); if (Character.isLetter(c)) { if (c > 0x2E7F || ++n > 1) return true; } } return false; }
    /** Letters and digits only: apps redraw emoji, bold and spacing in their own way. */
    static String plain(String s) { StringBuilder b = new StringBuilder(); s = Normalizer.normalize(s, Normalizer.Form.NFKC); for (int i = 0; i < s.length(); i++) { char c = s.charAt(i); if (Character.isLetterOrDigit(c)) b.append(Character.toLowerCase(c)); } return b.toString(); }

    static List<String> messages(List<Piece> p) {
        List<String> all = new ArrayList<String>();
        for (int i = 0; i < p.size(); ) {
            int g = p.get(i).group, j = i; List<String> rows = new ArrayList<String>(); StringBuilder row = new StringBuilder(); boolean clock = false, header = false; Piece last = null;
            for (; j < p.size() && p.get(j).group == g && (g >= 0 || last == null || sameRow(last, p.get(j))); j++) {
                Piece x = p.get(j);
                if (last != null && !sameRow(last, x)) { if (row.toString().trim().length() > 0) { rows.add(row.toString().trim()); if (rows.size() == 1) header = clock; } row.setLength(0); }
                last = x; if (clock(x.text)) { if (rows.isEmpty()) clock = true; continue; }
                if (row.length() > 0 && !Character.isWhitespace(row.charAt(row.length() - 1))) row.append(' ');
                row.append(x.text);
            }
            if (row.toString().trim().length() > 0) { rows.add(row.toString().trim()); if (rows.size() == 1) header = clock; }
            i = j; if (header && rows.size() > 1) rows.remove(0);        // the name and time above the message
            StringBuilder t = new StringBuilder(); for (String r : rows) t.append(t.length() > 0 ? "\n" : "").append(r);
            if (hasWords(t.toString()) && t.length() <= LONGEST) all.add(t.toString());
        }
        return all;
    }
    private static boolean sameRow(Piece a, Piece b) { return Math.min(a.bottom, b.bottom) - Math.max(a.top, b.top) > Math.min(a.bottom - a.top, b.bottom - b.top) / 2; }

    void sent(String t) { t = plain(t); if (t.isEmpty()) return; mine.add(t); if (mine.size() > 40) mine.remove(0); }
    /** The person sent this. Some apps put the sender's name in front or the time behind. */
    boolean mine(String s) { String p = plain(s); for (String m : mine) if (p.equals(m) || (m.length() > 7 && p.length() - m.length() < 40 && p.contains(m))) return true; return false; }
    boolean shows(List<String> now) { for (String s : now) if (mine(s)) return true; return false; }

    /** What is new since the last look at this conversation. A conversation just opened gives its last few messages. */
    List<String> look(String where, List<String> now) {
        List<String> fresh = new ArrayList<String>(); if (now.isEmpty()) return fresh;
        int from = where.equals(place) ? after(before, now) : -1; place = where; before = now;
        if (from < 0) from = Math.max(0, now.size() - AT_OPENING);
        for (int i = Math.max(from, now.size() - 6); i < now.size(); i++) if (!mine(now.get(i))) fresh.add(now.get(i));
        return fresh;
    }
    void forget() { place = null; before = new ArrayList<String>(); }

    /** Index of the first message not seen last time, or -1 when the two looks have nothing in common. */
    private static int after(List<String> old, List<String> now) {
        int tail = Math.min(3, old.size());
        for (int n = 0; n + tail <= now.size(); n++) {                    // the same word sent twice is still two messages
            boolean all = true; for (int k = 1; k <= tail && all; k++) all = old.get(old.size() - k).equals(now.get(now.size() - n - k));
            if (all) return now.size() - n;
        }
        Set<String> seen = new HashSet<String>(old); for (int i = now.size() - 1; i >= 0; i--) if (seen.contains(now.get(i))) return i + 1;
        return -1;
    }
}
