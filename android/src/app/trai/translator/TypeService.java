package app.trai.translator;

import android.accessibilityservice.AccessibilityService;
import android.accessibilityservice.AccessibilityServiceInfo;
import android.content.ClipData;
import android.content.ClipboardManager;
import android.content.ComponentName;
import android.content.SharedPreferences;
import android.graphics.PixelFormat;
import android.graphics.Rect;
import android.os.Bundle;
import android.os.Handler;
import android.os.Looper;
import android.provider.Settings;
import android.text.InputType;
import android.view.Gravity;
import android.view.View;
import android.view.WindowManager;
import android.view.accessibility.AccessibilityEvent;
import android.view.accessibility.AccessibilityNodeInfo;
import android.widget.LinearLayout;
import android.widget.TextView;
import java.util.Locale;

/** Watches the text box being typed in, in any app, and swaps in the translation. Nothing typed is stored or logged. */
public class TypeService extends AccessibilityService implements SharedPreferences.OnSharedPreferenceChangeListener, Reader.Host {
    final Msg msg = new Msg();
    private final Handler h = new Handler(Looper.getMainLooper());
    private Reader reader; private Prefs prefs; private AccessibilityNodeInfo node; private String boxId = ""; private int turn; private String ready, readyFor;
    private LinearLayout bubble; private TextView main, hint; private boolean shown; private Runnable onTap; private long typed; private String offered = "";

    /** Updates wait until nobody has typed for a moment, because Android restarts TrAI to install one. */
    private final Runnable update = new Runnable() { @Override public void run() {
        h.postDelayed(this, 60000); Updater.now(TypeService.this, prefs);
        if (prefs.autoUpdate() && Updater.ready != null && Updater.confirm == null && !offered.equals(Updater.ready.version) && android.os.SystemClock.uptimeMillis() - typed > 30000) { offered = Updater.ready.version; Updater.install(TypeService.this, false); }
    } };

    private final Runnable paused = new Runnable() { @Override public void run() { translate(false); } };
    private final Runnable hide = new Runnable() { @Override public void run() { hideBubble(); } };

    @Override protected void onServiceConnected() { start(); }
    void start() { Lang.load(this); prefs = new Prefs(this); reader = new Reader(this, prefs); prefs.p.registerOnSharedPreferenceChangeListener(this); listenTo(); h.postDelayed(update, 10000);
        Updater.needsTap = new Runnable() { @Override public void run() {
            show("TrAI " + Updater.ready.version + " is ready", "Tap to install", false, false, new Runnable() { @Override public void run() { hideBubble(); Updater.install(TypeService.this, true); } }); h.postDelayed(hide, 15000); } };
    }
    @Override public void onSharedPreferenceChanged(SharedPreferences p, String k) { if ("checked".equals(k) || "update".equals(k)) return; reset(); reader.stop(); if (k == null || k.equals("on")) listenTo(); }

    /** While TrAI is off, Android stops telling us about every other app, so nothing typed reaches TrAI at all. */
    private void listenTo() {
        AccessibilityServiceInfo i = getServiceInfo(); if (i == null) return;
        i.eventTypes = AccessibilityEvent.TYPE_VIEW_TEXT_CHANGED | AccessibilityEvent.TYPE_VIEW_FOCUSED | AccessibilityEvent.TYPE_WINDOW_STATE_CHANGED | AccessibilityEvent.TYPE_WINDOW_CONTENT_CHANGED;
        i.packageNames = prefs.on() ? null : new String[] { getPackageName() }; setServiceInfo(i);
    }

    @Override public void onAccessibilityEvent(AccessibilityEvent e) {
        if (prefs == null || !prefs.on() || e.getPackageName() == null) return;
        String pkg = e.getPackageName().toString(); if (pkg.equals(getPackageName())) return;    // our own window has its own preview
        if (!pkg.equals("com.android.systemui") && !pkg.equals(keyboard())) reader.changed();
        if (e.getEventType() == AccessibilityEvent.TYPE_WINDOW_CONTENT_CHANGED) { emptied(pkg); return; }
        if (e.getEventType() == AccessibilityEvent.TYPE_WINDOW_STATE_CHANGED) { if (!pkg.equals("com.android.systemui") && !pkg.equals(keyboard())) hideBubble(); return; }
        AccessibilityNodeInfo n = e.getSource(); if (n == null) return;
        String id = pkg + "/" + n.getWindowId() + "/" + n.getViewIdResourceName() + "/" + n.hashCode();
        if (!id.equals(boxId)) { reset(); boxId = id; }
        if (e.getEventType() != AccessibilityEvent.TYPE_VIEW_TEXT_CHANGED || !translatable(n)) return;
        typed = android.os.SystemClock.uptimeMillis(); node = n; onText(textOf(n));
    }

    /** Many apps empty the box themselves after sending, and Android does not call that a text change. */
    private void emptied(String pkg) {
        if (msg.box.trim().isEmpty() || node == null || node.getPackageName() == null || !pkg.equals(node.getPackageName().toString())) return;
        if (node.refresh() && textOf(node).trim().isEmpty()) onText("");
    }

    private String keyboard() {
        String k = Settings.Secure.getString(getContentResolver(), Settings.Secure.DEFAULT_INPUT_METHOD); ComponentName c = k == null ? null : ComponentName.unflattenFromString(k);
        return c == null ? "" : c.getPackageName();
    }

    static String textOf(AccessibilityNodeInfo n) { return n.getText() == null || n.isShowingHintText() ? "" : n.getText().toString(); }

    static boolean translatable(AccessibilityNodeInfo n) {
        if (!n.isEditable() || n.isPassword()) return false;
        int type = n.getInputType(), cls = type & InputType.TYPE_MASK_CLASS, var = type & InputType.TYPE_MASK_VARIATION;
        if (type != 0 && cls != InputType.TYPE_CLASS_TEXT) return false;     // phone numbers, codes, dates
        if (cls == InputType.TYPE_CLASS_TEXT && (var == InputType.TYPE_TEXT_VARIATION_PASSWORD || var == InputType.TYPE_TEXT_VARIATION_VISIBLE_PASSWORD || var == InputType.TYPE_TEXT_VARIATION_WEB_PASSWORD
            || var == InputType.TYPE_TEXT_VARIATION_EMAIL_ADDRESS || var == InputType.TYPE_TEXT_VARIATION_WEB_EMAIL_ADDRESS || var == InputType.TYPE_TEXT_VARIATION_URI)) return false;
        String about = ((n.getViewIdResourceName() == null ? "" : n.getViewIdResourceName().replaceFirst("^[^/]*/", "")) + " " + (n.getHintText() == null ? "" : n.getHintText())).toLowerCase(Locale.ROOT);
        return !about.contains("url_bar") && !about.contains("web address") && !about.contains("password");
    }

    private void onText(String t) {
        String was = msg.box;
        switch (msg.onText(t)) {
            case NONE: return;
            case CLEARED: if (was.trim().length() > 1) reader.sent(was); turn++; h.removeCallbacks(paused); hideBubble(); return;
            case RESTORE: restore(); return;
            default: turn++; h.removeCallbacks(paused); h.postDelayed(paused, prefs.auto() ? Math.max(300, prefs.pause()) : 300);
        }
    }

    private void translate(final boolean swapNow) {
        if (msg.source.trim().isEmpty() || msg.busyWithToken() || msg.showsTranslation()) return;
        final int mine = ++turn; final String source = msg.source;
        Translator.translate(source, msg.mixed ? "auto" : prefs.from(), prefs.to(), prefs.engine(), prefs.key(), new Translator.Done() {
            @Override public void ok(String t) {
                if (mine != turn || !source.equals(msg.source)) return;
                ready = t; readyFor = source;
                if (swapNow || (prefs.auto() && !msg.justRestored())) swap();
                else show(t.trim(), "Tap to use this", false, false, new Runnable() { @Override public void run() { swap(); } });
            }
            @Override public void failed(String why) { if (mine == turn) show(why, "Tap to try again", true, false, new Runnable() { @Override public void run() { translate(swapNow); } }); }
        });
    }

    private void swap() {
        final String t = ready; if (t == null || !msg.source.equals(readyFor)) return;
        if (node == null || !node.refresh()) return;
        if (!textOf(node).equals(msg.box)) return;      // newer typing is on its way as an event
        if (!put(t)) {
            show(t.trim(), "This app keeps its text box locked. Tap to copy", false, false, new Runnable() { @Override public void run() {
                ((ClipboardManager) getSystemService(CLIPBOARD_SERVICE)).setPrimaryClip(ClipData.newPlainText("TrAI", t)); hideBubble(); } });
            return;
        }
        msg.applied(t);
        show(msg.source.trim(), "Tap to bring your words back", false, true, new Runnable() { @Override public void run() { restore(); } });
        h.postDelayed(hide, 6000);
    }

    private void restore() { turn++; h.removeCallbacks(paused); if (put(msg.source)) { msg.undone(); hideBubble(); translate(false); } }

    private boolean put(String text) {
        if (node == null) return false;
        String before = msg.box; msg.box = text;                               // our own change comes back as an event too
        Bundle b = new Bundle(); b.putCharSequence(AccessibilityNodeInfo.ACTION_ARGUMENT_SET_TEXT_CHARSEQUENCE, text);
        if (!node.performAction(AccessibilityNodeInfo.ACTION_SET_TEXT, b)) { msg.box = before; return false; }
        b = new Bundle(); b.putInt(AccessibilityNodeInfo.ACTION_ARGUMENT_SELECTION_START_INT, text.length()); b.putInt(AccessibilityNodeInfo.ACTION_ARGUMENT_SELECTION_END_INT, text.length());
        node.performAction(AccessibilityNodeInfo.ACTION_SET_SELECTION, b);
        return true;
    }

    private void reset() { turn++; h.removeCallbacks(paused); msg.clear(); node = null; boxId = ""; ready = readyFor = null; hideBubble(); }

    // ---- floating bubble ----

    private void show(String text, String tip, boolean bad, boolean own, Runnable tap) {
        h.removeCallbacks(hide);
        if (bubble == null) {
            bubble = new LinearLayout(this); bubble.setOrientation(LinearLayout.VERTICAL); bubble.setBackground(Ui.round(this, Ui.INK, 18, Ui.LINE)); int p = Ui.dp(this, 16); bubble.setPadding(p, Ui.dp(this, 11), p, Ui.dp(this, 11));
            main = Ui.text(this, "", 16, Ui.THEY); main.setMaxLines(4); hint = Ui.text(this, "", 13, Ui.MUTED); bubble.addView(main); bubble.addView(hint);
            bubble.setOnClickListener(new View.OnClickListener() { @Override public void onClick(View v) { if (onTap != null) onTap.run(); } });
        }
        onTap = tap; main.setText(text); main.setTextColor(bad ? Ui.BAD : own ? Ui.YOU : Ui.THEY); hint.setText(tip);
        int sw = getResources().getDisplayMetrics().widthPixels, m = Ui.dp(this, 12); main.setMaxWidth(Math.min(sw - 2 * m, Ui.dp(this, 480)) - Ui.dp(this, 32));
        bubble.measure(View.MeasureSpec.makeMeasureSpec(sw - 2 * m, View.MeasureSpec.AT_MOST), 0);
        Rect r = new Rect(); if (node != null) node.getBoundsInScreen(r);
        WindowManager.LayoutParams lp = new WindowManager.LayoutParams(WindowManager.LayoutParams.WRAP_CONTENT, WindowManager.LayoutParams.WRAP_CONTENT, WindowManager.LayoutParams.TYPE_ACCESSIBILITY_OVERLAY,
            WindowManager.LayoutParams.FLAG_NOT_FOCUSABLE | WindowManager.LayoutParams.FLAG_NOT_TOUCH_MODAL | WindowManager.LayoutParams.FLAG_LAYOUT_IN_SCREEN | WindowManager.LayoutParams.FLAG_LAYOUT_NO_LIMITS, PixelFormat.TRANSLUCENT);
        lp.gravity = Gravity.TOP | Gravity.LEFT; lp.x = Math.max(m, Math.min(r.left, sw - bubble.getMeasuredWidth() - m)); lp.y = Math.max(Ui.dp(this, 40), r.top - bubble.getMeasuredHeight() - Ui.dp(this, 10)); lp.setTitle("TrAI");
        WindowManager w = (WindowManager) getSystemService(WINDOW_SERVICE);
        try { if (shown) w.updateViewLayout(bubble, lp); else { w.addView(bubble, lp); shown = true; } } catch (RuntimeException e) { shown = false; }
    }
    private void hideBubble() {
        h.removeCallbacks(hide); if (!shown) return; shown = false;
        try { ((WindowManager) getSystemService(WINDOW_SERVICE)).removeView(bubble); } catch (RuntimeException ignored) { }
    }

    // ---- what they wrote ----

    private LinearLayout card; private boolean carded; private final java.util.List<Translator.Heard> theirs = new java.util.ArrayList<Translator.Heard>();
    private final Runnable putAway = new Runnable() { @Override public void run() { quiet(); } };

    @Override public AccessibilityNodeInfo root() { return getRootInActiveWindow(); }
    @Override public void heard(java.util.List<Translator.Heard> all, String error, Rect area) {
        h.removeCallbacks(putAway); if (!carded) theirs.clear(); theirs.addAll(all); while (theirs.size() > 3) theirs.remove(0);
        int p = Ui.dp(this, 16), m = Ui.dp(this, 12), sw = getResources().getDisplayMetrics().widthPixels, width = Math.min(sw - 2 * m, Ui.dp(this, 480));
        if (card == null) { card = new LinearLayout(this); card.setOrientation(LinearLayout.VERTICAL); card.setBackground(Ui.round(this, Ui.INK, 18, Ui.LINE)); card.setPadding(p, Ui.dp(this, 11), p, Ui.dp(this, 12)); card.setContentDescription(null);
            card.setOnClickListener(new View.OnClickListener() { @Override public void onClick(View v) { quiet(); } }); }
        card.removeAllViews(); String from = theirs.isEmpty() ? "" : Lang.find(theirs.get(theirs.size() - 1).from).name; if (from.equals(Lang.AUTO.name)) from = "";
        card.addView(Ui.text(this, from.isEmpty() ? "They wrote" : "They wrote in " + from, 13, Ui.THEY));
        for (Translator.Heard x : theirs) {
            TextView a = Ui.text(this, x.text, 16, Ui.TEXT), b = Ui.text(this, x.original.replace('\n', ' '), 13, Ui.MUTED); a.setMaxLines(6); b.setSingleLine(true); a.setEllipsize(android.text.TextUtils.TruncateAt.END); b.setEllipsize(android.text.TextUtils.TruncateAt.END);
            card.addView(a, Ui.lp(LinearLayout.LayoutParams.MATCH_PARENT, LinearLayout.LayoutParams.WRAP_CONTENT, 0, Ui.dp(this, 7))); card.addView(b);
        }
        if (error != null) card.addView(Ui.text(this, error, 14, Ui.BAD));
        WindowManager.LayoutParams lp = new WindowManager.LayoutParams(width, WindowManager.LayoutParams.WRAP_CONTENT, WindowManager.LayoutParams.TYPE_ACCESSIBILITY_OVERLAY,
            WindowManager.LayoutParams.FLAG_NOT_FOCUSABLE | WindowManager.LayoutParams.FLAG_NOT_TOUCH_MODAL | WindowManager.LayoutParams.FLAG_LAYOUT_IN_SCREEN | WindowManager.LayoutParams.FLAG_LAYOUT_NO_LIMITS, PixelFormat.TRANSLUCENT);
        lp.gravity = Gravity.TOP | Gravity.LEFT; lp.x = (sw - width) / 2; lp.y = Math.max(Ui.dp(this, 40), area.top + Ui.dp(this, 8)); lp.setTitle("TrAI: what they wrote"); WindowManager w = (WindowManager) getSystemService(WINDOW_SERVICE);
        try { if (carded) w.updateViewLayout(card, lp); else { w.addView(card, lp); carded = true; } } catch (RuntimeException e) { carded = false; }
        h.postDelayed(putAway, 20000);
    }
    @Override public void quiet() { h.removeCallbacks(putAway); if (!carded) return; carded = false; try { ((WindowManager) getSystemService(WINDOW_SERVICE)).removeView(card); } catch (RuntimeException ignored) { } }
    String cardText() { if (!carded) return null; StringBuilder s = new StringBuilder(); for (int i = 0; i < card.getChildCount(); i++) s.append(i > 0 ? "|" : "").append(((TextView) card.getChildAt(i)).getText()); return s.toString(); }
    View card() { return card; }
    Reader reader() { return reader; }

    String bubbleText() { return shown ? main.getText().toString() : null; }
    void tapBubble() { bubble.performClick(); }

    @Override public void onInterrupt() { if (prefs != null) { reset(); reader.stop(); } }
    @Override public void onDestroy() { h.removeCallbacks(update); Updater.needsTap = null; if (prefs != null) { reset(); reader.stop(); prefs.p.unregisterOnSharedPreferenceChangeListener(this); } super.onDestroy(); }
}
