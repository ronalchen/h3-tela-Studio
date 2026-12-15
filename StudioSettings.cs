// StudioSettings.cs - v0.7.2：界面配置持久化（模型目录 / tela 路径 / 高级选项 / 常用生成参数）
//
// 背景：v0.7.1 及以前，程序退出后所有设置都会丢——重启回到默认 32B 编码器、默认 Plato Key「不用」、
// 默认 GPU 上限 0，模型目录和 tela 路径也要重选一遍。原因是程序里根本没有"把界面写回磁盘"的代码。
//
// 这里补一个最薄的设置层：
//   - 存哪：程序目录\data\studio-settings.json（便携版跟程序走，绿色版放 %APPDATA%\tela-Studio）
//   - 怎么存：先写 .tmp 再覆盖，避免断电/强杀把配置写成半截 JSON
//   - 什么时候存：界面值变化后由主窗体 1 秒心跳自动落盘，退出时再强制存一次
//   - 读的时候：文件损坏/字段缺失/指向的文件没了，都不能让程序起不来，一律退回默认值
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace TelaStudio
{
    /// <summary>键值型设置存取。值统一存成字符串，读的时候自己转类型，避免 JSON 里数字类型不一致导致解析炸掉。</summary>
    public static class StudioSettings
    {
        public const string FileName = "studio-settings.json";

        static readonly Dictionary<string, string> map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        static bool loaded = false;
        static string cachedPath = "";

        /// <summary>设置文件位置。程序目录可写就用程序目录（便携），否则退到 %APPDATA%\tela-Studio。</summary>
        public static string FilePath
        {
            get
            {
                if (cachedPath != null && cachedPath.Length > 0) return cachedPath;
                try
                {
                    string p = Path.Combine(AppInfo.DataDir, FileName);
                    string dir = Path.GetDirectoryName(p);
                    if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);
                    // 目录建得出来不代表写得进去，先探一下
                    string probe = Path.Combine(dir, ".write-test");
                    File.WriteAllText(probe, "1");
                    File.Delete(probe);
                    cachedPath = p;
                    return p;
                }
                catch { }
                try
                {
                    string d = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "tela-Studio");
                    Directory.CreateDirectory(d);
                    cachedPath = Path.Combine(d, FileName);
                    return cachedPath;
                }
                catch { cachedPath = Path.Combine(AppInfo.AppDir, FileName); return cachedPath; }
            }
        }

        /// <summary>最近一次成功保存的时间；界面底部的状态行用它显示"已保存 hh:mm:ss"。</summary>
        public static DateTime LastSaved = DateTime.MinValue;

        public static void Load()
        {
            map.Clear();
            loaded = true;
            try
            {
                string p = FilePath;
                if (!File.Exists(p)) return;
                string txt = File.ReadAllText(p, Encoding.UTF8);
                if (string.IsNullOrEmpty(txt.Trim())) return;
                Dictionary<string, object> o = Core.ParseJson(txt);
                if (o == null) return;
                foreach (KeyValuePair<string, object> kv in o)
                {
                    if (kv.Key == null) continue;
                    string v = kv.Value == null ? "" : Convert.ToString(kv.Value);
                    map[kv.Key] = v;
                }
            }
            catch { /* 配置坏了就当没配过，不能因此打不开程序 */ }
        }

        public static string Get(string key, string def)
        {
            if (!loaded) Load();
            string v;
            if (map.TryGetValue(key ?? "", out v) && v != null) return v;
            return def;
        }

        public static int GetInt(string key, int def)
        {
            string s = Get(key, null);
            int r;
            if (s != null && int.TryParse(s.Trim(), out r)) return r;
            return def;
        }

        public static double GetDouble(string key, double def)
        {
            string s = Get(key, null);
            double r;
            if (s != null && double.TryParse(s.Trim(), System.Globalization.NumberStyles.Any,
                    System.Globalization.CultureInfo.InvariantCulture, out r)) return r;
            return def;
        }

        public static bool GetBool(string key, bool def)
        {
            string s = Get(key, null);
            if (s == null) return def;
            s = s.Trim().ToLowerInvariant();
            if (s == "1" || s == "true" || s == "yes") return true;
            if (s == "0" || s == "false" || s == "no") return false;
            return def;
        }

        public static void Set(string key, string val)
        {
            if (!loaded) Load();
            if (key == null) return;
            if (val == null) val = "";
            map[key] = val;
        }

        public static void Set(string key, int val) { Set(key, val.ToString(System.Globalization.CultureInfo.InvariantCulture)); }
        public static void Set(string key, double val) { Set(key, val.ToString("R", System.Globalization.CultureInfo.InvariantCulture)); }
        public static void Set(string key, bool val) { Set(key, val ? "1" : "0"); }

        /// <summary>落盘。先写临时文件再替换，中途被杀也不会把老配置写坏。</summary>
        public static bool Save()
        {
            try
            {
                string p = FilePath;
                string dir = Path.GetDirectoryName(p);
                if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir)) Directory.CreateDirectory(dir);
                string tmp = p + ".tmp";
                File.WriteAllText(tmp, Core.ToJson(map), new UTF8Encoding(false));
                if (File.Exists(p))
                {
                    try { File.Replace(tmp, p, null); }          // 原子替换
                    catch { File.Copy(tmp, p, true); File.Delete(tmp); }
                }
                else File.Move(tmp, p);
                LastSaved = DateTime.Now;
                return true;
            }
            catch { return false; }
        }

        /// <summary>删掉全部设置（"恢复默认"用）。</summary>
        public static void Clear()
        {
            map.Clear();
            loaded = true;
            try { if (File.Exists(FilePath)) File.Delete(FilePath); } catch { }
        }
    }
}
