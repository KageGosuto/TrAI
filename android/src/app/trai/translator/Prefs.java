package app.trai.translator;

import android.content.Context;
import android.content.SharedPreferences;
import java.util.ArrayList;
import java.util.Arrays;
import java.util.List;

final class Prefs {
    final SharedPreferences p;
    Prefs(Context c) { p = c.getApplicationContext().getSharedPreferences("trai", Context.MODE_PRIVATE); }

    boolean on() { return p.getBoolean("on", true); }
    void on(boolean v) { p.edit().putBoolean("on", v).apply(); }
    String from() { return p.getString("from", "en"); }
    String to() { return p.getString("to", "es"); }
    void langs(String f, String t) { p.edit().putString("from", f).putString("to", t).apply(); }
    boolean auto() { return p.getBoolean("auto", true); }
    void auto(boolean v) { p.edit().putBoolean("auto", v).apply(); }
    boolean autoUpdate() { return p.getBoolean("update", true); }
    void autoUpdate(boolean v) { p.edit().putBoolean("update", v).apply(); }
    long checked() { return p.getLong("checked", 0); }
    void checked(long t) { p.edit().putLong("checked", t).apply(); }
    boolean readTheirs() { return p.getBoolean("read", true); }
    void readTheirs(boolean v) { p.edit().putBoolean("read", v).apply(); }
    /** The language the person reads. When theirs is detected as they type, go by the phone. */
    String mine() {
        if (!from().equals("auto")) return from();
        java.util.Locale l = java.util.Locale.getDefault(); String c = l.getLanguage();
        if (c.equals("he")) c = "iw"; else if (c.equals("nb") || c.equals("nn")) c = "no"; else if (c.equals("in")) c = "id"; else if (c.equals("zh")) c = l.toLanguageTag().matches(".*(TW|HK|Hant).*") ? "zh-TW" : "zh-CN";
        return Lang.find(c) == Lang.AUTO ? "en" : c;
    }
    int pause() { return p.getInt("pause", 900); }
    void pause(int ms) { p.edit().putInt("pause", ms).apply(); }
    String engine() { return p.getString("engine", "free"); }
    void engine(String e) { p.edit().putString("engine", e).apply(); }
    String key() { return p.getString("key_" + engine(), ""); }
    void key(String k) { p.edit().putString("key_" + engine(), k).apply(); }

    List<String> recent() { String r = p.getString("recent", ""); return r.isEmpty() ? new ArrayList<String>() : new ArrayList<String>(Arrays.asList(r.split(","))); }
    void used(String code) {
        List<String> r = recent(); r.remove(code); r.add(0, code); StringBuilder sb = new StringBuilder();
        for (int i = 0; i < Math.min(5, r.size()); i++) sb.append(i > 0 ? "," : "").append(r.get(i));
        p.edit().putString("recent", sb.toString()).apply();
    }
}
