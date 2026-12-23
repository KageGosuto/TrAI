package com.example.chat;

import android.app.Activity; import android.os.*; import android.util.Log; import android.view.*; import android.widget.*; import java.util.*;

/** A plain chat app to try TrAI on. What is sent goes to the log. */
public class Chat extends Activity {
    @Override protected void onCreate(Bundle b) {
        super.onCreate(b); final LinearLayout l = new LinearLayout(this); l.setOrientation(LinearLayout.VERTICAL); final List<String> all = new ArrayList<String>(Arrays.asList("Hola, soy Lucía", "¿Vienes a jugar esta noche?"));
        final ArrayAdapter<String> ad = new ArrayAdapter<String>(this, android.R.layout.simple_list_item_1, all); final ListView v = new ListView(this); v.setAdapter(ad); v.setStackFromBottom(true); v.setTranscriptMode(ListView.TRANSCRIPT_MODE_ALWAYS_SCROLL); l.addView(v, new LinearLayout.LayoutParams(-1, 0, 1));
        LinearLayout r = new LinearLayout(this); final EditText e = new EditText(this); e.setHint("Message"); r.addView(e, new LinearLayout.LayoutParams(0, -2, 1)); Button s = new Button(this); s.setText("Send"); r.addView(s); l.addView(r); l.setFitsSystemWindows(true); setContentView(l); e.requestFocus();
        final Runnable send = new Runnable() { @Override public void run() { String t = e.getText().toString().trim(); if (t.isEmpty()) return; Log.i("CHAT", "SENT " + t); all.add(t); e.setText(""); ad.notifyDataSetChanged();
            new Handler().postDelayed(new Runnable() { @Override public void run() { all.add("Perfecto, nos vemos a las nueve"); ad.notifyDataSetChanged(); } }, 6000); } };
        s.setOnClickListener(new View.OnClickListener() { @Override public void onClick(View x) { send.run(); } });
        e.setOnKeyListener(new View.OnKeyListener() { @Override public boolean onKey(View x, int k, KeyEvent ev) { if (k == KeyEvent.KEYCODE_ENTER) { if (ev.getAction() == 0) send.run(); return true; } return false; } });
    }
}
