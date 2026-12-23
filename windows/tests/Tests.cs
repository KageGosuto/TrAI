using System; using System.Collections.Generic; using System.IO; using System.Linq; using System.Security.Cryptography; using System.Net; using System.Net.Http; using System.Text; using System.Threading; using System.Threading.Tasks; using TrAI;
[assembly: System.Reflection.AssemblyVersion("1.2.0")]
static class Tests {
  static string B64(byte[] b) { return Convert.ToBase64String(b); } static string Hex(byte[] b) { return BitConverter.ToString(SHA256.Create().ComputeHash(b)).Replace("-", ""); }
  static string Manifest(RSACryptoServiceProvider k, string v, byte[] exe, string file = "TrAI.exe", string sha = null, long size = -1) {
    var p = Encoding.UTF8.GetBytes("{\"version\":\"" + v + "\",\"tag\":\"v" + v + "\",\"windows\":{\"file\":\"" + file + "\",\"sha256\":\"" + (sha ?? Hex(exe)) + "\",\"size\":" + (size < 0 ? exe.Length : size) + "}}");
    return "{\"payload\":\"" + B64(p) + "\",\"signature\":\"" + B64(k.SignData(p, CryptoConfig.MapNameToOID("SHA256"))) + "\"}"; }
  static void Updates() {
    var k = new RSACryptoServiceProvider(2048); var other = new RSACryptoServiceProvider(2048); var pub = k.ExportParameters(false); var src = new Dictionary<string, string> { { "repo", "o/r" }, { "modulus", B64(pub.Modulus) }, { "exponent", B64(pub.Exponent) } };
    string dir = Path.Combine(Path.GetTempPath(), "trai-" + Guid.NewGuid()); Directory.CreateDirectory(dir); string exe = Path.Combine(dir, "TrAI.exe"); byte[] now = { 1, 2, 3 }, next = Enumerable.Range(0, 200000).Select(i => (byte)(i * 7)).ToArray();
    const string bad = "The update could not be verified, so it was not installed", later = "Could not check for updates. TrAI will try again later";
    string launched = null; var urls = new List<string>();
    Func<string, byte[], Updater> make = (man, body) => { File.WriteAllBytes(exe, now); if (File.Exists(exe + ".old")) File.Delete(exe + ".old"); urls.Clear(); launched = null;
      var u = new Updater(exe, src, new Fake { F = (r, b) => { urls.Add(r.RequestUri.ToString()); var x = r.RequestUri.ToString().EndsWith("update.json") ? (man == null ? null : Encoding.UTF8.GetBytes(man)) : body; return x == null ? R(404, "") : new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(x) }; } }); u.Start = (f, args) => launched = args; return u; };
    Action<string, Updater, string> refuse = (w, u, why) => { Eq(u.Check().Result, false, w); Eq(u.Status, why, w + " says why"); Eq(u.Install(true), false, w + " never installs"); Eq(File.ReadAllBytes(exe).SequenceEqual(now), true, w + " leaves the app alone"); };
    var g = make(Manifest(k, "1.3.0", next), next); Eq(g.Check().Result, true, "newer is fetched"); Eq(string.Join(" ", urls), "https://github.com/o/r/releases/latest/download/update.json https://github.com/o/r/releases/download/v1.3.0/TrAI.exe", "release addresses");
    Eq(g.Install(false), true, "installs"); Eq(File.ReadAllBytes(exe).SequenceEqual(next), true, "new app in place"); Eq(File.ReadAllBytes(exe + ".old").SequenceEqual(now), true, "old one kept until the new one runs"); Eq(launched, "--updated --tray", "restarts quietly");
    refuse("same version", make(Manifest(k, "1.2.0", next), next), "Up to date"); refuse("older version", make(Manifest(k, "1.1.9", next), next), "Up to date");
    refuse("someone else's key", make(Manifest(other, "1.3.0", next), next), bad); refuse("changed file", make(Manifest(k, "1.3.0", next), next.Reverse().ToArray()), bad); refuse("cut short", make(Manifest(k, "1.3.0", next), next.Take(1000).ToArray()), bad); refuse("longer than promised", make(Manifest(k, "1.3.0", next), next.Concat(now).ToArray()), later);
    refuse("folder in the name", make(Manifest(k, "1.3.0", next, "../x.exe"), next), bad); refuse("absurd size", make(Manifest(k, "1.3.0", next, size: 1L << 40), next), bad); refuse("not json", make("<html>", next), bad); refuse("no release yet", make(null, next), later); refuse("file missing", make(Manifest(k, "1.3.0", next), null), later);
    string m = Manifest(k, "1.3.0", next); var fake = Manifest(other, "9.0.0", next); refuse("payload swapped", make(fake.Substring(0, fake.IndexOf("\",\"signature")) + m.Substring(m.IndexOf("\",\"signature")), next), bad);
    var roll = make(m, next); roll.Start = (f, args) => { throw new Exception("blocked"); }; Eq(roll.Check().Result, true, "fetched before failing"); Eq(roll.Install(true), false, "start fails"); Eq(File.ReadAllBytes(exe).SequenceEqual(now), true, "previous version is put back"); Eq(File.Exists(exe + ".old"), false, "nothing left behind");
    var real = new Updater(exe); Eq(real.Status, "Not checked yet", "built-in key loads"); Directory.Delete(dir, true); }
  static int bad, n; static void Eq(object a, object b, string w) { n++; if (!Equals(a, b)) { bad++; Console.WriteLine("FAIL " + w + ": got <" + a + "> want <" + b + ">"); } }
  // A plain text box, to prove edits leave exactly what we expect.
  static string Do(string box, Edit? e) { if (e == null) return box; var s = TextUnits.Starts(box); int k = s.Count - e.Value.Backspaces; return box.Substring(0, k >= s.Count ? box.Length : s[k]) + e.Value.Text; }
  class Fake : HttpMessageHandler { public Func<HttpRequestMessage, string, HttpResponseMessage> F; protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage r, CancellationToken c) { return F(r, r.Content == null ? "" : await r.Content.ReadAsStringAsync()); } }
  static HttpResponseMessage R(int s, string b) { return new HttpResponseMessage((HttpStatusCode)s) { Content = new StringContent(b, Encoding.UTF8) }; }
  static string T(Translator t, string x, string f, string to, string e = "free", string k = "") { try { return t.Translate(x, f, to, e, k, CancellationToken.None).Result; } catch (AggregateException ex) { return "ERR " + Translator.Explain(ex.InnerException); } }
  static int Main(string[] a) {
    var m = new Message(); string box = "";
    foreach (char c in "hello") { m.Type(c.ToString()); box += c; }
    box = Do(box, m.Apply("hola")); Eq(box, "hola", "first swap"); Eq(m.HasUntranslated, false, "nothing left");
    foreach (char c in " friend") { m.Type(c.ToString()); box += c; } Eq(box, m.Box, "box tracks"); Eq(m.Source, "hello friend", "source grows");
    box = Do(box, m.Apply("hola amigo")); Eq(box, "hola amigo", "second swap keeps prefix");
    box = Do(box, m.Backspace()); Eq(box, "hello friend", "backspace restores"); Eq(m.JustReverted, true, "no instant re-swap");
    Eq(m.Backspace(), null, "then deletes"); Eq(m.Source, "hello frien", "one letter gone"); Eq(m.JustReverted, false, "edits re-arm");
    m.Clear(); m.Type("hi 👨‍👩‍👧"); m.Backspace(); Eq(m.Source, "hi ", "family emoji is one"); m.Type("🇪🇸"); m.Backspace(); Eq(m.Source, "hi ", "flag is one");
    foreach (var p in new[] { "สวัสดี|नमस्ते दोस्त", "नमस्ते|नमस्कार", "你好|你们好", "مرحبا|مرحبا يا صديقي", "👍🏽 ok|👍🏿 ok", "a|", "éa|éb", "e\u0301|e", "|x" }) { var q = p.Split('|'); var z = new Message(); z.Type("s"); z.Apply(q[0]); string bx = q[0]; bx = Do(bx, z.Apply(q[1])); Eq(bx, q[1], "script swap " + p); }
    Eq(Engine.Compose("´", "e"), "é", "dead key"); Eq(Engine.Compose("~", "n"), "ñ", "tilde"); Eq(Engine.Compose("^", " "), "^", "bare accent"); Eq(Engine.Compose("´", "x"), "´x", "no such letter");
    Func<string, string> sp = s => string.Join("|", Protect.Split(s).Select(p => (p.Translate ? "T:" : "") + p.Text));
    Eq(sp("hey @bob.k look https://a.b/c?d=1 now"), "T:hey| |@bob.k| |T:look| |https://a.b/c?d=1| |T:now", "split tokens"); Eq(sp("nice :fire: 10:30"), "T:nice| |:fire:|" + " 10:30", "emoji and time"); Eq(sp("hi  \n"), "T:hi|  \n", "keeps trailing space"); Eq(sp("a@b.com"), "T:a@b.com", "mail stays whole");
    int calls = 0; string seen = "";
    var f = new Fake { F = (r, b) => { calls++; seen = r.RequestUri + " " + b; return R(200, "[[[\"hola \",\"x\"],[\"tú\",\"y\"]],null,\"en\"]"); } }; var t = new Translator(f);
    Eq(T(t, "hello you", "en", "es"), "hola tú", "google joins"); T(t, "hello you", "en", "es"); Eq(calls, 1, "cached"); Eq(T(t, "x", "es", "es"), "x", "same language"); Eq(T(t, "a&b=c", "en", "es"), "hola tú", "amp"); Eq(seen.EndsWith("q=a%26b%3Dc"), true, "escaped");
    f.F = (r, b) => R(200, "[[[\"zz\",\"x\"]],null,\"es\"]"); Eq(T(t, "ya hablo", "auto", "es"), "ya hablo", "already target");
    f.F = (r, b) => r.RequestUri.Host.Contains("mymemory") ? R(200, "{\"responseData\":{\"translatedText\":\"l&#39;ami\"},\"responseStatus\":200}") : R(429, "x"); Eq(T(t, "friend", "en", "fr"), "l'ami", "falls back"); Eq(T(t, "friend", "auto", "fr"), "ERR The translation service is busy. Try again shortly", "busy");
    f.F = (r, b) => R(200, "<html>sorry</html>"); Eq(T(t, "q1", "auto", "fr").StartsWith("ERR"), true, "html answer is an error, not text");
    f.F = (r, b) => { seen = r.RequestUri.Host + r.Headers.GetValues("Authorization").First() + b; return R(200, "{\"translations\":[{\"text\":\"Hallo\"}]}"); }; Eq(T(t, "hello", "en", "de", "deepl", "k:fx"), "Hallo", "deepl"); Eq(seen, "api-free.deepl.comDeepL-Auth-Key k:fx{\"text\":[\"hello\"],\"target_lang\":\"DE\",\"source_lang\":\"EN\"}", "deepl request");
    f.F = (r, b) => R(403, ""); Eq(T(t, "h", "en", "de", "deepl", "k"), "ERR DeepL did not accept that key", "deepl bad key"); Eq(T(t, "h", "en", "zu", "deepl", "k").Contains("Zulu"), true, "deepl unsupported"); Eq(T(t, "h", "en", "de", "deepl"), "ERR Add your DeepL key in settings", "no key");
    f.F = (r, b) => { seen = r.RequestUri + r.Headers.GetValues("X-goog-api-key").First() + b; return R(200, "{\"data\":{\"translations\":[{\"translatedText\":\"Hej\"}]}}"); }; Eq(T(t, "hello", "auto", "sv", "google", "gk"), "Hej", "cloud"); Eq(seen, "https://translation.googleapis.com/language/translate/v2gk{\"q\":[\"hello\"],\"target\":\"sv\",\"format\":\"text\"}", "cloud request");
    Eq(Language.All.Count, 209, "languages"); Eq(Language.All.Select(l => l.Code).Distinct().Count(), 209, "unique codes");
    Updates();
    Console.WriteLine((n - bad) + "/" + n + " passed"); return bad == 0 ? 0 : 1; } }
