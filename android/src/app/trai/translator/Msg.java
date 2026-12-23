package app.trai.translator;

/** Follows one message in one text box. The box only ever tells us its whole text, so we work out what changed. */
final class Msg {
    enum Change { NONE, EDITED, CLEARED, RESTORE }

    String source = "";        // what the person wrote, in their language
    String box = "";           // what the text box holds
    String rendered = "";      // the translation sitting at the start of the box, or ""
    String base = "";          // the part of source that rendered covers
    private String restored;   // source right after the person asked for their own words back
    boolean mixed;             // edited inside a translation, so the box holds two languages

    void clear() { source = box = rendered = base = ""; restored = null; mixed = false; }

    Change onText(String t) {
        if (t.equals(box)) return Change.NONE;
        if (t.trim().isEmpty()) { clear(); box = t; return Change.CLEARED; }
        String before = box; box = t;
        if (rendered.isEmpty()) { source = t; if (mixed && before.trim().isEmpty()) mixed = false; return Change.EDITED; }
        if (t.startsWith(rendered)) { source = base + t.substring(rendered.length()); return Change.EDITED; }
        if (rendered.startsWith(t) && before.equals(rendered) && before.length() - t.length() <= 2) return Change.RESTORE;
        rendered = base = ""; source = t; mixed = true; return Change.EDITED;
    }

    /** The translation has been put in the box. */
    void applied(String translation) { rendered = box = translation; base = source; mixed = false; }

    /** The person's own words have been put back in the box. */
    void undone() { box = source; rendered = base = ""; restored = source; }

    boolean justRestored() { return source.equals(restored); }
    boolean showsTranslation() { return !rendered.isEmpty() && box.equals(rendered); }

    /** A half-typed @name, #channel or :emoji: has the app's own picker open; a /command is for the app. */
    boolean busyWithToken() {
        if (source.startsWith("/")) return true;
        int i = source.length();
        while (i > 0 && !Character.isWhitespace(source.charAt(i - 1))) i--;
        if (i == source.length()) return false;
        char c = source.charAt(i);
        return c == '@' || c == '#' || (c == ':' && source.length() - i > 2 && Character.isLetter(source.charAt(i + 1)) && source.indexOf(':', i + 1) < 0);
    }
}
