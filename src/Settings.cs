using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Windows.Forms;
using Microsoft.Win32;

namespace CentroDeVentanas
{
    [Flags]
    public enum HotMods
    {
        None = 0,
        Alt = 1,
        Ctrl = 2,
        Shift = 4,
        Win = 8
    }

    public struct Hotkey
    {
        public HotMods Mods;
        public Keys Key;

        public Hotkey(HotMods mods, Keys key)
        {
            Mods = mods;
            Key = key;
        }

        public bool IsValid
        {
            get { return Mods != HotMods.None && Key != Keys.None; }
        }

        public static string FormatKey(Keys key)
        {
            if (key >= Keys.D0 && key <= Keys.D9)
                return ((int)(key - Keys.D0)).ToString(CultureInfo.InvariantCulture);
            if (key >= Keys.NumPad0 && key <= Keys.NumPad9)
                return "Num " + ((int)(key - Keys.NumPad0)).ToString(CultureInfo.InvariantCulture);
            return key.ToString();
        }

        public static bool TryParseKey(string token, out Keys key)
        {
            key = Keys.None;
            if (string.IsNullOrEmpty(token)) return false;
            token = token.Trim();
            if (token.Length == 1 && token[0] >= '0' && token[0] <= '9')
            {
                key = Keys.D0 + (token[0] - '0');
                return true;
            }
            if (token.StartsWith("num", StringComparison.OrdinalIgnoreCase))
            {
                string rest = token.Substring(3).Trim();
                int n;
                if (rest.Length == 1 && int.TryParse(rest, out n) && n >= 0 && n <= 9)
                {
                    key = Keys.NumPad0 + n;
                    return true;
                }
            }
            int parsed;
            if (int.TryParse(token, out parsed))
            {
                key = (Keys)parsed;
                return key != Keys.None;
            }
            return Enum.TryParse<Keys>(token, true, out key) && key != Keys.None;
        }

        public static bool TryParse(string text, out Hotkey hotkey)
        {
            hotkey = new Hotkey();
            if (IsEmptyText(text)) return true;
            string[] parts = text.Split('+');
            HotMods mods = HotMods.None;
            Keys key = Keys.None;
            for (int i = 0; i < parts.Length; i++)
            {
                string p = parts[i].Trim();
                if (p.Length == 0) continue;
                string low = p.ToLowerInvariant();
                if (low == "ctrl" || low == "control") mods |= HotMods.Ctrl;
                else if (low == "alt") mods |= HotMods.Alt;
                else if (low == "shift") mods |= HotMods.Shift;
                else if (low == "win" || low == "windows") mods |= HotMods.Win;
                else
                {
                    Keys k;
                    if (!TryParseKey(p, out k)) return false;
                    key = k;
                }
            }
            hotkey = new Hotkey(mods, key);
            return hotkey.IsValid || (mods == HotMods.None && key == Keys.None);
        }

        public static bool IsEmptyText(string text)
        {
            if (string.IsNullOrEmpty(text)) return true;
            string t = text.Trim();
            return t.Length == 0 || t == "(ninguno)" || t.Equals("ninguno", StringComparison.OrdinalIgnoreCase);
        }

        public override string ToString()
        {
            if (Key == Keys.None) return "(ninguno)";
            List<string> parts = new List<string>();
            if ((Mods & HotMods.Ctrl) != 0) parts.Add("Ctrl");
            if ((Mods & HotMods.Alt) != 0) parts.Add("Alt");
            if ((Mods & HotMods.Shift) != 0) parts.Add("Shift");
            if ((Mods & HotMods.Win) != 0) parts.Add("Win");
            parts.Add(FormatKey(Key));
            return string.Join("+", parts.ToArray());
        }
    }

    public class AppSettings
    {
        public int MiniWidth = 480;
        public int MiniHeight = 320;
        public int Margin = 24;
        public bool MiniCenter = true;
        public bool MiniTopMost = true;
        public bool AutoCenterNew = false;
        public bool AutoMiniNew = false;
        public bool CloseToTray = true;
        public bool StartMinimized = false;
        public bool NumpadHotkeys = true;
        public Hotkey HotkeyCenter = new Hotkey(HotMods.Ctrl | HotMods.Alt, Keys.C);
        public Hotkey HotkeyMini = new Hotkey(HotMods.Ctrl | HotMods.Alt, Keys.E);

        public static string FolderPath
        {
            get
            {
                return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "CentroDeVentanas");
            }
        }

        public static string FilePath
        {
            get { return Path.Combine(FolderPath, "settings.ini"); }
        }

        public static AppSettings Load()
        {
            AppSettings s = new AppSettings();
            try
            {
                if (!File.Exists(FilePath)) return s;
                string[] lines = File.ReadAllLines(FilePath, Encoding.UTF8);
                for (int i = 0; i < lines.Length; i++)
                {
                    string line = lines[i].Trim();
                    if (line.Length == 0 || line.StartsWith("#") || line.StartsWith("[") || line.StartsWith(";")) continue;
                    int eq = line.IndexOf('=');
                    if (eq <= 0) continue;
                    string key = line.Substring(0, eq).Trim();
                    string val = line.Substring(eq + 1).Trim();
                    s.Apply(key, val);
                }
            }
            catch
            {
                // Si el archivo está dañado, se usan los valores predeterminados.
            }
            s.Normalize();
            return s;
        }

        private void Apply(string key, string val)
        {
            switch (key.ToLowerInvariant())
            {
                case "miniwidth": MiniWidth = ParseInt(val, MiniWidth); break;
                case "miniheight": MiniHeight = ParseInt(val, MiniHeight); break;
                case "margin": Margin = ParseInt(val, Margin); break;
                case "minicenter": MiniCenter = ParseBool(val, MiniCenter); break;
                case "minitopmost": MiniTopMost = ParseBool(val, MiniTopMost); break;
                case "autocenternew": AutoCenterNew = ParseBool(val, AutoCenterNew); break;
                case "autominiNew": AutoMiniNew = ParseBool(val, AutoMiniNew); break; // "AutoMiniNew" en minúsculas
                case "closetotray": CloseToTray = ParseBool(val, CloseToTray); break;
                case "startminimized": StartMinimized = ParseBool(val, StartMinimized); break;
                case "numpadhotkeys": NumpadHotkeys = ParseBool(val, NumpadHotkeys); break;
                case "hotkeycenter":
                    Hotkey hc;
                    if (Hotkey.TryParse(val, out hc)) HotkeyCenter = hc;
                    break;
                case "hotkeymini":
                    Hotkey hm;
                    if (Hotkey.TryParse(val, out hm)) HotkeyMini = hm;
                    break;
            }
        }

        private static int ParseInt(string val, int fallback)
        {
            int n;
            return int.TryParse(val, NumberStyles.Integer, CultureInfo.InvariantCulture, out n) ? n : fallback;
        }

        private static bool ParseBool(string val, bool fallback)
        {
            if (val == "1" || val.Equals("true", StringComparison.OrdinalIgnoreCase)) return true;
            if (val == "0" || val.Equals("false", StringComparison.OrdinalIgnoreCase)) return false;
            return fallback;
        }

        public void Normalize()
        {
            MiniWidth = Math.Max(100, Math.Min(4000, MiniWidth));
            MiniHeight = Math.Max(100, Math.Min(4000, MiniHeight));
            Margin = Math.Max(0, Math.Min(500, Margin));
        }

        public void Save()
        {
            try
            {
                Directory.CreateDirectory(FolderPath);
                List<string> lines = new List<string>();
                lines.Add("# Centro de Ventanas - ajustes");
                lines.Add("MiniWidth=" + MiniWidth.ToString(CultureInfo.InvariantCulture));
                lines.Add("MiniHeight=" + MiniHeight.ToString(CultureInfo.InvariantCulture));
                lines.Add("Margin=" + Margin.ToString(CultureInfo.InvariantCulture));
                lines.Add("MiniCenter=" + (MiniCenter ? "1" : "0"));
                lines.Add("MiniTopMost=" + (MiniTopMost ? "1" : "0"));
                lines.Add("AutoCenterNew=" + (AutoCenterNew ? "1" : "0"));
                lines.Add("AutoMiniNew=" + (AutoMiniNew ? "1" : "0"));
                lines.Add("CloseToTray=" + (CloseToTray ? "1" : "0"));
                lines.Add("StartMinimized=" + (StartMinimized ? "1" : "0"));
                lines.Add("NumpadHotkeys=" + (NumpadHotkeys ? "1" : "0"));
                lines.Add("HotkeyCenter=" + HotkeyCenter.ToString());
                lines.Add("HotkeyMini=" + HotkeyMini.ToString());
                File.WriteAllLines(FilePath, lines.ToArray(), Encoding.UTF8);
            }
            catch
            {
                // No es crítico si no se puede guardar.
            }
        }

        // ----- Inicio automático con Windows -----

        private const string RunKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
        private const string RunValueName = "CentroDeVentanas";

        public static bool IsStartupEnabled()
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(RunKeyPath, false))
                {
                    if (key == null) return false;
                    object v = key.GetValue(RunValueName);
                    return v != null && v.ToString().Length > 0;
                }
            }
            catch
            {
                return false;
            }
        }

        public static bool SetStartup(bool enabled)
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(RunKeyPath, true))
                {
                    if (key == null) return false;
                    if (enabled)
                        key.SetValue(RunValueName, "\"" + Application.ExecutablePath + "\" --tray");
                    else
                        key.DeleteValue(RunValueName, false);
                }
                return true;
            }
            catch
            {
                return false;
            }
        }
    }
}
