using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Web.Script.Serialization;
using Microsoft.Win32;

namespace TrAI
{
    public sealed class Settings
    {
        public bool Enabled { get; set; } = true;
        public string From { get; set; } = "en";
        public string To { get; set; } = "es";
        public bool AutoUpdate { get; set; } = true;
        public bool ReadTheirs { get; set; } = true;
        /// <summary>The language the person reads. When theirs is detected as they type, go by Windows.</summary>
        [ScriptIgnore] public string Mine
        {
            get
            {
                if (From != "auto") return From;
                var c = System.Globalization.CultureInfo.CurrentUICulture; string two = c.TwoLetterISOLanguageName; two = two == "he" ? "iw" : two == "nb" || two == "nn" ? "no" : two == "zh" ? (c.Name.Contains("TW") || c.Name.Contains("HK") || c.Name.Contains("Hant") ? "zh-TW" : "zh-CN") : two;
                return Language.Find(two) == Language.Auto ? "en" : two;
            }
        }
        public bool AsIType { get; set; } = true;
        public int PauseMs { get; set; } = 900;
        public string Engine { get; set; } = "free";
        public string DeepLKeyProtected { get; set; } = "";
        public string GoogleKeyProtected { get; set; } = "";
        public List<string> Recent { get; set; } = new List<string>();

        /// <summary>Apps where the text box is always one chat message, so it is safe to re-read the whole box.</summary>
        static readonly HashSet<string> ChatApps = new HashSet<string> { "discord", "discordptb", "discordcanary", "whatsapp", "whatsapp.root", "telegram", "slack", "ms-teams", "teams", "signal", "messenger", "line", "viber", "element", "steamwebhelper" };
        /// <summary>Command windows run whatever is in them, and Windows search looks for exact names, so translating there would only do harm.</summary>
        static readonly HashSet<string> Commands = new HashSet<string> { "windowsterminal", "cmd", "conhost", "openconsole", "powershell", "pwsh", "powershell_ise", "wt", "mintty", "putty", "alacritty", "wezterm-gui", "lockapp", "logonui", "consent", "searchhost", "searchapp", "startmenuexperiencehost" };
        public static bool IsChat(string exe) { return ChatApps.Contains(exe); }
        public bool IsOn(string exe) { return Enabled && exe != "" && !Commands.Contains(exe); }

        public void Use(string code) { Recent.Remove(code); Recent.Insert(0, code); if (Recent.Count > 5) Recent.RemoveRange(5, Recent.Count - 5); }

        [ScriptIgnore]      // or the plain key would be saved next to the encrypted one
        public string Key
        {
            get { return Unprotect(Engine == "google" ? GoogleKeyProtected : DeepLKeyProtected); }
            set { if (Engine == "google") GoogleKeyProtected = Protect(value); else DeepLKeyProtected = Protect(value); }
        }
        // Keys are encrypted for this Windows account before they touch the disk.
        static string Protect(string v) { return string.IsNullOrEmpty(v) ? "" : Convert.ToBase64String(ProtectedData.Protect(Encoding.UTF8.GetBytes(v), null, DataProtectionScope.CurrentUser)); }
        static string Unprotect(string v)
        {
            if (string.IsNullOrEmpty(v)) return "";
            try { return Encoding.UTF8.GetString(ProtectedData.Unprotect(Convert.FromBase64String(v), null, DataProtectionScope.CurrentUser)); } catch { return ""; }
        }

        static string PathOf { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "TrAI", "settings.json"); } }

        public static Settings Load()
        {
            Settings s = null;
            string text = ""; try { if (File.Exists(PathOf)) s = new JavaScriptSerializer().Deserialize<Settings>(text = File.ReadAllText(PathOf)); } catch { }
            s = s ?? new Settings();
            if (System.Text.RegularExpressions.Regex.IsMatch(text, "\"Key\":\"[^\"]")) s.Save();     // versions up to 1.2 saved the key unencrypted: write the file again without it
            return s;
        }
        public void Save()
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(PathOf));
                string tmp = PathOf + ".tmp";
                File.WriteAllText(tmp, new JavaScriptSerializer().Serialize(this));
                if (File.Exists(PathOf)) File.Replace(tmp, PathOf, null); else File.Move(tmp, PathOf);
            }
            catch (IOException) { } catch (UnauthorizedAccessException) { }
        }

        const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        public static bool StartsWithWindows
        {
            get { using (var k = Registry.CurrentUser.OpenSubKey(RunKey)) return k != null && k.GetValue("TrAI") != null; }
            set
            {
                using (var k = Registry.CurrentUser.CreateSubKey(RunKey))
                    if (value) k.SetValue("TrAI", "\"" + System.Windows.Forms.Application.ExecutablePath + "\" --tray"); else k.DeleteValue("TrAI", false);
            }
        }
    }
}
