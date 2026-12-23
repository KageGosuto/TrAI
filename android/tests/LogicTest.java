package app.trai.translator;
public class LogicTest {
    static int n, bad; static void eq(Object a, Object b, String w) { n++; if (!String.valueOf(a).equals(String.valueOf(b))) { bad++; System.out.println("FAIL " + w + ": got <" + a + "> want <" + b + ">"); } }
    static String sp(String s) { StringBuilder b = new StringBuilder(); for (Protect.Piece p : Protect.split(s)) b.append(b.length() > 0 ? "|" : "").append(p.translate ? "T:" : "").append(p.text); return b.toString(); }
    public static void main(String[] a) {
        Msg m = new Msg(); eq(m.onText("hello"), "EDITED", "type"); m.applied("hola"); eq(m.onText("hola"), "NONE", "own echo"); eq(m.showsTranslation(), true, "shows");
        eq(m.onText("hola friend"), "EDITED", "more"); eq(m.source, "hello friend", "source grows"); m.applied("hola amigo"); eq(m.onText("hola amig"), "RESTORE", "backspace"); m.undone(); eq(m.box, "hello friend", "words back"); eq(m.justRestored(), true, "not re-swapped");
        eq(m.onText("hello frien"), "EDITED", "edit"); eq(m.justRestored(), false, "re-armed"); m.applied("hola amigo"); eq(m.onText("hola xx amigo"), "EDITED", "middle"); eq(m.mixed, true, "two languages"); eq(m.onText(""), "CLEARED", "sent"); eq(m.mixed, false, "fresh"); eq(m.source, "", "empty");
        m.onText("hi @bo"); eq(m.busyWithToken(), true, "picker open"); m.onText("hi @bob "); eq(m.busyWithToken(), false, "picker done"); m.onText("/me x"); eq(m.busyWithToken(), true, "command"); m.onText("hi :)"); eq(m.busyWithToken(), false, "smile"); m.onText("hi :fir"); eq(m.busyWithToken(), true, "emoji picker"); m.onText("hi :fire:"); eq(m.busyWithToken(), false, "emoji done");
        eq(sp("hey @bob.k look https://a.b/c?d=1 now"), "T:hey| |@bob.k| |T:look| |https://a.b/c?d=1| |T:now", "tokens"); eq(sp("hi  \n"), "T:hi|  \n", "space"); eq(sp("a@b.com"), "T:a@b.com", "mail");
        System.out.println((n - bad) + "/" + n + " passed"); System.exit(bad);
    } }
