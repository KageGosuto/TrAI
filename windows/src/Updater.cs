using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

namespace TrAI
{
    public sealed class Release { public Version Version; public string Tag, File, Sha256; public long Size; }

    /// <summary>
    /// Fetches the newest release and puts it in place of this exe. A release counts only if its description is signed
    /// with our key and the download matches the checksum in it, so a hijacked host cannot push a program to anyone.
    /// </summary>
    public sealed class Updater
    {
        const long Largest = 50L << 20;
        readonly HttpClient http;
        public Action<string, string> Start = (file, args) => Process.Start(new ProcessStartInfo(file, args) { UseShellExecute = false });
        readonly Dictionary<string, string> source; readonly string exe; readonly SemaphoreSlim one = new SemaphoreSlim(1);
        public string Status = "Not checked yet"; public Release Ready; string readyFile; public event Action Changed;

        public static Version Current { get { var v = typeof(Updater).Assembly.GetName().Version; return new Version(v.Major, v.Minor, v.Build); } }

        public Updater(string exePath) : this(exePath, Load(), new HttpClientHandler()) { }
        public Updater(string exePath, Dictionary<string, string> source, HttpMessageHandler web) { exe = exePath; this.source = source; http = new HttpClient(web) { Timeout = TimeSpan.FromSeconds(90) }; http.DefaultRequestHeaders.UserAgent.ParseAdd("TrAI/" + Current); }

        static Dictionary<string, string> Load()
        {
            using (var r = new StreamReader(typeof(Updater).Assembly.GetManifestResourceStream("update.txt")))
                return r.ReadToEnd().Split('\n').Select(l => l.Trim()).Where(l => l.Length > 0 && l[0] != '#').Select(l => l.Split(new[] { '=' }, 2)).ToDictionary(p => p[0], p => p[1]);
        }

        static string Folder { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "TrAI", "update"); } }

        async Task Fetch(string url, Stream to, long limit)
        {
#if FAKE    // end-to-end tests only: releases come from a folder
            string local = Path.Combine("C:\\releases", url.Substring(url.LastIndexOf('/') + 1));
            using (var f = File.OpenRead(local)) await f.CopyToAsync(to); return;
#endif
#pragma warning disable 162
            using (var resp = await http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead).ConfigureAwait(false))
            {
                resp.EnsureSuccessStatusCode();
                using (var s = await resp.Content.ReadAsStreamAsync().ConfigureAwait(false))
                {
                    var buf = new byte[65536]; int n; long total = 0;
                    while ((n = await s.ReadAsync(buf, 0, buf.Length).ConfigureAwait(false)) > 0) { if ((total += n) > limit) throw new InvalidDataException("too large"); to.Write(buf, 0, n); }
                }
            }
        }

        /// <summary>Returns null unless the text carries our signature.</summary>
        public static Release Read(string text, Dictionary<string, string> source)
        {
            try
            {
                var json = new JavaScriptSerializer(); var outer = json.Deserialize<Dictionary<string, string>>(text);
                byte[] payload = Convert.FromBase64String(outer["payload"]), sig = Convert.FromBase64String(outer["signature"]);
                using (var rsa = new RSACryptoServiceProvider())
                {
                    rsa.PersistKeyInCsp = false;
                    rsa.ImportParameters(new RSAParameters { Modulus = Convert.FromBase64String(source["modulus"]), Exponent = Convert.FromBase64String(source["exponent"]) });
                    if (!rsa.VerifyData(payload, CryptoConfig.MapNameToOID("SHA256"), sig)) return null;
                }
                var o = (Dictionary<string, object>)json.DeserializeObject(Encoding.UTF8.GetString(payload)); var w = (Dictionary<string, object>)o["windows"];
                string file = (string)w["file"], tag = (string)o["tag"];
                if (file.IndexOfAny(new[] { '/', '\\', ':' }) >= 0 || tag.IndexOf('/') >= 0) return null;
                return new Release { Version = new Version((string)o["version"]), Tag = tag, File = file, Sha256 = ((string)w["sha256"]).ToLowerInvariant(), Size = Convert.ToInt64(w["size"]) };
            }
            catch (Exception) { return null; }
        }

        void Say(string s) { Status = s; if (Changed != null) Changed(); }

        /// <summary>Looks for a newer release and downloads it. True when one is ready to install.</summary>
        public async Task<bool> Check()
        {
            await one.WaitAsync();
            try
            {
                if (Ready != null && File.Exists(readyFile)) return true;
                Say("Checking");
                string baseUrl = "https://github.com/" + source["repo"] + "/releases/"; var m = new MemoryStream();
                await Fetch(baseUrl + "latest/download/update.json", m, 65536);
                var r = Read(Encoding.UTF8.GetString(m.ToArray()), source);
                if (r == null) { Say("The update could not be verified, so it was not installed"); return false; }
                if (r.Version <= Current) { Say("Up to date"); return false; }
                if (r.Size <= 0 || r.Size > Largest) { Say("The update could not be verified, so it was not installed"); return false; }
                Say("Downloading " + r.Version);
                Directory.CreateDirectory(Folder); string part = Path.Combine(Folder, "TrAI-" + r.Version + ".part");
                using (var f = File.Create(part)) await Fetch(baseUrl + "download/" + r.Tag + "/" + r.File, f, r.Size);
                if (new FileInfo(part).Length != r.Size || Hash(part) != r.Sha256) { File.Delete(part); Say("The update could not be verified, so it was not installed"); return false; }
                Ready = r; readyFile = part; Say("Version " + r.Version + " is ready"); return true;
            }
            catch (Exception) { Say("Could not check for updates. TrAI will try again later"); return false; }
            finally { one.Release(); }
        }

        static string Hash(string file) { using (var s = SHA256.Create()) using (var f = File.OpenRead(file)) return BitConverter.ToString(s.ComputeHash(f)).Replace("-", "").ToLowerInvariant(); }

        /// <summary>Swaps the exe and starts the new one. True means this copy should close now.</summary>
        public bool Install(bool showWindow)
        {
            if (Ready == null) return false;
            string old = exe + ".old"; bool moved = false;
            try
            {
                if (Hash(readyFile) != Ready.Sha256) { Ready = null; Say("The update could not be verified, so it was not installed"); return false; }
                if (File.Exists(old)) File.Delete(old);
                File.Move(exe, old); moved = true;           // Windows lets a running program be renamed, not overwritten
                File.Copy(readyFile, exe);
                Start(exe, "--updated" + (showWindow ? "" : " --tray"));
                return true;
            }
            catch (Exception)
            {
                try { if (moved) { if (File.Exists(exe)) File.Delete(exe); File.Move(old, exe); } } catch (Exception) { }
                Say("TrAI cannot replace itself in this folder. Move TrAI.exe to your Desktop or Documents"); return false;
            }
        }

        /// <summary>After an update: remove the previous version and the download.</summary>
        public void CleanUp()
        {
            Task.Run(async () =>
            {
                for (int i = 0; i < 10; i++)
                    try { File.Delete(exe + ".old"); if (Directory.Exists(Folder)) foreach (var f in Directory.GetFiles(Folder, "TrAI-*.part")) File.Delete(f); return; }
                    catch (Exception) { await Task.Delay(1000); }
            });
        }

        [StructLayout(LayoutKind.Sequential)] struct LASTINPUT { public uint size, time; }
        [DllImport("user32.dll")] static extern bool GetLastInputInfo(ref LASTINPUT i);
        public static double IdleSeconds { get { var i = new LASTINPUT { size = 8 }; return GetLastInputInfo(ref i) ? unchecked((uint)Environment.TickCount - i.time) / 1000.0 : 0; } }
    }
}
