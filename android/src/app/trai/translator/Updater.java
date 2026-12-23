package app.trai.translator;

import android.app.PendingIntent;
import android.content.BroadcastReceiver;
import android.content.Context;
import android.content.Intent;
import android.content.pm.PackageInstaller;
import android.os.Build;
import android.os.Handler;
import android.os.Looper;
import android.util.Base64;
import java.io.ByteArrayOutputStream;
import java.io.File;
import java.io.FileInputStream;
import java.io.FileOutputStream;
import java.io.IOException;
import java.io.InputStream;
import java.io.OutputStream;
import java.math.BigInteger;
import java.net.HttpURLConnection;
import java.net.URL;
import java.security.KeyFactory;
import java.security.MessageDigest;
import java.security.Signature;
import java.security.spec.RSAPublicKeySpec;
import java.util.HashMap;
import java.util.Locale;
import java.util.Map;
import org.json.JSONObject;

/**
 * Fetches the newest release and hands it to Android to install. A release counts only if its description is signed with
 * our key and the download matches the checksum in it. Android then checks for itself that the app is signed as this one is.
 */
final class Updater {
    static final class Release { String version, tag, file, sha256; long size; int code; }
    interface Fetch { void get(String url, OutputStream to, long limit) throws IOException; }

    private static final long LARGEST = 100L << 20, EVERY = 6 * 3600 * 1000L;
    private static final String UNVERIFIED = "The update could not be verified, so it was not installed.";
    private static final Handler main = new Handler(Looper.getMainLooper());
    static String status = "Not checked yet."; static Release ready; static File apk; static Intent confirm; static boolean busy, asked; static Runnable changed, needsTap; static Map<String, String> trust;

    static Fetch net = new Fetch() {
        @Override public void get(String url, OutputStream to, long limit) throws IOException {
            HttpURLConnection c = (HttpURLConnection) new URL(url).openConnection();
            try {
                c.setConnectTimeout(15000); c.setReadTimeout(30000); c.setUseCaches(false); c.setRequestProperty("User-Agent", "TrAI/1.0");
                if (c.getResponseCode() != 200) throw new IOException("status " + c.getResponseCode());
                InputStream in = c.getInputStream(); byte[] b = new byte[65536]; int n; long total = 0;
                while ((n = in.read(b)) > 0) { if ((total += n) > limit) throw new IOException("too large"); to.write(b, 0, n); }
            } finally { c.disconnect(); }
        }
    };

    static Map<String, String> source(Context c) throws IOException {
        if (trust != null) return trust; Map<String, String> m = new HashMap<String, String>(); InputStream in = c.getAssets().open("update.txt"); ByteArrayOutputStream o = new ByteArrayOutputStream(); byte[] b = new byte[4096]; int n;
        try { while ((n = in.read(b)) > 0) o.write(b, 0, n); } finally { in.close(); }
        for (String l : o.toString("UTF-8").split("\n")) { int i = l.indexOf('='); if (i > 0 && l.charAt(0) != '#') m.put(l.substring(0, i).trim(), l.substring(i + 1).trim()); }
        return m;
    }

    /** Null unless the text carries our signature. */
    static Release read(String text, Map<String, String> source) {
        try {
            JSONObject o = new JSONObject(text); byte[] payload = Base64.decode(o.getString("payload"), Base64.DEFAULT);
            Signature s = Signature.getInstance("SHA256withRSA");
            s.initVerify(KeyFactory.getInstance("RSA").generatePublic(new RSAPublicKeySpec(new BigInteger(1, Base64.decode(source.get("modulus"), Base64.DEFAULT)), new BigInteger(1, Base64.decode(source.get("exponent"), Base64.DEFAULT)))));
            s.update(payload); if (!s.verify(Base64.decode(o.getString("signature"), Base64.DEFAULT))) return null;
            o = new JSONObject(new String(payload, "UTF-8")); JSONObject a = o.getJSONObject("android"); Release r = new Release();
            r.version = o.getString("version"); r.tag = o.getString("tag"); r.file = a.getString("file"); r.sha256 = a.getString("sha256").toLowerCase(Locale.ROOT); r.size = a.getLong("size"); r.code = a.getInt("code");
            return r.file.contains("/") || r.tag.contains("/") || r.size <= 0 || r.size > LARGEST ? null : r;
        } catch (Exception e) { return null; }
    }

    static int code(Context c) { try { return c.getPackageManager().getPackageInfo(c.getPackageName(), 0).versionCode; } catch (Exception e) { return Integer.MAX_VALUE; } }
    static String version(Context c) { try { return c.getPackageManager().getPackageInfo(c.getPackageName(), 0).versionName; } catch (Exception e) { return ""; } }

    private static void say(final String s) { main.post(new Runnable() { @Override public void run() { status = s; if (changed != null) changed.run(); } }); }

    /** Checks at most every few hours. */
    static void now(Context c, Prefs p) { if (p.autoUpdate() && ready == null && System.currentTimeMillis() - p.checked() > EVERY) check(c, null); }

    static void check(Context context, final Runnable then) {
        if (busy) return; busy = true; final Context c = context.getApplicationContext(); final Prefs p = new Prefs(c); p.checked(System.currentTimeMillis()); say("Checking.");
        new Thread(new Runnable() { @Override public void run() {
            String said; Release got = null; File f = new File(c.getCacheDir(), "update.apk");
            try {
                Map<String, String> src = source(c); String base = "https://github.com/" + src.get("repo") + "/releases/"; ByteArrayOutputStream m = new ByteArrayOutputStream();
                net.get(base + "latest/download/update.json", m, 65536); Release r = read(m.toString("UTF-8"), src);
                if (r == null) said = UNVERIFIED; else if (r.code <= code(c)) said = "Up to date.";
                else {
                    say("Downloading " + r.version + "."); OutputStream o = new FileOutputStream(f); try { net.get(base + "download/" + r.tag + "/" + r.file, o, r.size); } finally { o.close(); }
                    if (f.length() == r.size && hash(f).equals(r.sha256)) { got = r; said = "Version " + r.version + " is ready."; } else said = UNVERIFIED;
                }
            } catch (Exception e) { said = "Could not check for updates. TrAI will try again later."; }
            if (got == null) f.delete();
            final Release g = got; final File file = f; final String s = said;
            main.post(new Runnable() { @Override public void run() { busy = false; status = s; if (g != null) { ready = g; apk = file; confirm = null; } if (changed != null) changed.run(); if (then != null) then.run(); } });
        } }, "update").start();
    }

    private static String hash(File f) throws Exception {
        MessageDigest d = MessageDigest.getInstance("SHA-256"); InputStream in = new FileInputStream(f); byte[] b = new byte[65536]; int n; try { while ((n = in.read(b)) > 0) d.update(b, 0, n); } finally { in.close(); }
        StringBuilder s = new StringBuilder(); for (byte x : d.digest()) s.append(String.format(Locale.ROOT, "%02x", x)); return s.toString();
    }

    /** Asks Android to install without a prompt. Where it insists on one, it is shown only if the person just asked for the update. */
    static void install(final Context context, boolean byPerson) {
        if (ready == null || busy) return; asked = byPerson;
        if (byPerson && confirm != null) { ask(context); return; }
        busy = true; final Context c = context.getApplicationContext(); final Release r = ready; final File f = apk; say("Installing " + r.version + ".");
        new Thread(new Runnable() { @Override public void run() {
            PackageInstaller pi = c.getPackageManager().getPackageInstaller(); PackageInstaller.Session s = null;
            try {
                if (!hash(f).equals(r.sha256)) throw new IOException("changed");
                for (PackageInstaller.SessionInfo old : pi.getMySessions()) try { pi.abandonSession(old.getSessionId()); } catch (RuntimeException ignored) { }
                PackageInstaller.SessionParams sp = new PackageInstaller.SessionParams(PackageInstaller.SessionParams.MODE_FULL_INSTALL); sp.setAppPackageName(c.getPackageName()); sp.setSize(r.size);
                if (Build.VERSION.SDK_INT >= 31) sp.setRequireUserAction(PackageInstaller.SessionParams.USER_ACTION_NOT_REQUIRED);
                int id = pi.createSession(sp); s = pi.openSession(id); OutputStream o = s.openWrite("TrAI.apk", 0, r.size); InputStream in = new FileInputStream(f); byte[] b = new byte[65536]; int n;
                try { while ((n = in.read(b)) > 0) o.write(b, 0, n); s.fsync(o); } finally { in.close(); o.close(); }
                s.commit(PendingIntent.getBroadcast(c, id, new Intent(c, Result.class), PendingIntent.FLAG_UPDATE_CURRENT | (Build.VERSION.SDK_INT >= 31 ? PendingIntent.FLAG_MUTABLE : 0)).getIntentSender());
            } catch (Exception e) {
                if (s != null) s.abandon(); main.post(new Runnable() { @Override public void run() { drop("The update could not be installed. TrAI will try again later."); } });
            } finally { if (s != null) s.close(); }
        } }, "install").start();
    }
    private static void drop(String why) { busy = false; ready = null; confirm = null; if (apk != null) apk.delete(); status = why; if (changed != null) changed.run(); }
    private static void ask(Context c) { try { c.startActivity(new Intent(confirm).addFlags(Intent.FLAG_ACTIVITY_NEW_TASK)); } catch (RuntimeException e) { drop("The update could not be installed. TrAI will try again later."); } confirm = null; }

    public static final class Result extends BroadcastReceiver {
        @Override public void onReceive(Context c, Intent i) {
            int s = i.getIntExtra(PackageInstaller.EXTRA_STATUS, PackageInstaller.STATUS_FAILURE);
            if (s == PackageInstaller.STATUS_PENDING_USER_ACTION) {
                busy = false; confirm = i.getParcelableExtra(Intent.EXTRA_INTENT); if (ready == null || confirm == null) return;
                status = "Version " + ready.version + " is ready. Android wants you to confirm it."; if (changed != null) changed.run();
                if (asked) ask(c); else if (needsTap != null) needsTap.run();
            } else if (s == PackageInstaller.STATUS_FAILURE_ABORTED) { busy = false; confirm = null; if (ready != null) status = "Version " + ready.version + " is ready."; if (changed != null) changed.run(); }
            else if (s != PackageInstaller.STATUS_SUCCESS) drop("Android could not install the update. TrAI will try again later.");
        }
    }
}
