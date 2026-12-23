package app.trai.translator;

import android.os.Handler;
import android.os.Looper;
import android.text.Html;
import java.io.ByteArrayOutputStream;
import java.io.IOException;
import java.io.InputStream;
import java.io.OutputStream;
import java.net.HttpURLConnection;
import java.net.SocketTimeoutException;
import java.net.URL;
import java.net.URLEncoder;
import java.util.LinkedHashMap;
import java.util.Map;
import java.util.concurrent.ExecutorService;
import java.util.concurrent.Executors;
import org.json.JSONArray;
import org.json.JSONException;
import org.json.JSONObject;

final class Translator {
    interface Done { void ok(String text); void failed(String why); }
    /** Lets tests stand in for the network. */
    interface Net { String send(String url, String body, String type, String header, String value) throws IOException; }
    static final class Problem extends IOException { Problem(String m) { super(m); } }
    static final class Status extends IOException { final int code; Status(int c) { super("status " + c); code = c; } }

    static Net net = new Http();
    private static final ExecutorService pool = Executors.newFixedThreadPool(2);
    private static final Handler main = new Handler(Looper.getMainLooper());
    private static final Map<String, String> cache = new LinkedHashMap<String, String>(64, .75f, true) { @Override protected boolean removeEldestEntry(Map.Entry<String, String> e) { return size() > 300; } };

    /** Answers on the main thread. */
    static void translate(final String text, final String from, final String to, final String engine, final String key, final Done done) {
        pool.execute(new Runnable() { @Override public void run() {
            String t = null, bad = null;
            try { t = now(text, from, to, engine, key); } catch (Exception e) { bad = explain(e); }
            final String ft = t, fb = bad;
            main.post(new Runnable() { @Override public void run() { if (fb == null) done.ok(ft); else done.failed(fb); } });
        } });
    }

    /** Someone else's message, in the reader's language. from is the language it was written in, or "" when unknown. */
    static final class Heard { final String original, text, from; Heard(String o, String t, String f) { original = o; text = t; from = f; } }
    interface Ear { void ok(Heard h); void failed(String why); }
    private static final class Found { String lang = ""; int length; void is(String code, int n) { if (code == null || code.isEmpty() || code.equals("null") || n <= length) return; length = n; lang = ours(code); } }
    private static String ours(String c) { for (Lang l : Lang.ALL) if (l.code.equalsIgnoreCase(c)) return l.code; for (Lang l : Lang.ALL) if (l.deepl.split("-")[0].equalsIgnoreCase(c)) return l.code; return c.toLowerCase(java.util.Locale.ROOT); }

    /** Works out the language by itself. theirs is only a guess for when detection is down. */
    static void hear(final String text, final String mine, final String theirs, final String engine, final String key, final Ear ear) {
        pool.execute(new Runnable() { @Override public void run() {
            Heard t = null; String bad = null;
            try {
                Found f = new Found(); StringBuilder sb = new StringBuilder();
                for (Protect.Piece p : Protect.split(text)) {
                    if (!p.translate) { sb.append(p.text); continue; }
                    try { sb.append(one(p.text, "auto", mine, engine, key == null ? "" : key.trim(), f)); }
                    catch (Exception e) { if (!engine.equals("free") || theirs.equals(mine) || theirs.equals("auto")) throw e; sb.append(myMemory(p.text, theirs, mine)); }
                }
                t = new Heard(text, sb.toString().trim(), f.lang);
            } catch (Exception e) { bad = explain(e); }
            final Heard ft = t; final String fb = bad;
            main.post(new Runnable() { @Override public void run() { if (fb == null) ear.ok(ft); else ear.failed(fb); } });
        } });
    }

    static String now(String text, String from, String to, String engine, String key) throws IOException, JSONException {
        String id = engine + "|" + from + "|" + to + "|" + text;
        synchronized (cache) { String hit = cache.get(id); if (hit != null) return hit; }
        StringBuilder sb = new StringBuilder();
        for (Protect.Piece p : Protect.split(text)) sb.append(p.translate ? one(p.text, from, to, engine, key == null ? "" : key.trim(), new Found()) : p.text);
        String r = sb.toString();
        synchronized (cache) { cache.put(id, r); }
        return r;
    }

    private static String one(String text, String from, String to, String engine, String key, Found f) throws IOException, JSONException {
        if (from.equals(to)) return text;
        if (engine.equals("deepl")) {
            if (key.isEmpty()) throw new Problem("Add your DeepL key in TrAI");
            if (Lang.find(to).deepl.isEmpty()) throw new Problem("DeepL is not set up for " + Lang.find(to).name + ". Choose the free service");
            return deepl(text, from, to, key, f);
        }
        if (engine.equals("google")) { if (key.isEmpty()) throw new Problem("Add your Google Cloud key in TrAI"); return cloud(text, from, to, key, f); }
        try { return free(text, from, to, f); }
        catch (IOException e) { if (from.equals("auto")) throw e; }
        catch (JSONException e) { if (from.equals("auto")) throw e; }
        return myMemory(text, from, to);
    }

    private static String free(String text, String from, String to, Found f) throws IOException, JSONException {
        JSONArray root = new JSONArray(net.send("https://translate.googleapis.com/translate_a/single?client=gtx&dt=t&sl=" + from + "&tl=" + to, "q=" + URLEncoder.encode(text, "UTF-8"), "application/x-www-form-urlencoded;charset=UTF-8", null, null));
        f.is(root.optString(2), text.length()); if (to.equals(root.optString(2))) return text;
        JSONArray rows = root.getJSONArray(0); StringBuilder sb = new StringBuilder();
        for (int i = 0; i < rows.length(); i++) { JSONArray r = rows.optJSONArray(i); if (r != null && !r.isNull(0)) sb.append(r.getString(0)); }
        return sb.toString();
    }
    private static String iso(String c) { return c.equals("iw") ? "he" : c.equals("no") ? "nb" : c; }
    private static String myMemory(String text, String from, String to) throws IOException, JSONException {
        JSONObject o = new JSONObject(net.send("https://api.mymemory.translated.net/get?q=" + URLEncoder.encode(text, "UTF-8") + "&langpair=" + URLEncoder.encode(iso(from) + "|" + iso(to), "UTF-8"), null, null, null, null));
        if (!"200".equals(o.optString("responseStatus"))) throw new Status(429);
        return Html.fromHtml(o.getJSONObject("responseData").getString("translatedText"), Html.FROM_HTML_MODE_LEGACY).toString();
    }
    private static String cloud(String text, String from, String to, String key, Found f) throws IOException, JSONException {
        JSONObject b = new JSONObject().put("q", new JSONArray().put(text)).put("target", to).put("format", "text");
        if (!from.equals("auto")) b.put("source", from);
        try { JSONObject o = new JSONObject(net.send("https://translation.googleapis.com/language/translate/v2", b.toString(), "application/json", "X-goog-api-key", key)).getJSONObject("data").getJSONArray("translations").getJSONObject(0); f.is(o.optString("detectedSourceLanguage"), text.length()); return o.getString("translatedText"); }
        catch (Status s) {
            if (s.code == 400) throw new Problem("Google Cloud did not accept that key or language pair");
            if (s.code == 403) throw new Problem("Google Cloud refused that key. Check that Cloud Translation is turned on");
            throw s;
        }
    }
    private static String deepl(String text, String from, String to, String key, Found f) throws IOException, JSONException {
        JSONObject b = new JSONObject().put("text", new JSONArray().put(text)).put("target_lang", Lang.find(to).deepl);
        String src = Lang.find(from).deepl; if (!from.equals("auto") && !src.isEmpty()) b.put("source_lang", src.split("-")[0]);
        String[] hosts = key.endsWith(":fx") ? new String[] { "api-free.deepl.com", "api.deepl.com" } : new String[] { "api.deepl.com", "api-free.deepl.com" };
        for (int i = 0; ; i++) {
            try { JSONObject o = new JSONObject(net.send("https://" + hosts[i] + "/v2/translate", b.toString(), "application/json", "Authorization", "DeepL-Auth-Key " + key)).getJSONArray("translations").getJSONObject(0); f.is(o.optString("detected_source_language"), text.length()); return o.getString("text"); }
            catch (Status s) {
                if (s.code == 403 && i == 0) continue;
                if (s.code == 403) throw new Problem("DeepL did not accept that key");
                if (s.code == 456) throw new Problem("Your DeepL allowance is used up");
                throw s;
            }
        }
    }

    static String explain(Exception e) {
        if (e instanceof Problem) return e.getMessage();
        if (e instanceof Status || e instanceof JSONException) return "The translation service is busy. Try again shortly";
        if (e instanceof SocketTimeoutException) return "Translation took too long";
        return "No connection to the translation service";
    }

    private static final class Http implements Net {
        @Override public String send(String url, String body, String type, String header, String value) throws IOException {
            HttpURLConnection c = (HttpURLConnection) new URL(url).openConnection();
            c.setConnectTimeout(5000); c.setReadTimeout(6000);
            try {
                c.setRequestProperty("User-Agent", "TrAI/1.0");
                if (header != null) c.setRequestProperty(header, value);
                if (body != null) { c.setDoOutput(true); c.setRequestProperty("Content-Type", type); OutputStream o = c.getOutputStream(); o.write(body.getBytes("UTF-8")); o.close(); }
                int s = c.getResponseCode(); if (s != 200) throw new Status(s);
                InputStream in = c.getInputStream(); ByteArrayOutputStream b = new ByteArrayOutputStream(); byte[] buf = new byte[4096]; int n;
                while ((n = in.read(buf)) > 0) b.write(buf, 0, n);
                return b.toString("UTF-8");
            } finally { c.disconnect(); }
        }
    }
}
