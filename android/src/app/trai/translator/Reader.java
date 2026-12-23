package app.trai.translator;

import android.graphics.Rect;
import android.os.Handler;
import android.os.Looper;
import android.view.accessibility.AccessibilityNodeInfo;
import java.util.ArrayList;
import java.util.Arrays;
import java.util.HashSet;
import java.util.List;
import java.util.Set;

/** Follows the conversation on screen, translates what the other person writes, and stays out of anything that is not a chat. */
final class Reader {
    interface Host { AccessibilityNodeInfo root(); void heard(List<Translator.Heard> all, String error, Rect area); void quiet(); }
    private static final Set<String> CHATS = new HashSet<String>(Arrays.asList("com.discord", "com.whatsapp", "com.whatsapp.w4b", "org.telegram.messenger", "org.telegram.messenger.web", "org.thunderdog.challegram", "com.facebook.orca", "com.facebook.mlite", "com.instagram.android", "org.thoughtcrime.securesms", "com.Slack",
        "com.microsoft.teams", "jp.naver.line.android", "com.viber.voip", "com.google.android.apps.messaging", "com.samsung.android.messaging", "com.google.android.apps.dynamite", "com.snapchat.android", "com.tencent.mm", "com.kakao.talk", "com.zing.zalo", "im.vector.app", "com.skype.raider"));

    private static final Set<String> BROWSERS = new HashSet<String>(Arrays.asList("com.android.chrome", "com.chrome.beta", "org.mozilla.firefox", "com.sec.android.app.sbrowser", "com.microsoft.emmx", "com.brave.browser", "com.opera.browser", "com.opera.mini.native", "com.duckduckgo.mobile.android", "com.vivaldi.browser"));
    private final Host host; private final Prefs prefs; private final Handler h = new Handler(Looper.getMainLooper()); private final Incoming talk = new Incoming(); private final Set<String> chats = new HashSet<String>();
    private String page = "", at = ""; private int turn, check; private boolean waiting, complained; private long rest; private List<String> pending = new ArrayList<String>();
    private final Runnable look = new Runnable() { @Override public void run() { waiting = false; try { look(); } catch (RuntimeException ignored) { D("threw " + android.util.Log.getStackTraceString(ignored)); } } };     // a screen that closed halfway through
    Reader(Host host, Prefs prefs) { this.host = host; this.prefs = prefs; }

    /** Something on screen changed. Apps report this many times a second, so look once things settle. */
    void changed() { if (waiting || !prefs.on() || !prefs.readTheirs()) return; waiting = true; h.postDelayed(look, 600); }
    void sent(String text) { D("sent " + text); talk.sent(text); check = 3; changed(); }
    void stop() { turn++; waiting = false; h.removeCallbacks(look); pending.clear(); talk.forget(); at = ""; host.quiet(); }

    static void D(String s) { android.util.Log.i("TRAIDBG", s); }
    private void look() {
        AccessibilityNodeInfo root = host.root(); if (root == null || root.getPackageName() == null) return;
        if (!CHATS.contains(root.getPackageName().toString()) && chats.isEmpty() && check == 0) { left(); return; }
        String pkg = root.getPackageName().toString(), where = pkg + "|" + (BROWSERS.contains(pkg) ? page(root, pkg) : ""); boolean chat = CHATS.contains(pkg) || chats.contains(where), just = check > 0;
        if (chat) check = 0; else left(); if (!chat && !just) return;
        AccessibilityNodeInfo box = box(root, null), area = box == null ? null : above(box); D("look " + where + " check " + check + " box " + (box != null) + " area " + (area == null ? null : area.getClassName())); if (area == null) { left(); return; }
        Rect r = new Rect(); area.getBoundsInScreen(r); List<Incoming.Piece> p = new ArrayList<Incoming.Piece>(); next = 0; read(area, -1, r, p, 0); List<String> now = Incoming.messages(p); D("now " + now + " shows " + talk.shows(now) + " box [" + TypeService.textOf(box) + "] view " + r);
        if (!chat) { check--; if (!talk.shows(now) || TypeService.textOf(box).trim().length() > 0) { if (check > 0) changed(); return; } chats.add(where); }
        if (!where.equals(at)) { at = where; turn++; pending.clear(); host.quiet(); }
        if (android.os.SystemClock.uptimeMillis() < rest) { changed(); return; }
        List<String> fresh = pending; pending = new ArrayList<String>(); fresh.addAll(talk.look(where, now)); if (!fresh.isEmpty()) translate(fresh, r, turn);
    }
    private void left() { if (at.isEmpty()) return; at = ""; turn++; pending.clear(); talk.forget(); host.quiet(); }

    private void translate(final List<String> all, final Rect area, final int mine) {
        final List<Translator.Heard> got = new ArrayList<Translator.Heard>(); final int[] i = { 0 };
        Translator.hear(all.get(0), prefs.mine(), prefs.to(), prefs.engine(), prefs.key(), new Translator.Ear() {
            @Override public void ok(Translator.Heard x) {
                D("got " + x.from + " " + x.text + " " + (mine == turn)); if (mine != turn) return; complained = false;
                if (!x.from.equals(prefs.mine()) && !Incoming.plain(x.text).equals(Incoming.plain(x.original))) got.add(x);
                if (++i[0] < all.size()) Translator.hear(all.get(i[0]), prefs.mine(), prefs.to(), prefs.engine(), prefs.key(), this); else if (!got.isEmpty()) host.heard(got, null, area);
            }
            @Override public void failed(String why) {
                D("failed " + why); if (mine != turn) return; rest = android.os.SystemClock.uptimeMillis() + 20000; pending.addAll(0, all.subList(Math.max(i[0], all.size() - 6), all.size()));
                if (!got.isEmpty() || !complained) host.heard(got, got.isEmpty() ? why : null, area); complained = true; h.postDelayed(look, 20500);      // say it once, then keep trying quietly
            }
        });
    }

    /** A browser is many places at once, so go by the site and not just the app. The address bar hides while scrolling. */
    private String page(AccessibilityNodeInfo root, String pkg) {
        for (String id : new String[] { "url_bar", "mozac_browser_toolbar_url_view", "location_bar_edit_text", "url_field" }) {
            List<AccessibilityNodeInfo> n = root.findAccessibilityNodeInfosByViewId(pkg + ":id/" + id);
            if (n != null && !n.isEmpty() && n.get(0) != null && n.get(0).getText() != null) return page = n.get(0).getText().toString().replaceFirst("^https?://", "").replaceFirst("/.*", "");
        }
        return page;
    }
    /** The box being written in, or else the lowest one. */
    private static AccessibilityNodeInfo box(AccessibilityNodeInfo n, AccessibilityNodeInfo best) {
        if (n == null) return best;
        if (n.isEditable() && !n.isPassword() && n.isVisibleToUser()) { if (n.isFocused()) return n; if (best == null || top(n) > top(best)) best = n; return best; }
        for (int i = 0; i < n.getChildCount(); i++) { best = box(n.getChild(i), best); if (best != null && best.isFocused()) return best; }
        return best;
    }
    private static int top(AccessibilityNodeInfo n) { Rect r = new Rect(); n.getBoundsInScreen(r); return r.top; }

    /** The conversation is the big area right above the box the person writes in. */
    static AccessibilityNodeInfo above(AccessibilityNodeInfo box) {
        Rect b = new Rect(), r = new Rect(); box.getBoundsInScreen(b); AccessibilityNodeInfo at = box;
        for (int up = 0; up < 20 && (at = at.getParent()) != null; up++) {
            AccessibilityNodeInfo best = null; long size = 0;
            for (int i = 0; i < at.getChildCount(); i++) {
                AccessibilityNodeInfo c = at.getChild(i); if (c == null) continue; c.getBoundsInScreen(r); int wide = Math.min(r.right, b.right) - Math.max(r.left, b.left);
                if (r.height() < 2 * b.height() || r.height() < 200 || r.top >= b.top || r.bottom > b.bottom || wide < Math.min(r.width(), b.width()) * .6) continue;
                if ((long) r.width() * r.height() > size) { size = (long) r.width() * r.height(); best = c; }
            }
            if (best != null) return best;
        }
        return null;
    }

    private int next;
    private void read(AccessibilityNodeInfo n, int group, Rect view, List<Incoming.Piece> all, int deep) {
        if (n == null || deep > 60 || all.size() > 1500 || !n.isVisibleToUser() || n.isEditable()) return;
        String kind = n.getClassName() == null ? "" : n.getClassName().toString(); if (kind.endsWith("Button")) return;
        Rect r = new Rect(); n.getBoundsInScreen(r); if (deep > 0 && (r.bottom <= view.top || r.top >= view.bottom)) return;
        if (n.getCollectionItemInfo() != null) group = next++;
        boolean list = n.isScrollable() && !kind.contains("WebView") || kind.endsWith("RecyclerView") || kind.endsWith("ListView"); int had = all.size(), kids = n.getChildCount(); String t = n.getText() == null ? "" : n.getText().toString();
        if (!t.trim().isEmpty() && kids == 0) { all.add(new Incoming.Piece(group, t, r.top, r.bottom)); return; }
        for (int i = 0; i < kids; i++) read(n.getChild(i), list ? next++ : group, view, all, deep + 1);
        if (all.size() > had || kind.contains("Image")) return;
        if (t.trim().isEmpty() && n.getContentDescription() != null && deep > 0) t = n.getContentDescription().toString();
        if (!t.trim().isEmpty()) all.add(new Incoming.Piece(group, t, r.top, r.bottom));
    }
}
