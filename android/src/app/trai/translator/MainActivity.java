package app.trai.translator;

import android.app.Activity;
import android.app.Dialog;
import android.content.ComponentName;
import android.content.Context;
import android.content.Intent;
import android.net.Uri;
import android.os.Build;
import android.os.Bundle;
import android.os.Handler;
import android.provider.Settings;
import android.text.Editable;
import android.text.InputType;
import android.text.TextUtils;
import android.text.TextWatcher;
import android.view.Gravity;
import android.view.View;
import android.view.ViewGroup;
import android.view.Window;
import android.view.WindowManager;
import android.widget.AdapterView;
import android.widget.BaseAdapter;
import android.widget.EditText;
import android.widget.ImageView;
import android.widget.LinearLayout;
import android.widget.ListView;
import android.widget.ScrollView;
import android.widget.TextView;
import java.util.ArrayList;
import java.util.List;

public class MainActivity extends Activity {
    private static final int FILL = ViewGroup.LayoutParams.MATCH_PARENT, WRAP = ViewGroup.LayoutParams.WRAP_CONTENT;
    private Prefs prefs; private LinearLayout page, setup, pauseRow, keyRow, power; private TextView fromName, toName, theirs, state, stateTip, serviceTip, updateTip, updateGo; private EditText yours, key; private Ui.Power knob; private boolean loading;
    private final Handler h = new Handler(); private int turn;
    private final Runnable go = new Runnable() { @Override public void run() { preview(); } };

    static boolean serviceOn(Context c) {
        String on = Settings.Secure.getString(c.getContentResolver(), Settings.Secure.ENABLED_ACCESSIBILITY_SERVICES); if (on == null) return false;
        ComponentName me = new ComponentName(c, TypeService.class);
        for (String s : on.split(":")) if (me.equals(ComponentName.unflattenFromString(s))) return true;
        return false;
    }

    private int dp(float v) { return Ui.dp(this, v); }
    private void add(View v, int top) { page.addView(v, Ui.lp(FILL, WRAP, 0, dp(top))); }

    @Override protected void onCreate(Bundle b) {
        super.onCreate(b); prefs = new Prefs(this); Lang.load(this);
        ScrollView sv = new ScrollView(this); sv.setFillViewport(true); sv.setVerticalScrollBarEnabled(false); sv.setClipToPadding(false); sv.setFitsSystemWindows(true);
        page = new LinearLayout(this); page.setOrientation(LinearLayout.VERTICAL); page.setFocusableInTouchMode(true); int m = dp(22);
        int wide = getResources().getDisplayMetrics().widthPixels, side = Math.max(m, (wide - dp(600)) / 2); page.setPadding(side, dp(14), side, dp(36)); sv.addView(page); setContentView(sv);
        header(); setupCard(); languages(); conversation(); powerButton(); timing(); reading(); service(); updates();
        add(Ui.heading(this, "What leaves your phone", 20, Ui.TEXT), 32);
        add(Ui.text(this, "While TrAI is on, what you type in any text box is sent to the service above to be translated. That includes notes and emails, so turn it off for anything private. In chats, the messages you receive are sent too, unless you switch that off above. Passwords, numbers and web addresses are never sent, and TrAI saves none of it. While it is off, TrAI sees nothing. To find updates, TrAI asks GitHub for the newest version and sends nothing about you.", 15, Ui.MUTED), 8);
        add(Ui.text(this, "TrAI by Shaun Rustage. Open source.", 15, Ui.MUTED), 24);
        preview();
    }
    @Override protected void onResume() { super.onResume(); Updater.changed = new Runnable() { @Override public void run() { showUpdate(); } }; sync(); showUpdate(); Updater.now(this, prefs); }
    @Override protected void onPause() { Updater.changed = null; super.onPause(); }

    private void header() {
        LinearLayout r = row(); ImageView i = new ImageView(this); i.setImageResource(R.drawable.ic_mark); r.addView(i, new LinearLayout.LayoutParams(dp(34), dp(34)));
        TextView t = Ui.heading(this, "TrAI", 22, Ui.TEXT); LinearLayout.LayoutParams p = new LinearLayout.LayoutParams(0, WRAP, 1); p.leftMargin = dp(10); r.addView(t, p);
        page.addView(r);
    }
    private void powerButton() {
        power = row(); power.setPadding(dp(18), dp(18), dp(18), dp(18)); power.setBackground(Ui.press(this, Ui.round(this, Ui.SURFACE, 24, 0), 24)); power.setClickable(true); power.setFocusable(true);
        knob = new Ui.Power(this); power.addView(knob, new LinearLayout.LayoutParams(dp(84), dp(84))); LinearLayout t = new LinearLayout(this); t.setOrientation(LinearLayout.VERTICAL);
        state = Ui.heading(this, "", 24, Ui.TEXT); stateTip = Ui.text(this, "", 15, Ui.MUTED); t.addView(state); t.addView(stateTip, Ui.lp(FILL, WRAP, 0, dp(4))); LinearLayout.LayoutParams p = new LinearLayout.LayoutParams(0, WRAP, 1); p.leftMargin = dp(18); power.addView(t, p);
        power.setOnClickListener(new View.OnClickListener() { @Override public void onClick(View v) {
            if (!serviceOn(MainActivity.this)) { prefs.on(true); open(new Intent(Settings.ACTION_ACCESSIBILITY_SETTINGS)); return; }
            prefs.on(!prefs.on()); sync(); } }); add(power, 24);
    }
    private LinearLayout row() { LinearLayout r = new LinearLayout(this); r.setGravity(Gravity.CENTER_VERTICAL); return r; }

    private void setupCard() {
        setup = new LinearLayout(this); setup.setOrientation(LinearLayout.VERTICAL); int p = dp(20); setup.setPadding(p, p, p, p); setup.setBackground(Ui.round(this, Ui.YOU, 24, 0));
        setup.addView(Ui.heading(this, "Let TrAI into your chats", 22, Ui.INK));
        TextView t = Ui.text(this, "TrAI uses Android's accessibility service to read the message you are writing and replace it with the translation. It works in every app. On the next screen, open TrAI and turn it on.", 15, Ui.INK); setup.addView(t, Ui.lp(FILL, WRAP, 0, dp(8)));
        TextView b = Ui.button(this, "Turn on in accessibility settings", Ui.INK, Ui.TEXT); setup.addView(b, Ui.lp(FILL, WRAP, 0, dp(16)));
        b.setOnClickListener(new View.OnClickListener() { @Override public void onClick(View v) { open(new Intent(Settings.ACTION_ACCESSIBILITY_SETTINGS)); } });
        if (Build.VERSION.SDK_INT >= 33) {
            setup.addView(Ui.text(this, "If Android calls it a restricted setting: open app info, tap the three dots at the top, then Allow restricted settings.", 14, Ui.INK), Ui.lp(FILL, WRAP, 0, dp(14)));
            TextView i = Ui.button(this, "Open app info", 0x1F0D1C22, Ui.INK); setup.addView(i, Ui.lp(FILL, WRAP, 0, dp(10)));
            i.setOnClickListener(new View.OnClickListener() { @Override public void onClick(View v) { open(new Intent(Settings.ACTION_APPLICATION_DETAILS_SETTINGS, Uri.parse("package:" + getPackageName()))); } });
        }
        add(setup, 16);
    }
    private void open(Intent i) { try { startActivity(i); } catch (RuntimeException e) { startActivity(new Intent(Settings.ACTION_SETTINGS)); } }

    private void languages() {
        LinearLayout r = row(), col = new LinearLayout(this); col.setOrientation(LinearLayout.VERTICAL); r.addView(col, new LinearLayout.LayoutParams(0, WRAP, 1));
        fromName = language(col, "You write", Ui.YOU, true); toName = language(col, "They read", Ui.THEY, false);
        android.widget.FrameLayout s = new android.widget.FrameLayout(this); s.setBackground(Ui.press(this, Ui.round(this, Ui.RAISED, 18, 0), 18)); s.addView(new Ui.Glyph(this, "swap", Ui.TEXT)); s.setContentDescription("Swap languages"); s.setClickable(true); s.setFocusable(true);
        s.setOnClickListener(new View.OnClickListener() { @Override public void onClick(View v) { if (prefs.from().equals("auto")) return; prefs.langs(prefs.to(), prefs.from()); sync(); preview(); } });
        r.addView(s, new LinearLayout.LayoutParams(dp(56), dp(56))); add(r, 18);
    }
    private TextView language(LinearLayout col, String label, int colour, final boolean mine) {
        LinearLayout b = new LinearLayout(this); b.setOrientation(LinearLayout.VERTICAL); b.setPadding(0, dp(6), 0, dp(6)); b.setBackground(Ui.press(this, Ui.round(this, Ui.BASE, 14, 0), 14)); b.setClickable(true); b.setFocusable(true);
        b.addView(Ui.text(this, label, 15, Ui.MUTED)); LinearLayout r = row(); final TextView n = Ui.heading(this, "", 36, colour); n.setMaxLines(2); r.addView(n); r.addView(new Ui.Glyph(this, "down", colour), new LinearLayout.LayoutParams(dp(34), dp(40))); b.addView(r);
        b.setOnClickListener(new View.OnClickListener() { @Override public void onClick(View v) { pickLanguage(mine); } }); col.addView(b); return n;
    }
    private static void fit(TextView t, String name) { t.setText(name); t.setTextSize(name.length() > 17 ? 24 : name.length() > 12 ? 29 : 36); }

    private void conversation() {
        LinearLayout c = new LinearLayout(this); c.setOrientation(LinearLayout.VERTICAL); int px = dp(18), py = dp(14);
        yours = new EditText(this); yours.setText("Hey! Are you free to play tonight?"); yours.setTextColor(Ui.YOU); yours.setTextSize(17); yours.setBackground(Ui.speech(this, Ui.SURFACE, true)); yours.setPadding(px, py, px, py); yours.setContentDescription("Try it: write a message"); yours.setHint("Write something"); yours.setHintTextColor(Ui.MUTED); yours.setMaxLines(4);
        yours.setInputType(InputType.TYPE_CLASS_TEXT | InputType.TYPE_TEXT_FLAG_CAP_SENTENCES | InputType.TYPE_TEXT_FLAG_MULTI_LINE);
        yours.addTextChangedListener(new After() { @Override void changed(String s) { h.removeCallbacks(go); h.postDelayed(go, 350); } });
        LinearLayout.LayoutParams a = Ui.lp(FILL, WRAP, 0, 0); a.rightMargin = dp(44); c.addView(yours, a);
        theirs = Ui.text(this, "", 17, Ui.INK); theirs.setBackground(Ui.speech(this, Ui.THEY, false)); theirs.setPadding(px, py, px, py); theirs.setMinHeight(dp(50)); theirs.setAccessibilityLiveRegion(View.ACCESSIBILITY_LIVE_REGION_POLITE);
        a = Ui.lp(FILL, WRAP, 0, dp(10)); a.leftMargin = dp(44); c.addView(theirs, a); add(c, 14);
    }
    private void preview() {
        final int mine = ++turn; String s = yours.getText().toString().trim();
        if (s.isEmpty()) { answer("They read your message here", false); return; }
        theirs.setAlpha(.75f);
        Translator.translate(s, prefs.from(), prefs.to(), prefs.engine(), prefs.key(), new Translator.Done() {
            @Override public void ok(String t) { if (mine == turn) answer(t, false); }
            @Override public void failed(String why) { if (mine == turn) answer(why, true); }
        });
    }
    private void answer(String t, boolean bad) { theirs.setAlpha(1); theirs.setText(t); theirs.setTextColor(bad ? Ui.BAD : Ui.INK); theirs.setBackground(Ui.speech(this, bad ? Ui.RAISED : Ui.THEY, false)); }

    private void timing() {
        add(Ui.heading(this, "Swap my words", 20, Ui.TEXT), 30);
        Ui.Segments s = new Ui.Segments(this, new String[] { "While I type", "When I tap" }, prefs.auto() ? 0 : 1, new Ui.Pick() { @Override public void at(int i) { prefs.auto(i == 0); sync(); } }); page.addView(s, Ui.lp(FILL, dp(56), 0, dp(12)));
        pauseRow = new LinearLayout(this); pauseRow.setOrientation(LinearLayout.VERTICAL); pauseRow.addView(Ui.text(this, "After a pause that is", 15, Ui.MUTED)); final int[] ms = { 600, 900, 1600 };
        pauseRow.addView(new Ui.Segments(this, new String[] { "Short", "Medium", "Long" }, prefs.pause() <= 600 ? 0 : prefs.pause() <= 900 ? 1 : 2, new Ui.Pick() { @Override public void at(int i) { prefs.pause(ms[i]); } }), Ui.lp(FILL, dp(56), 0, dp(8))); add(pauseRow, 16);
    }

    private void reading() {
        add(Ui.heading(this, "Translate what they write to me", 20, Ui.TEXT), 30);
        page.addView(new Ui.Segments(this, new String[] { "On", "Off" }, prefs.readTheirs() ? 0 : 1, new Ui.Pick() { @Override public void at(int i) { prefs.readTheirs(i == 0); } }), Ui.lp(FILL, dp(56), 0, dp(12)));
        add(Ui.text(this, "TrAI works out their language and shows new messages in yours, at the top of the chat. Tap the card to put it away.", 15, Ui.MUTED), 10);
    }

    private void service() {
        add(Ui.heading(this, "Translation service", 20, Ui.TEXT), 30); final String[] e = { "free", "google", "deepl" };
        page.addView(new Ui.Segments(this, new String[] { "Free", "Google Cloud", "DeepL" }, prefs.engine().equals("google") ? 1 : prefs.engine().equals("deepl") ? 2 : 0, new Ui.Pick() { @Override public void at(int i) { prefs.engine(e[i]); sync(); preview(); } }), Ui.lp(FILL, dp(56), 0, dp(12)));
        serviceTip = Ui.text(this, "", 15, Ui.MUTED); add(serviceTip, 10); keyRow = row();
        key = new EditText(this); key.setTextColor(Ui.TEXT); key.setTextSize(16); key.setHint("Paste your key"); key.setHintTextColor(Ui.MUTED); key.setBackground(Ui.round(this, Ui.SURFACE, 14, Ui.LINE)); key.setPadding(dp(16), 0, dp(16), 0); key.setSingleLine(true); key.setInputType(InputType.TYPE_CLASS_TEXT | InputType.TYPE_TEXT_VARIATION_PASSWORD); keyRow.addView(key, new LinearLayout.LayoutParams(0, dp(52), 1));
        key.addTextChangedListener(new After() { @Override void changed(String s) { if (!loading) { prefs.key(s.trim()); h.removeCallbacks(go); h.postDelayed(go, 900); } } });
        TextView get = Ui.button(this, "Get a key", Ui.RAISED, Ui.TEXT); LinearLayout.LayoutParams p = new LinearLayout.LayoutParams(WRAP, dp(52)); p.leftMargin = dp(10); keyRow.addView(get, p);
        get.setOnClickListener(new View.OnClickListener() { @Override public void onClick(View v) { try { startActivity(new Intent(Intent.ACTION_VIEW, Uri.parse(prefs.engine().equals("deepl") ? "https://www.deepl.com/pro-api" : "https://docs.cloud.google.com/translate/docs/setup"))); } catch (RuntimeException ignored) { } } });
        add(keyRow, 12);
    }

    private void updates() {
        add(Ui.heading(this, "Updates", 20, Ui.TEXT), 30);
        page.addView(new Ui.Segments(this, new String[] { "Automatic", "When I tap" }, prefs.autoUpdate() ? 0 : 1, new Ui.Pick() { @Override public void at(int i) { prefs.autoUpdate(i == 0); showUpdate(); } }), Ui.lp(FILL, dp(56), 0, dp(12)));
        updateTip = Ui.text(this, "", 15, Ui.MUTED); updateTip.setAccessibilityLiveRegion(View.ACCESSIBILITY_LIVE_REGION_POLITE); add(updateTip, 10);
        updateGo = Ui.button(this, "", Ui.RAISED, Ui.TEXT); add(updateGo, 12);
        updateGo.setOnClickListener(new View.OnClickListener() { @Override public void onClick(View v) {
            if (Updater.ready == null) { Updater.check(MainActivity.this, null); return; }
            Updater.install(MainActivity.this, true); } });
    }
    private void showUpdate() {
        updateTip.setText("Version " + Updater.version(this) + ". " + Updater.status + (Updater.ready != null && Updater.confirm == null && prefs.autoUpdate() && serviceOn(this) ? " It installs when you stop typing for a moment." : ""));
        updateGo.setText(Updater.ready != null ? "Install " + Updater.ready.version : "Check for updates");
    }

    private void sync() {
        loading = true; boolean ready = serviceOn(this); setup.setVisibility(ready ? View.GONE : View.VISIBLE); boolean on = prefs.on() && ready; knob.on(on); state.setText(on ? "TrAI is on" : "TrAI is off"); state.setTextColor(on ? Ui.TEXT : Ui.MUTED);
        stateTip.setText(on ? "Whatever you type, in any app, is translated. Tap to turn it off." : ready ? "Your typing is left as it is. Tap to turn it on." : "Finish the step above and it starts.");
        fit(fromName, Lang.find(prefs.from()).name); fit(toName, Lang.find(prefs.to()).name); pauseRow.setVisibility(prefs.auto() ? View.VISIBLE : View.GONE);
        String e = prefs.engine(); keyRow.setVisibility(e.equals("free") ? View.GONE : View.VISIBLE); if (!e.equals("free") && !key.getText().toString().trim().equals(prefs.key())) key.setText(prefs.key());
        serviceTip.setText(e.equals("free") ? "Works straight away in " + Lang.ALL.size() + " languages. It is a shared public service, so it can slow down or pause when you translate a lot." : e.equals("google") ? "Google's official service. Steadier than the free one, and needs a Google Cloud account and key." : "Often the most natural wording for European and East Asian languages. Covers fewer languages, and needs a DeepL account and key.");
        loading = false;
    }

    abstract static class After implements TextWatcher {
        abstract void changed(String s);
        @Override public void beforeTextChanged(CharSequence s, int a, int b, int c) { } @Override public void onTextChanged(CharSequence s, int a, int b, int c) { }
        @Override public void afterTextChanged(Editable e) { changed(e.toString()); }
    }

    // ---- language picker ----

    Dialog pickLanguage(final boolean mine) {
        final Dialog d = new Dialog(this); d.requestWindowFeature(Window.FEATURE_NO_TITLE); LinearLayout c = new LinearLayout(this); c.setOrientation(LinearLayout.VERTICAL); int p = dp(18); c.setPadding(p, p, p, 0);
        android.graphics.drawable.GradientDrawable bg = Ui.round(this, Ui.SURFACE, 0, 0); float r = dp(28); bg.setCornerRadii(new float[] { r, r, r, r, 0, 0, 0, 0 }); c.setBackground(bg);
        final int colour = mine ? Ui.YOU : Ui.THEY; final String current = mine ? prefs.from() : prefs.to(); c.addView(Ui.heading(this, mine ? "You write" : "They read", 24, colour));
        EditText q = new EditText(this); q.setHint("Search " + Lang.ALL.size() + " languages"); q.setHintTextColor(Ui.MUTED); q.setTextColor(Ui.TEXT); q.setTextSize(17); q.setSingleLine(true); q.setBackground(Ui.round(this, Ui.RAISED, 14, 0)); q.setPadding(dp(16), 0, dp(16), 0); c.addView(q, Ui.lp(FILL, dp(52), 0, dp(12)));
        final List<Lang> rows = new ArrayList<Lang>(); fill(rows, "", mine);
        final BaseAdapter ad = new BaseAdapter() {
            @Override public int getCount() { return rows.size(); } @Override public Object getItem(int i) { return rows.get(i); } @Override public long getItemId(int i) { return i; }
            @Override public View getView(int i, View v, ViewGroup g) {
                LinearLayout l = (LinearLayout) v; if (l == null) { l = new LinearLayout(MainActivity.this); l.setGravity(Gravity.CENTER_VERTICAL); l.setMinimumHeight(dp(54)); l.addView(Ui.text(MainActivity.this, "", 17, Ui.TEXT)); TextView n = Ui.text(MainActivity.this, "", 16, Ui.MUTED); n.setSingleLine(true); n.setEllipsize(TextUtils.TruncateAt.END); LinearLayout.LayoutParams a = new LinearLayout.LayoutParams(0, WRAP, 1); a.leftMargin = dp(12); n.setTextAlignment(View.TEXT_ALIGNMENT_VIEW_END); l.addView(n, a); }
                Lang x = rows.get(i); TextView a = (TextView) l.getChildAt(0); a.setText(x.name); a.setTextColor(x.code.equals(current) ? colour : Ui.TEXT); ((TextView) l.getChildAt(1)).setText(x.nativeName.equals(x.name) ? "" : x.nativeName); return l;
            } };
        ListView lv = new ListView(this); lv.setDivider(null); lv.setAdapter(ad); lv.setVerticalScrollBarEnabled(false); c.addView(lv, Ui.lp(FILL, 0, 1, dp(8)));
        q.addTextChangedListener(new After() { @Override void changed(String s) { fill(rows, s, mine); ad.notifyDataSetChanged(); } });
        lv.setOnItemClickListener(new AdapterView.OnItemClickListener() { @Override public void onItemClick(AdapterView<?> a, View v, int i, long id) {
            String code = rows.get(i).code; if (!code.equals("auto")) prefs.used(code); if (mine) prefs.langs(code, prefs.to()); else prefs.langs(prefs.from(), code); d.dismiss(); sync(); preview(); } });
        d.setContentView(c); Window w = d.getWindow(); w.setBackgroundDrawable(new android.graphics.drawable.ColorDrawable(0)); w.setGravity(Gravity.BOTTOM); w.setSoftInputMode(WindowManager.LayoutParams.SOFT_INPUT_ADJUST_RESIZE);
        w.setLayout(Math.min(getResources().getDisplayMetrics().widthPixels, dp(600)), (int) (getResources().getDisplayMetrics().heightPixels * .86f)); d.show(); return d;
    }
    private void fill(List<Lang> rows, String s, boolean auto) {
        rows.clear(); String q = Lang.plain(s.trim());
        if (q.isEmpty()) { if (auto) rows.add(Lang.AUTO); for (String c : prefs.recent()) { Lang l = Lang.find(c); if (l != Lang.AUTO) rows.add(l); } rows.addAll(Lang.ALL); return; }
        int first = 0; for (Lang l : Lang.ALL) { String n = Lang.plain(l.name), v = Lang.plain(l.nativeName); if (n.startsWith(q) || v.startsWith(q)) rows.add(first++, l); else if (n.contains(q) || v.contains(q) || l.code.toLowerCase(java.util.Locale.ROOT).equals(q)) rows.add(l); }
    }
}
