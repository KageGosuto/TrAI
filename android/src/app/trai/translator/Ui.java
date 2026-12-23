package app.trai.translator;

import android.animation.ValueAnimator;
import android.content.Context;
import android.content.res.ColorStateList;
import android.graphics.Canvas;
import android.graphics.Paint;
import android.graphics.Path;
import android.graphics.Typeface;
import android.graphics.drawable.Drawable;
import android.graphics.drawable.GradientDrawable;
import android.graphics.drawable.RippleDrawable;
import android.util.TypedValue;
import android.view.Gravity;
import android.view.View;
import android.view.accessibility.AccessibilityNodeInfo;
import android.widget.ImageView;
import android.widget.LinearLayout;
import android.widget.TextView;

/** Same palette as the Windows app: apricot is always your words, ice blue is always what they read. */
final class Ui {
    static final int BASE = 0xFF12262E, SURFACE = 0xFF1A343E, RAISED = 0xFF244652, LINE = 0xFF36606F, TEXT = 0xFFF0F7F7, MUTED = 0xFFA3BDC4, YOU = 0xFFFFB27D, THEY = 0xFF9ADFFF, INK = 0xFF0D1C22, BAD = 0xFFFF9B9B;
    private static Typeface display;

    static int dp(Context c, float v) { return Math.round(v * c.getResources().getDisplayMetrics().density); }
    static Typeface display(Context c) { if (display == null) display = Typeface.createFromAsset(c.getAssets(), "display.ttf"); return display; }

    static GradientDrawable round(Context c, int fill, float rad, int border) { GradientDrawable g = new GradientDrawable(); g.setColor(fill); g.setCornerRadius(dp(c, rad)); if (border != 0) g.setStroke(dp(c, 1), border); return g; }
    static Drawable press(Context c, Drawable d, float rad) { return new RippleDrawable(ColorStateList.valueOf(0x33FFFFFF), d, round(c, 0xFFFFFFFF, rad, 0)); }
    static GradientDrawable speech(Context c, int fill, boolean mine) {
        GradientDrawable g = new GradientDrawable(); g.setColor(fill); float r = dp(c, 22), s = dp(c, 5);
        g.setCornerRadii(new float[] { r, r, r, r, mine ? r : s, mine ? r : s, mine ? s : r, mine ? s : r }); return g;
    }
    static TextView text(Context c, String s, float sp, int colour) { TextView t = new TextView(c); t.setText(s); t.setTextSize(TypedValue.COMPLEX_UNIT_SP, sp); t.setTextColor(colour); t.setLineSpacing(0, 1.12f); return t; }
    static TextView heading(Context c, String s, float sp, int colour) { TextView t = text(c, s, sp, colour); t.setTypeface(display(c)); return t; }
    static TextView button(Context c, String s, int fill, int colour) {
        TextView t = text(c, s, 15, colour); t.setTypeface(Typeface.create("sans-serif-medium", Typeface.NORMAL)); t.setGravity(Gravity.CENTER); t.setMinHeight(dp(c, 48)); t.setPadding(dp(c, 18), dp(c, 8), dp(c, 18), dp(c, 8));
        t.setBackground(press(c, round(c, fill, 14, 0), 14)); t.setClickable(true); t.setFocusable(true);
        t.setAccessibilityDelegate(new View.AccessibilityDelegate() { @Override public void onInitializeAccessibilityNodeInfo(View v, AccessibilityNodeInfo i) { super.onInitializeAccessibilityNodeInfo(v, i); i.setClassName("android.widget.Button"); } });
        return t;
    }
    static LinearLayout.LayoutParams lp(int w, int h, float weight, int top) { LinearLayout.LayoutParams p = new LinearLayout.LayoutParams(w, h, weight); p.topMargin = top; return p; }

    /** The round power button. The row around it takes the tap and carries the words. */
    static final class Power extends View {
        private final Paint p = new Paint(Paint.ANTI_ALIAS_FLAG); private float at; private boolean on; private ValueAnimator anim;
        Power(Context c) { super(c); setImportantForAccessibility(IMPORTANT_FOR_ACCESSIBILITY_NO); }
        void on(boolean v) {
            if (v == on) return; on = v; if (anim != null) anim.cancel(); if (!isAttachedToWindow() || !ValueAnimator.areAnimatorsEnabled()) { at = v ? 1 : 0; invalidate(); return; }
            anim = ValueAnimator.ofFloat(at, v ? 1 : 0); anim.setDuration(200); anim.addUpdateListener(new ValueAnimator.AnimatorUpdateListener() { @Override public void onAnimationUpdate(ValueAnimator a) { at = (Float) a.getAnimatedValue(); invalidate(); } }); anim.start();
        }
        @Override protected void onDraw(Canvas c) {
            float d = Math.min(getWidth(), getHeight()), x = getWidth() / 2f, y = getHeight() / 2f, k = d * .25f; p.setStyle(Paint.Style.FILL); p.setColor(mix(RAISED, THEY, at)); c.drawCircle(x, y, d / 2, p);
            p.setStyle(Paint.Style.STROKE); p.setStrokeCap(Paint.Cap.ROUND); p.setStrokeWidth(d * .062f); p.setColor(mix(MUTED, INK, at)); y += d * .02f; c.drawArc(x - k, y - k, x + k, y + k, -52, 284, false, p); c.drawLine(x, y - k * 1.3f, x, y - k * .15f, p);
        }
    }
    static int mix(int a, int b, float t) { int r = 0xFF; for (int s = 16; s >= 0; s -= 8) { int x = (a >> s) & 255, y = (b >> s) & 255; r = (r << 8) | Math.round(x + (y - x) * t); } return r; }

    /** The few line icons the app needs. */
    static final class Glyph extends View {
        private final String name; private final Paint p = new Paint(Paint.ANTI_ALIAS_FLAG);
        Glyph(Context c, String name, int colour) { super(c); this.name = name; p.setColor(colour); p.setStyle(Paint.Style.STROKE); p.setStrokeWidth(dp(c, 2)); p.setStrokeCap(Paint.Cap.ROUND); p.setStrokeJoin(Paint.Join.ROUND); setImportantForAccessibility(IMPORTANT_FOR_ACCESSIBILITY_NO); }
        @Override protected void onDraw(Canvas c) {
            float u = dp(getContext(), 1), x = getWidth() / 2f, y = getHeight() / 2f; Path a = new Path();
            if (name.equals("down")) { a.moveTo(x - 6 * u, y - 2 * u); a.lineTo(x, y + 4 * u); a.lineTo(x + 6 * u, y - 2 * u); }
            else { // swap, up and down because the languages are stacked
                a.moveTo(x - 5 * u, y + 9 * u); a.lineTo(x - 5 * u, y - 9 * u); a.moveTo(x - 9.5f * u, y - 4.5f * u); a.lineTo(x - 5 * u, y - 9 * u); a.lineTo(x - .5f * u, y - 4.5f * u);
                a.moveTo(x + 5 * u, y - 9 * u); a.lineTo(x + 5 * u, y + 9 * u); a.moveTo(x + .5f * u, y + 4.5f * u); a.lineTo(x + 5 * u, y + 9 * u); a.lineTo(x + 9.5f * u, y + 4.5f * u);
            }
            c.drawPath(a, p);
        }
    }

    interface Pick { void at(int i); }
    static final class Segments extends LinearLayout {
        private final TextView[] t; private final int fill;
        Segments(Context c, String[] items, int index, final Pick pick) {
            super(c); fill = LINE; setBackground(round(c, SURFACE, 14, 0)); int m = dp(c, 4); setPadding(m, m, m, m); t = new TextView[items.length];
            for (int i = 0; i < items.length; i++) {
                final int n = i; t[i] = button(c, items[i], SURFACE, MUTED); t[i].setTextSize(14); t[i].setPadding(m, m, m, m); addView(t[i], new LayoutParams(0, LayoutParams.MATCH_PARENT, 1));
                t[i].setOnClickListener(new OnClickListener() { @Override public void onClick(View v) { select(n); pick.at(n); } });
            }
            select(index);
        }
        void select(int n) { for (int i = 0; i < t.length; i++) { t[i].setSelected(i == n); t[i].setTextColor(i == n ? TEXT : MUTED); t[i].setBackground(press(getContext(), round(getContext(), i == n ? fill : SURFACE, 11, 0), 11)); } }
    }
}
