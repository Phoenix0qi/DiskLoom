using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security;
using Microsoft.Win32;

namespace DirectoryAtlas
{
    // 少量界面偏好保存在 HKCU\Software\DirectoryAtlas，便携程序目录保持只读也能使用。
    internal static class Settings
    {
        const string KeyPath = @"Software\DirectoryAtlas";

#if ATLAS_TEST
        // 运行离屏回归时，不读取或写入本机用户偏好与最近记录。
        static readonly Dictionary<string, string> prefs = new Dictionary<string, string> { {"Mica", "0"}, {"Theme","Light"} };
        public static string Get(string name, string fallback = null) { string value; return prefs.TryGetValue(name,out value) && value!=null ? value : fallback; }
        public static void Set(string name, string value) { prefs[name] = value; }
#else
        public static string Get(string name, string fallback = null)
        {
            try
            {
                using (var key = Registry.CurrentUser.OpenSubKey(KeyPath))
                {
                    var value = key == null ? null : key.GetValue(name) as string;
                    return value ?? fallback;
                }
            }
            catch (UnauthorizedAccessException) { } catch (SecurityException) { } catch (IOException) { }
            return fallback;
        }

        public static void Set(string name, string value)
        {
            try
            {
                using (var key = Registry.CurrentUser.CreateSubKey(KeyPath))
                {
                    if (key == null) return;
                    if (value == null) key.DeleteValue(name, false);
                    else key.SetValue(name, value, RegistryValueKind.String);
                }
            }
            catch (UnauthorizedAccessException) { } catch (SecurityException) { } catch (IOException) { }
        }

#endif
        public static double Number(string name, double fallback)
        {
            double value;
            return Double.TryParse(Get(name), NumberStyles.Float, CultureInfo.InvariantCulture, out value) && !Double.IsNaN(value) && !Double.IsInfinity(value) ? value : fallback;
        }

        public static void SetNumber(string name, double value)
        {
            Set(name, value.ToString("0.##", CultureInfo.InvariantCulture));
        }

        public static bool Flag(string name, bool fallback)
        {
            var value = Get(name);
            return value == "1" ? true : value == "0" ? false : fallback;
        }

        public static void SetFlag(string name, bool value) { Set(name, value ? "1" : "0"); }

        public static List<string> Recent()
        {
            if(!Flag("RememberRecent",true))return new List<string>();
            var raw = Get("Recent", "");
            return raw.Split(new[] { '|' }, StringSplitOptions.RemoveEmptyEntries).ToList();
        }

        public static void AddRecent(string path)
        {
            if (!Flag("RememberRecent",true) || String.IsNullOrEmpty(path)) return;
            var list = Recent();
            list.RemoveAll(p => String.Equals(p, path, StringComparison.OrdinalIgnoreCase));
            list.Insert(0, path);
            Set("Recent", String.Join("|", list.Take(12)));
        }

        public static void RemoveRecent(string path)
        {
            var list = Recent();
            list.RemoveAll(p => String.Equals(p, path, StringComparison.OrdinalIgnoreCase));
            Set("Recent", String.Join("|", list));
        }
    }
}
