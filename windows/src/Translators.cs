using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

namespace TrAI
{
    public sealed class Language
    {
        public string Code, Name, Native, DeepL;
        public override string ToString() { return Name == Native || Native == "" ? Name : Name + "  ·  " + Native; }

        public static readonly Language Auto = new Language { Code = "auto", Name = "Detect automatically", Native = "", DeepL = "" };
        public static readonly List<Language> All = Load();

        static List<Language> Load()
        {
            using (var r = new StreamReader(typeof(Language).Assembly.GetManifestResourceStream("languages.txt"), Encoding.UTF8))
                return r.ReadToEnd().Split('\n').Select(l => l.Trim()).Where(l => l.Length > 0 && l[0] != '#')
                    .Select(l => l.Split('|')).Select(p => new Language { Code = p[0], Name = p[1], Native = p[2], DeepL = p[3] }).ToList();
        }
        public static Language Find(string code) { return All.FirstOrDefault(l => l.Code == code) ?? Auto; }
    }

    public sealed class TranslateException : Exception { public TranslateException(string m) : base(m) { } }

    public sealed class Translator
    {
        readonly HttpClient http;
        readonly JavaScriptSerializer json = new JavaScriptSerializer();
        readonly Dictionary<string, string> cache = new Dictionary<string, string>();
        readonly Dictionary<string, Heard> heard = new Dictionary<string, Heard>();
        readonly object gate = new object();

        public Translator(HttpMessageHandler handler = null)
        {
            ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
            http = handler == null ? new HttpClient() : new HttpClient(handler);
            http.Timeout = TimeSpan.FromSeconds(6);
            http.DefaultRequestHeaders.UserAgent.ParseAdd("TrAI/1.0");
        }

        public async Task<string> Translate(string text, string from, string to, string engine, string deepLKey, CancellationToken ct)
        {
            text = text.Normalize(NormalizationForm.FormC);
            string key = engine + "|" + from + "|" + to + "|" + text;
            lock (gate) { string hit; if (cache.TryGetValue(key, out hit)) return hit; }

            var sb = new StringBuilder();
            foreach (var p in Protect.Split(text))
                sb.Append(p.Translate ? await One(p.Text, from, to, engine, deepLKey, ct).ConfigureAwait(false) : p.Text);
            string result = sb.ToString().Replace("\r\n", "\n").Normalize(NormalizationForm.FormC);

            lock (gate) { if (cache.Count > 300) cache.Clear(); cache[key] = result; }
            return result;
        }

        sealed class Found { public string Language; public int Length; public void Is(string code, int length) { if (string.IsNullOrEmpty(code) || length <= Length) return; Length = length; Language = code; } }
        static string OurCode(string c) { c = c ?? ""; var hit = Language.All.FirstOrDefault(l => l.Code.Equals(c, StringComparison.OrdinalIgnoreCase)) ?? Language.All.FirstOrDefault(l => l.DeepL.Split('-')[0].Equals(c, StringComparison.OrdinalIgnoreCase)); return hit == null ? c.ToLowerInvariant() : hit.Code; }

        /// <summary>Someone else's message: works out its language and puts it in the reader's. Theirs is only a guess for when detection is down.</summary>
        public async Task<Heard> Hear(string text, string mine, string theirs, string engine, string apiKey, CancellationToken ct)
        {
            string key = "<" + engine + "|" + mine + "|" + text; lock (gate) { Heard hit; if (heard.TryGetValue(key, out hit)) return hit; }
            var found = new Found(); var sb = new StringBuilder();
            foreach (var p in Protect.Split(text.Normalize(NormalizationForm.FormC)))
            {
                if (!p.Translate) { sb.Append(p.Text); continue; }
                string t; try { t = await One(p.Text, "auto", mine, engine, apiKey, ct, found).ConfigureAwait(false); }
                catch (Exception e) when (engine == "free" && theirs != mine && theirs != "auto" && !(e is OperationCanceledException && ct.IsCancellationRequested)) { t = await MyMemory(p.Text, theirs, mine, ct).ConfigureAwait(false); }
                sb.Append(t);
            }
            var h = new Heard { Original = text, Text = sb.ToString().Trim(), From = found.Language ?? "" };
            lock (gate) { if (heard.Count > 200) heard.Clear(); heard[key] = h; }
            return h;
        }

        async Task<string> One(string text, string from, string to, string engine, string key, CancellationToken ct, Found found = null)
        {
#if FAKE    // end-to-end tests only: no network, visible result
            await Task.Delay(150, ct).ConfigureAwait(false);
            if (found != null) { bool en = text.StartsWith("EN "); found.Is(en ? "en" : "es", text.Length); return en ? text : "In English: " + text; }
            return "«" + text.ToUpperInvariant() + "» ñ";
#endif
#pragma warning disable 162
            if (from == to) return text;
            if (engine == "deepl")
            {
                if (string.IsNullOrWhiteSpace(key)) throw new TranslateException("Add your DeepL key in settings");
                if (Language.Find(to).DeepL == "") throw new TranslateException("DeepL is not set up for " + Language.Find(to).Name + ". Choose the free service");
                return await DeepL(text, from, to, key.Trim(), ct, found).ConfigureAwait(false);
            }
            if (engine == "google")
            {
                if (string.IsNullOrWhiteSpace(key)) throw new TranslateException("Add your Google Cloud key in settings");
                return await GoogleCloud(text, from, to, key.Trim(), ct, found).ConfigureAwait(false);
            }
            try { return await Google(text, from, to, ct, found).ConfigureAwait(false); }
            catch (Exception) when (!ct.IsCancellationRequested && from != "auto")
            { return await MyMemory(text, from, to, ct).ConfigureAwait(false); }
        }

        async Task<string> Google(string text, string from, string to, CancellationToken ct, Found found)
        {
            string url = "https://translate.googleapis.com/translate_a/single?client=gtx&dt=t&sl=" + from + "&tl=" + to;
            var body = new StringContent("q=" + Uri.EscapeDataString(text), Encoding.UTF8, "application/x-www-form-urlencoded");
            var root = json.DeserializeObject(await Send(new HttpRequestMessage(HttpMethod.Post, url) { Content = body }, ct).ConfigureAwait(false)) as object[];
            if (root == null || !(root[0] is object[])) throw new TranslateException("The translation service sent an unexpected answer");
            if (found != null && root.Length > 2) found.Is(OurCode(root[2] as string), text.Length);
            if (root.Length > 2 && root[2] as string == to) return text;
            return string.Concat(((object[])root[0]).OfType<object[]>().Select(r => r[0] as string));
        }

        async Task<string> GoogleCloud(string text, string from, string to, string key, CancellationToken ct, Found found)
        {
            var payload = new Dictionary<string, object> { { "q", new[] { text } }, { "target", to }, { "format", "text" } };
            if (from != "auto") payload["source"] = from;
            var req = new HttpRequestMessage(HttpMethod.Post, "https://translation.googleapis.com/language/translate/v2")
            { Content = new StringContent(json.Serialize(payload), Encoding.UTF8, "application/json") };
            req.Headers.TryAddWithoutValidation("X-goog-api-key", key);
            try
            {
                var root = (Dictionary<string, object>)json.DeserializeObject(await Send(req, ct).ConfigureAwait(false));
                var first = (Dictionary<string, object>)((IEnumerable)((Dictionary<string, object>)root["data"])["translations"]).Cast<object>().First();
                object was; if (found != null && first.TryGetValue("detectedSourceLanguage", out was)) found.Is(OurCode(was as string), text.Length);
                return (string)first["translatedText"];
            }
            catch (HttpStatusException e) when (e.Status == 400) { throw new TranslateException("Google Cloud did not accept that key or language pair"); }
            catch (HttpStatusException e) when (e.Status == 403) { throw new TranslateException("Google Cloud refused that key. Check that Cloud Translation is turned on"); }
        }

        async Task<string> MyMemory(string text, string from, string to, CancellationToken ct)
        {
            string url = "https://api.mymemory.translated.net/get?q=" + Uri.EscapeDataString(text) + "&langpair=" + Uri.EscapeDataString(Iso(from) + "|" + Iso(to));
            var root = json.DeserializeObject(await Send(new HttpRequestMessage(HttpMethod.Get, url), ct).ConfigureAwait(false)) as Dictionary<string, object>;
            object status, data;
            if (root == null || !root.TryGetValue("responseStatus", out status) || Convert.ToString(status) != "200" || !root.TryGetValue("responseData", out data))
                throw new TranslateException("The free translation service is busy. Try again shortly");
            return WebUtility.HtmlDecode((string)((Dictionary<string, object>)data)["translatedText"]);
        }

        static string Iso(string c) { return c == "iw" ? "he" : c == "no" ? "nb" : c; }

        async Task<string> DeepL(string text, string from, string to, string key, CancellationToken ct, Found found)
        {
            var hosts = key.EndsWith(":fx") ? new[] { "api-free.deepl.com", "api.deepl.com" } : new[] { "api.deepl.com", "api-free.deepl.com" };
            var payload = new Dictionary<string, object> { { "text", new[] { text } }, { "target_lang", Language.Find(to).DeepL } };
            if (from != "auto" && Language.Find(from).DeepL != "") payload["source_lang"] = Language.Find(from).DeepL.Split('-')[0];
            for (int i = 0; ; i++)
            {
                var req = new HttpRequestMessage(HttpMethod.Post, "https://" + hosts[i] + "/v2/translate")
                { Content = new StringContent(json.Serialize(payload), Encoding.UTF8, "application/json") };
                req.Headers.TryAddWithoutValidation("Authorization", "DeepL-Auth-Key " + key);
                try
                {
                    var root = (Dictionary<string, object>)json.DeserializeObject(await Send(req, ct).ConfigureAwait(false));
                    var first = (Dictionary<string, object>)((IEnumerable)root["translations"]).Cast<object>().First(); object was;
                    if (found != null && first.TryGetValue("detected_source_language", out was)) found.Is(OurCode(was as string), text.Length);
                    return (string)first["text"];
                }
                catch (HttpStatusException e) when (e.Status == 403 && i == 0) { }
                catch (HttpStatusException e) when (e.Status == 403) { throw new TranslateException("DeepL did not accept that key"); }
                catch (HttpStatusException e) when (e.Status == 456) { throw new TranslateException("Your DeepL allowance is used up"); }
            }
        }

        sealed class HttpStatusException : Exception { public int Status; public HttpStatusException(int s) : base("Translation service error " + s) { Status = s; } }

        async Task<string> Send(HttpRequestMessage req, CancellationToken ct)
        {
            using (var resp = await http.SendAsync(req, ct).ConfigureAwait(false))
            {
                if (!resp.IsSuccessStatusCode) throw new HttpStatusException((int)resp.StatusCode);
                return Encoding.UTF8.GetString(await resp.Content.ReadAsByteArrayAsync().ConfigureAwait(false));
            }
        }

        public static string Explain(Exception e)
        {
            if (e is TranslateException) return e.Message;
            if (e is HttpStatusException) return "The translation service is busy. Try again shortly";
            if (e is OperationCanceledException) return "Translation took too long";
            return "No connection to the translation service";
        }
    }
}
