package app.trai.translator;

import android.content.Context;
import java.io.BufferedReader;
import java.io.IOException;
import java.io.InputStreamReader;
import java.text.Normalizer;
import java.util.ArrayList;
import java.util.List;
import java.util.Locale;

final class Lang {
    final String code, name, nativeName, deepl;
    Lang(String c, String n, String nn, String d) { code = c; name = n; nativeName = nn; deepl = d; }

    static final Lang AUTO = new Lang("auto", "Detect automatically", "", "");
    static final List<Lang> ALL = new ArrayList<Lang>();

    static synchronized void load(Context c) {
        if (!ALL.isEmpty()) return;
        try {
            BufferedReader r = new BufferedReader(new InputStreamReader(c.getAssets().open("languages.txt"), "UTF-8"));
            try { String l; while ((l = r.readLine()) != null) { if (l.isEmpty() || l.charAt(0) == '#') continue; String[] p = l.split("\\|", -1); ALL.add(new Lang(p[0], p[1], p[2], p[3])); } }
            finally { r.close(); }
        } catch (IOException e) { throw new IllegalStateException("languages.txt is missing from the app", e); }
    }
    static Lang find(String code) { for (Lang l : ALL) if (l.code.equals(code)) return l; return AUTO; }
    static String plain(String s) { return Normalizer.normalize(s, Normalizer.Form.NFD).replaceAll("\\p{Mn}+", "").toLowerCase(Locale.ROOT); }
}
