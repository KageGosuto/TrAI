package app.trai.translator;

import static org.junit.Assert.*;
import android.app.Dialog;
import android.graphics.*;
import android.os.Bundle;
import android.text.InputType;
import android.view.View;
import android.view.accessibility.*;
import android.widget.*;
import java.io.*;
import java.util.concurrent.TimeUnit;
import org.junit.*;
import org.junit.runner.RunWith;
import org.robolectric.*;
import org.robolectric.annotation.*;
import org.robolectric.shadows.*;

/** Runs the real app code on a simulated Android 14, with a stand-in for the network. */
@RunWith(RobolectricTestRunner.class) @Config(sdk = 34, qualifiers = "w411dp-h891dp-xhdpi") @GraphicsMode(GraphicsMode.Mode.NATIVE) @LooperMode(LooperMode.Mode.PAUSED)
public class AppTest {
    String box; AccessibilityNodeInfo node; TypeService s; Prefs p; boolean locked; String down;

    @Before public void up() {
        Translator.net = new Translator.Net() { @Override public String send(String url, String body, String t, String h, String v) throws IOException {
            if (down != null) throw new Translator.Status(429);
            String q = java.net.URLDecoder.decode(body.substring(2), "UTF-8"); return "[[[" + org.json.JSONObject.quote("«" + q.toUpperCase() + "»") + "]],null,\"en\"]"; } };
        p = new Prefs(RuntimeEnvironment.getApplication()); s = Robolectric.setupService(TypeService.class); s.start(); field("com.discord", InputType.TYPE_CLASS_TEXT);
    }
    void field(String pkg, int type) {
        box = ""; node = AccessibilityNodeInfo.obtain(new View(RuntimeEnvironment.getApplication())); node.setPackageName(pkg); node.setEditable(true); node.setInputType(type); node.setBoundsInScreen(new Rect(100, 1200, 700, 1300)); if ((type & InputType.TYPE_MASK_VARIATION) == InputType.TYPE_TEXT_VARIATION_PASSWORD) node.setPassword(true);
        Shadows.shadowOf(node).setOnPerformActionListener(new ShadowAccessibilityNodeInfo.OnPerformActionListener() { @Override public boolean onPerformAccessibilityAction(int a, Bundle b) {
            if (a != AccessibilityNodeInfo.ACTION_SET_TEXT) return true; if (locked) return false; type(b.getCharSequence(AccessibilityNodeInfo.ACTION_ARGUMENT_SET_TEXT_CHARSEQUENCE).toString()); return true; } });
    }
    void type(String t) {
        box = t; node.setText(t); AccessibilityEvent e = AccessibilityEvent.obtain(AccessibilityEvent.TYPE_VIEW_TEXT_CHANGED); e.setPackageName(node.getPackageName()); Shadows.shadowOf(e).setSourceNode(node); s.onAccessibilityEvent(e);
    }
    static void wait(int ms) throws Exception { ShadowLooper.idleMainLooper(ms, TimeUnit.MILLISECONDS); for (int i = 0; i < 10; i++) { Thread.sleep(20); ShadowLooper.idleMainLooper(); } }

    @Test public void swapsOnPauseAndKeepsUp() throws Exception {
        type("hel"); wait(300); type("hello"); wait(300); assertEquals("still typing", "hello", box); wait(900); assertEquals("«HELLO»", box); assertEquals("hello", s.bubbleText());
        type(box + " friend"); wait(1000); assertEquals("«HELLO FRIEND»", box);
        type(box.substring(0, box.length() - 1)); wait(50); assertEquals("backspace brings the words back", "hello friend", box); wait(1500); assertEquals("and leaves them", "hello friend", box); assertEquals("«HELLO FRIEND»", s.bubbleText());
        s.tapBubble(); wait(50); assertEquals("«HELLO FRIEND»", box); type(""); assertNull("sent", s.bubbleText()); type("next"); wait(1000); assertEquals("«NEXT»", box);
    }
    // ---- updates ----
    java.security.KeyPair key(int n) throws Exception { java.security.KeyPairGenerator g = java.security.KeyPairGenerator.getInstance("RSA"); g.initialize(2048); return g.generateKeyPair(); }
    static String b64(byte[] b) { return java.util.Base64.getEncoder().encodeToString(b); }
    static String manifest(java.security.KeyPair k, String v, int code, byte[] apk) throws Exception {
        StringBuilder h = new StringBuilder(); for (byte x : java.security.MessageDigest.getInstance("SHA-256").digest(apk)) h.append(String.format("%02x", x));
        byte[] p = ("{\"version\":\"" + v + "\",\"tag\":\"v" + v + "\",\"android\":{\"file\":\"TrAI.apk\",\"sha256\":\"" + h + "\",\"size\":" + apk.length + ",\"code\":" + code + "}}").getBytes("UTF-8");
        java.security.Signature s = java.security.Signature.getInstance("SHA256withRSA"); s.initSign(k.getPrivate()); s.update(p); return "{\"payload\":\"" + b64(p) + "\",\"signature\":\"" + b64(s.sign()) + "\"}";
    }
    String offer(final String man, final byte[] body) throws Exception {
        Updater.ready = null; Updater.confirm = null; Updater.busy = false; final boolean[] done = { false };
        Updater.net = new Updater.Fetch() { @Override public void get(String url, OutputStream to, long limit) throws IOException { byte[] b = url.endsWith("update.json") ? man == null ? null : man.getBytes("UTF-8") : body; if (b == null) throw new IOException("404"); if (b.length > limit) throw new IOException("too large"); to.write(b); } };
        Updater.check(RuntimeEnvironment.getApplication(), new Runnable() { @Override public void run() { done[0] = true; } }); for (int i = 0; i < 100 && !done[0]; i++) wait(10); return Updater.status;
    }
    static void result(int status, android.content.Intent ask) { android.content.Intent i = new android.content.Intent().putExtra("android.content.pm.extra.STATUS", status); if (ask != null) i.putExtra(android.content.Intent.EXTRA_INTENT, ask); new Updater.Result().onReceive(RuntimeEnvironment.getApplication(), i); }
    @Test public void updates() throws Exception {
        android.app.Application c = RuntimeEnvironment.getApplication(); java.security.KeyPair k = key(0), other = key(1); java.security.interfaces.RSAPublicKey pub = (java.security.interfaces.RSAPublicKey) k.getPublic();
        assertEquals("built-in source", "KageGosuto/TrAI", Updater.source(c).get("repo")); assertTrue(Updater.source(c).get("modulus").length() > 500);
        java.util.Map<String, String> t = new java.util.HashMap<String, String>(); t.put("repo", "o/r"); t.put("modulus", b64(pub.getModulus().toByteArray())); t.put("exponent", b64(pub.getPublicExponent().toByteArray())); Updater.trust = t;
        byte[] apk = new byte[90000]; new java.util.Random(1).nextBytes(apk); byte[] bent = apk.clone(); bent[5] ^= 1; int mine = Updater.code(c); assertTrue("version " + mine, mine > 0); String bad = "The update could not be verified, so it was not installed.";
        assertEquals("Up to date.", offer(manifest(k, "1.2.0", mine, apk), apk)); assertEquals("Up to date.", offer(manifest(k, "1.0.0", mine - 1, apk), apk)); assertEquals("other key", bad, offer(manifest(other, "1.3.0", mine + 1, apk), apk)); assertEquals("changed file", bad, offer(manifest(k, "1.3.0", mine + 1, apk), bent)); assertEquals("junk", bad, offer("<html>", apk));
        assertTrue("offline", offer(null, apk).startsWith("Could not check")); assertTrue("file missing", offer(manifest(k, "1.3.0", mine + 1, apk), null).startsWith("Could not check")); assertNull(Updater.ready); assertFalse(new File(c.getCacheDir(), "update.apk").exists());
        assertEquals("Version 1.3.0 is ready.", offer(manifest(k, "1.3.0", mine + 1, apk), apk));
        Updater.Release r = Updater.ready; File f = Updater.apk; Updater.install(c, false); Thread.sleep(500); wait(50); assertNotEquals("handed to Android", "Version 1.3.0 is ready.", Updater.status); java.util.List<android.content.pm.PackageInstaller.SessionInfo> all = c.getPackageManager().getPackageInstaller().getMySessions(); assertEquals(1, all.size()); assertEquals("app.trai.translator", all.get(0).getAppPackageName());
        Updater.ready = r; Updater.apk = f; Updater.busy = true;    // the simulator answers at once and without a status, unlike Android
        android.content.Intent ask = new android.content.Intent("confirm.install"); result(-1, ask); assertNull("no pop-up mid-chat", Shadows.shadowOf(c).getNextStartedActivity()); assertEquals("TrAI 1.3.0 is ready", s.bubbleText()); s.tapBubble(); assertEquals("confirm.install", Shadows.shadowOf(c).getNextStartedActivity().getAction());
        result(3, null); assertEquals("said no, still offered", "Version 1.3.0 is ready.", Updater.status); result(1, null); assertNull("failed, dropped", Updater.ready);
        assertEquals("Version 1.3.0 is ready.", offer(manifest(k, "1.3.0", mine + 1, apk), apk)); p.autoUpdate(false); type("hi"); wait(61000); assertNotNull("off means off", Updater.ready); assertEquals("Version 1.3.0 is ready.", Updater.status); p.autoUpdate(true);
        for (int i = 0; i < 4; i++) { type("hey " + i); wait(20000); } assertEquals("waits while typing", "Version 1.3.0 is ready.", Updater.status); wait(60000); wait(60000); Thread.sleep(300); wait(10); assertNotEquals("installs once quiet", "Version 1.3.0 is ready.", Updater.status);
        Updater.trust = null; Updater.ready = null; Updater.busy = false;
    }
    @Test public void tapMode() throws Exception { p.auto(false); wait(10); type("hello"); wait(1500); assertEquals("hello", box); s.tapBubble(); wait(10); assertEquals("«HELLO»", box); s.tapBubble(); wait(10); assertEquals("hello", box); }
    @Test public void leavesOtherFieldsAlone() throws Exception {
        for (int t : new int[] { InputType.TYPE_CLASS_TEXT | InputType.TYPE_TEXT_VARIATION_PASSWORD, InputType.TYPE_CLASS_NUMBER, InputType.TYPE_CLASS_TEXT | InputType.TYPE_TEXT_VARIATION_URI, InputType.TYPE_CLASS_TEXT | InputType.TYPE_TEXT_VARIATION_EMAIL_ADDRESS }) { field("com.discord", t); type("secret"); wait(1200); assertEquals("secret", box); }
        field("com.android.chrome", 1); node.setViewIdResourceName("com.android.chrome:id/url_bar"); type("cats"); wait(1200); assertEquals("cats", box);
        field("any.other.app", 1); type("hi"); wait(1200); assertEquals("every app", "«HI»", box);
        field("com.discord", 1); p.on(false); type("hi"); wait(1200); assertEquals("off", "hi", box); p.on(true); wait(10); type("hi you"); wait(1200); assertEquals("on again", "«HI YOU»", box);
    }
    @Test public void mentionsCommandsAndTrouble() throws Exception {
        type("hey @bo"); wait(1200); assertEquals("picker open", "hey @bo", box); type("hey @bob how"); wait(1200); assertEquals("«HEY» @bob «HOW»", box);
        type(""); type("/nick me"); wait(1200); assertEquals("/nick me", box);
        type(""); down = "x"; p.langs("auto", "es"); type("offline"); wait(1200); assertEquals("offline", box); assertTrue(s.bubbleText().contains("busy")); down = null; s.tapBubble(); wait(50); assertEquals("«OFFLINE»", box);
        type(""); locked = true; type("stuck"); wait(1200); assertEquals("stuck", box); assertEquals("«STUCK»", s.bubbleText()); s.tapBubble();
        assertEquals("«STUCK»", ((android.content.ClipboardManager) s.getSystemService("clipboard")).getPrimaryClip().getItemAt(0).getText());
    }

    static void shot(View v, String name) throws Exception {
        Bitmap b = Bitmap.createBitmap(v.getWidth(), v.getHeight(), Bitmap.Config.ARGB_8888); Canvas c = new Canvas(b); c.drawColor(Ui.BASE); v.draw(c);
        FileOutputStream o = new FileOutputStream(System.getProperty("shots", "/tmp") + "/" + name + ".png"); b.compress(Bitmap.CompressFormat.PNG, 100, o); o.close();
    }
    @Test public void screens() throws Exception {
        MainActivity a = Robolectric.buildActivity(MainActivity.class).setup().get(); wait(500); ScrollView sv = (ScrollView) ((android.view.ViewGroup) a.findViewById(android.R.id.content)).getChildAt(0); shot(sv, "a-setup");
        android.provider.Settings.Secure.putString(a.getContentResolver(), "enabled_accessibility_services", "app.trai.translator/.TypeService"); p.langs("en", "ja"); p.used("ja"); p.used("ko"); a.onResume(); wait(500);
        View page = sv.getChildAt(0); page.measure(View.MeasureSpec.makeMeasureSpec(sv.getWidth(), View.MeasureSpec.EXACTLY), 0); page.layout(0, 0, page.getMeasuredWidth(), page.getMeasuredHeight()); shot(page, "a-main");
        Dialog d = a.pickLanguage(false); wait(300); shot(d.getWindow().getDecorView(), "a-pick");
    }
}
