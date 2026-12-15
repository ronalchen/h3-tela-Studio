// H3Tela.cs - 核心：tela 进程管理、HTTP 调用、路径与资源工具
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Net;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;

namespace TelaStudio
{
    public static class AppInfo
    {
        public const string Version = "0.7.3";
        public const string Title = "大圣Ai · tela-Studio";
        public const string DefaultPort = "8765";

        // 版本口径：界面和分享说明都用这组，粉丝对不上版本时一眼能看出该装哪个
        public const string EngineMin = "0.5.20";
        public const string EngineNote = "适配 tela 0.5.20（cu128：CUDA 12.8+/R570+　cu134：CUDA 13.0+/R580+）";

        /// <summary>
        /// tela.exe 默认位置：先找程序目录下的 tela/bin/tela.exe（便携布局），
        /// 再找上一级的 tela/bin，最后回退到作者机器上的常见位置；都没有就留空让用户选。
        /// </summary>
        public static string DefaultTelaExe
        {
            get
            {
                try
                {
                    string[] cands = new string[]
                    {
                        Path.Combine(AppDir, "tela", "bin", "tela.exe"),
                        Path.Combine(AppDir, "tela.exe"),
                        Path.Combine(AppDir, "..", "tela", "bin", "tela.exe"),
                        @"E:\h3-tela\tela\bin\tela.exe",
                        @"C:\tela\bin\tela.exe",
                    };
                    foreach (string c in cands)
                    {
                        string f = Path.GetFullPath(c);
                        if (File.Exists(f)) return f;
                    }
                }
                catch { }
                return "";
            }
        }

        /// <summary>模型根目录：在程序目录\models、上一级\models、作者机器路径里挑「装有真权重」的那个。
        /// 不能只判 diffusion_models 存在——下了一半的空壳目录会把真正的模型目录顶掉。</summary>
        public static string DefaultModels
        {
            get
            {
                try
                {
                    string[] cands = new string[]
                    {
                        Path.Combine(AppDir, "models"),
                        Path.Combine(AppDir, "..", "models"),
                        @"E:\h3-tela\models",
                    };
                    string best = "", firstExisting = "";
                    long bestScore = -1;
                    foreach (string c in cands)
                    {
                        string d = Path.GetFullPath(c);
                        if (!Directory.Exists(Path.Combine(d, "diffusion_models"))) continue;
                        if (firstExisting.Length == 0) firstExisting = d;
                        long score = ModelDirScore(d);
                        if (score > bestScore) { bestScore = score; best = d; }
                    }
                    if (bestScore > 0) return best;
                    if (firstExisting.Length > 0) return firstExisting;
                }
                catch { }
                return Path.Combine(AppDir, "models");
            }
        }

        /// <summary>
        /// 模型目录打分：每个像样的 safetensors（≥16 MB）算 1 分，≥1 GB 的再加 100 分。
        /// 下载中断留下的几 MB 残包不算分，所以空壳目录永远赢不过真目录。
        /// </summary>
        public static long ModelDirScore(string dir)
        {
            long score = 0;
            if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir)) return 0;
            try
            {
                string[] subs = { "diffusion_models", "text_encoders", "vae", "loras", "model_patches" };
                foreach (string sub in subs)
                {
                    string d = Path.Combine(dir, sub);
                    if (!Directory.Exists(d)) continue;
                    foreach (string f in Directory.GetFiles(d, "*.safetensors"))
                    {
                        long len = 0;
                        try { len = new FileInfo(f).Length; } catch { }
                        if (len < 16L * 1024 * 1024) continue;
                        score += 1;
                        if (len >= 1024L * 1024 * 1024) score += 100;
                    }
                }
            }
            catch { }
            return score;
        }

        public static string AppDir
        {
            get
            {
                try { return Path.GetDirectoryName(System.Reflection.Assembly.GetExecutingAssembly().Location); }
                catch { return Environment.CurrentDirectory; }
            }
        }

        /// <summary>工作目录：程序目录\data（设置、日志、临时参考图）。</summary>
        public static string DataDir
        {
            get
            {
                string d = Path.Combine(AppDir, "data");
                try { Directory.CreateDirectory(d); } catch { }
                return d;
            }
        }

        public static string RefsDir
        {
            get
            {
                string d = Path.Combine(DataDir, "refs");
                try { Directory.CreateDirectory(d); } catch { }
                return d;
            }
        }

        /// <summary>框选出来的蒙版放这里（ASCII 名，tela 才读得懂）。</summary>
        public static string MasksDir
        {
            get
            {
                string d = Path.Combine(DataDir, "masks");
                try { Directory.CreateDirectory(d); } catch { }
                return d;
            }
        }

        /// <summary>分镜的中间片段放这里。</summary>
        public static string PartsDir
        {
            get
            {
                string d = Path.Combine(DataDir, "parts");
                try { Directory.CreateDirectory(d); } catch { }
                return d;
            }
        }
    }

    /// <summary>一个 LoRA 槽：文件名（不含目录）+ 强度。</summary>
    public class LoraPick
    {
        public string Name = "";
        public double Strength = 1.0;

        public LoraPick() { }
        public LoraPick(string name, double strength) { Name = name ?? ""; Strength = strength; }
        public bool IsEmpty { get { return string.IsNullOrEmpty(Name); } }
    }

    /// <summary>一条渲染请求。</summary>
    public class RenderJob
    {
        public string Mode = "ref2va";          // ref2va | fl2va | image
        public bool TextOnly;                   // ref2va 页一张参考都没选 = 文生视频（T2VA）
        public string Prompt = "";
        public List<string> Refs = new List<string>();      // Ref2VA 参考图（最多 9）
        public List<string> RefVideos = new List<string>(); // 参考视频（最多 3，含音频轨）
        public List<string> RefAudios = new List<string>(); // 参考音频（最多 3）
        public string FirstFrame = "";          // FL2VA 首帧
        public string LastFrame = "";           // FL2VA 尾帧（可空）
        public int Width = 832, Height = 480;
        public int Frames = 49;
        public int Steps = 5;
        public int Seed = -1;
        public string Lora = "";                // 兼容旧字段：第 1 个 LoRA 的文件名
        public List<LoraPick> Loras = new List<LoraPick>();  // 最多 5 个（含第 1 个）
        public string Sampler = "lcm";          // lcm | euler | piflow
        public double Cfg = 1.0;
        public int Crf = 16;

        // Viggle 重制
        public string VigSrc = "";              // 源视频
        public string VigPins = "";             // 锁定帧，如 "12,184"
        public bool VigEdit = false;            // true=视频剪辑，false=角色互换
        public List<string> VigRefs = new List<string>();

        public string OutputPath = "";
        public double SecondsChosen = 0;        // 界面填的原始秒数（UI 线程取好，worker 不碰控件）
        public string Checkpoint = "";          // 空 = 按模式默认
        public string VramBudget = "";          // 空 = auto
        public int RamLimitMb = 0;              // >0 = 给 tela 的常驻内存上限
        public string RefCache = "";            // "" | auto | dna | dna:0,3
        public double KeyUntil = -1;            // Viggle 锁定帧保持到（<0 = 不发）
        public List<string> Options = new List<string>();   // 引擎级参数：canvas/mask/denoise/facefix/refmod…
        public List<Shot> Shots = new List<Shot>();         // 分镜

        // 局部重绘
        public string CanvasPath = "";
        public string MaskSpec = "";            // path[:invert][:feather=N]
        public double Denoise = 0.6;
        public bool FaceFix;
        public bool DiffDiffusion;

        // ---- v0.5.0 新能力（都用 options / 顶层字段下发，没填就不发） ----
        public string Pins = "";                // 把参考图钉在指定帧，如 "0" / "12,184"
        public string AudioWindow = "";         // 只锁一段音频，如 "0.4s-2.8s"
        public string PixFmt = "";              // "" | yuv420p | yuv444p
        public string NameTemplate = "";        // 输出命名模板
        public int GpuLimit = 0;                // 0=不限；10..100 是占用上限百分比
        public bool SwigluOff;                  // true = --swiglu-quant off（更细的皮肤/颗粒）
        public string SparkReblock = "";        // "" | on | off
        public string StepCache = "";           // "" | reuse | tea | taylor
        public double StepCacheThresh = 0.30;
        public string RefScale = "";            // "" | match | max
        public bool PromptOnlyRefs;             // true = 参考图/视频只进提示词编码器
        public string TextEncoder = "";         // 空 = 模型目录里的默认 32B
        public string PlatoKey = "";            // 小编码器的投影 key
        public string Upscaler = "";            // "" | relayvsr | relayvsr-x4 | seedvr2 | seedvr2-7b
        public string UpscaleInput = "";
        public bool UpscaleDetail = true;
        public int UpscaleInterval = 15;
        public string ControlNet = "";          // model_patches 下的文件
        public string Control = "";             // 控制图/视频
        public double ControlStrength = 1.0, ControlStart = 0.0, ControlEnd = 1.0;
        // 长视频窗口化（UI 状态在 BuildJob 里取好，worker 线程不再跨线程读控件）
        public bool Wide;
        public int WinFrames;
        public int WinOverlap;
        public string WinBlend = "auto";
    }

    /// <summary>分镜里的一个镜头。</summary>
    public class Shot
    {
        public string Prompt = "";
        public int Frames = 39;
        public string FirstFrame = "";
        public List<string> Refs = new List<string>();
        public string RefMod = "";
        public double RefModStrength = 1.0;
        public bool Chain = true;            // 接上一镜的最后一帧

        public string Label(int index)
        {
            string p = Prompt.Replace("\r", " ").Replace("\n", " ").Trim();
            if (p.Length > 22) p = p.Substring(0, 22) + "…";
            return (index + 1) + ". " + (p.Length == 0 ? "（空）" : p)
                + "　" + (Frames / 24.0).ToString("0.0") + "s" + (Chain ? " 接" : "");
        }
    }

    public static class Core
    {
        static readonly JavaScriptSerializer Json = new JavaScriptSerializer { MaxJsonLength = 64 * 1024 * 1024 };

        // ---------------- HTTP ----------------

        public static string HttpGet(string url, int timeoutSec = 5)
        {
            HttpWebRequest req = (HttpWebRequest)WebRequest.Create(url);
            req.Timeout = timeoutSec * 1000;
            req.Proxy = null;
            using (WebResponse r = req.GetResponse())
            using (Stream s = r.GetResponseStream())
            using (StreamReader sr = new StreamReader(s, Encoding.UTF8))
                return sr.ReadToEnd();
        }

        /// <summary>POST JSON，返回响应原文。超时按秒算，默认 30 分钟。失败时抛出带响应体的异常。</summary>
        public static string HttpPostJson(string url, string json, int timeoutSec = 1800)
        {
            byte[] buf = Encoding.UTF8.GetBytes(json);
            HttpWebRequest req = (HttpWebRequest)WebRequest.Create(url);
            req.Method = "POST";
            req.ContentType = "application/json; charset=utf-8";
            req.ContentLength = buf.Length;
            req.Timeout = timeoutSec * 1000;
            req.ReadWriteTimeout = timeoutSec * 1000;
            req.Proxy = null;
            try
            {
                using (Stream s = req.GetRequestStream()) s.Write(buf, 0, buf.Length);
                using (WebResponse r = req.GetResponse())
                using (Stream s = r.GetResponseStream())
                using (StreamReader sr = new StreamReader(s, Encoding.UTF8))
                    return sr.ReadToEnd();
            }
            catch (WebException we)
            {
                // 400/500 时把 tela 返回的错误原文带出来，不然用户只看到「错误的请求」
                string body = "";
                try
                {
                    if (we.Response != null)
                    {
                        using (Stream es = we.Response.GetResponseStream())
                        using (StreamReader er = new StreamReader(es, Encoding.UTF8))
                            body = er.ReadToEnd();
                    }
                }
                catch { }
                HttpWebResponse hr = we.Response as HttpWebResponse;
                string code = hr != null ? ((int)hr.StatusCode).ToString() + " " + hr.StatusDescription : we.Status.ToString();
                throw new Exception("HTTP " + code + (body.Length > 0 ? "：\r\n" + body : ""), we);
            }
        }

        public static Dictionary<string, object> ParseJson(string text)
        {
            try { return Json.Deserialize<Dictionary<string, object>>(text); }
            catch { return null; }
        }

        /// <summary>解析 JSON 数组（storyboard.json 用）。失败返回 null。</summary>
        public static object ParseJsonArray(string text)
        {
            try { return new JavaScriptSerializer().DeserializeObject(text); }
            catch { return null; }
        }

        /// <summary>
        /// 把 JSON 数组统一成 List&lt;object&gt;：顶层数组是 object[]，
        /// 嵌在对象里的数组（{"shots":[...]} / "ref":[...]）是 ArrayList，只认 object[] 会取空。
        /// </summary>
        public static List<object> ToObjectList(object o)
        {
            List<object> list = new List<object>();
            if (o == null || o is string) return list;
            System.Collections.IEnumerable en = o as System.Collections.IEnumerable;
            if (en == null) return list;
            foreach (object x in en) list.Add(x);
            return list;
        }

        public static string ToJson(object o) { return Json.Serialize(o); }

        /// <summary>读 health；不通返回 null。</summary>
        public static Dictionary<string, object> Health(string port)
        {
            try { return ParseJson(HttpGet("http://127.0.0.1:" + port + "/health", 3)); }
            catch { return null; }
        }

        public static bool IsReady(Dictionary<string, object> h)
        {
            return h != null && h.ContainsKey("ready") && h["ready"] is bool && (bool)h["ready"];
        }

        public static long GetLong(Dictionary<string, object> d, string key)
        {
            if (d == null || !d.ContainsKey(key) || d[key] == null) return 0;
            try { return Convert.ToInt64(d[key], CultureInfo.InvariantCulture); }
            catch { return 0; }
        }

        public static string GetStr(Dictionary<string, object> d, string key, string def = "")
        {
            if (d == null || !d.ContainsKey(key) || d[key] == null) return def;
            return Convert.ToString(d[key], CultureInfo.InvariantCulture);
        }

        /// <summary>
        /// 从 tela 的返回里取出人能看的错误文字。
        /// 注意 job 的 error 字段是**对象**（{"code":500,"message":"...","type":"..."}），
        /// 直接 ToString 会变成 "System.Collections.Generic.Dictionary`2[...]"（踩过）。
        /// </summary>
        public static string ErrorText(Dictionary<string, object> d)
        {
            if (d == null || !d.ContainsKey("error") || d["error"] == null) return "";
            object e = d["error"];
            string s = e as string;
            if (s != null) return s.Trim();
            Dictionary<string, object> obj = e as Dictionary<string, object>;
            if (obj != null)
            {
                string msg = GetStr(obj, "message");
                string code = GetStr(obj, "code");
                string type = GetStr(obj, "type");
                if (msg.Length > 0) return (code.Length > 0 ? "(" + code + ") " : "") + msg;
                if (type.Length > 0) return type;
                return "";
            }
            return Convert.ToString(e, CultureInfo.InvariantCulture).Trim();
        }

        /// <summary>
        /// 0.5.20 的 --pins 是「每张参考图一个帧号 / none」，视频不算。数量不对引擎会直接拒
        /// （"must specify one frame index per reference image"）。返回空串表示没问题。
        /// </summary>
        public static string PinsProblem(string pins, int imageRefs)
        {
            if (string.IsNullOrEmpty(pins)) return "";
            string[] parts = pins.Split(new char[] { ',' }, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length == imageRefs) return "";
            string example;
            if (imageRefs <= 0) example = "";
            else if (imageRefs == 1) example = "　例如：0";
            else
            {
                string[] ex = new string[imageRefs];
                ex[0] = "none";
                for (int i = 1; i < imageRefs; i++) ex[i] = "0";
                example = "　例如：" + string.Join(",", ex);
            }
            return "锁定帧要「一张参考图一个帧号」，不钉的那张写 none（视频不算）。\n\n"
                + "现在填了 " + parts.Length + " 个，参考图有 " + imageRefs + " 张。" + example
                + "\n\n不想钉就把「锁定帧 pins」留空。";
        }

        /// <summary>错误里出现这些词，基本就是显存/内存撑不住。</summary>
        public static bool LooksLikeOom(string msg)
        {
            if (string.IsNullOrEmpty(msg)) return false;
            string m = msg.ToLowerInvariant();
            // 注意别用裸 "oom"/"内存" 去匹配：'room'、'内存上限' 这类正常文字会误报
            return m.IndexOf("out of memory") >= 0 || m.IndexOf("outofmemory") >= 0
                || System.Text.RegularExpressions.Regex.IsMatch(m, @"\boom\b")
                || m.IndexOf("cuda error") >= 0 || m.IndexOf("cuda out of memory") >= 0
                || m.IndexOf("allocation failed") >= 0 || m.IndexOf("alloc failed") >= 0
                || m.IndexOf("failed to allocate") >= 0
                || msg.IndexOf("显存不足") >= 0 || msg.IndexOf("内存不足") >= 0
                || msg.IndexOf("显存不够") >= 0 || msg.IndexOf("内存不够") >= 0;
        }
        public static Dictionary<string, object> Sub(Dictionary<string, object> d, string key)
        {
            if (d == null || !d.ContainsKey(key)) return null;
            return d[key] as Dictionary<string, object>;
        }

        /// <summary>
        /// 从 /v1/images/* 的返回里取第一张图的 base64。
        /// 不同序列化器给出的数组类型不一样（object[] / ArrayList），两种都认。
        /// </summary>
        public static string FirstB64(Dictionary<string, object> r)
        {
            if (r == null || !r.ContainsKey("data") || r["data"] == null) return "";
            object o = r["data"];
            Dictionary<string, object> item = null;
            object[] arr = o as object[];
            if (arr != null && arr.Length > 0) item = arr[0] as Dictionary<string, object>;
            else
            {
                System.Collections.IList list = o as System.Collections.IList;
                if (list != null && list.Count > 0) item = list[0] as Dictionary<string, object>;
            }
            return item == null ? "" : GetStr(item, "b64_json");
        }

        // ---------------- 路径 ----------------

        public static bool HasNonAscii(string s)
        {
            if (string.IsNullOrEmpty(s)) return false;
            foreach (char c in s) if (c > 127) return true;
            return false;
        }

        /// <summary>
        /// tela 走 ANSI 读文件，中文路径会被破坏。
        /// 路径含非 ASCII 时复制一份到 data\refs（ASCII 名）再交出去，原文件不动。
        /// </summary>
        public static string SafePath(string path, out string note)
        {
            note = "";
            if (string.IsNullOrEmpty(path)) return path;
            if (!HasNonAscii(path)) return path;
            try
            {
                string ext = Path.GetExtension(path);
                string name = "r" + DateTime.Now.ToString("HHmmssfff") + "_" + Guid.NewGuid().ToString("N").Substring(0, 8) + ext;
                string dst = Path.Combine(AppInfo.RefsDir, name);
                File.Copy(path, dst, true);
                note = "中文路径已转存：" + Path.GetFileName(path) + " → data\\refs\\" + name;
                return dst;
            }
            catch (Exception ex)
            {
                note = "中文路径转存失败：" + ex.Message;
                return path;
            }
        }

        /// <summary>输出文件已存在时加 _2、_3，绝不覆盖。</summary>
        public static string UniquePath(string path)
        {
            if (string.IsNullOrEmpty(path)) return path;
            if (!File.Exists(path)) return path;
            string dir = Path.GetDirectoryName(path);
            if (string.IsNullOrEmpty(dir)) dir = ".";
            string stem = Path.GetFileNameWithoutExtension(path);
            string ext = Path.GetExtension(path);
            for (int i = 2; i < 10000; i++)
            {
                string p = Path.Combine(dir, stem + "_" + i + ext);
                if (!File.Exists(p)) return p;
            }
            return path;
        }

        public static string MakeDefaultOutput(string mode, string ext)
        {
            string root = Path.Combine(AppInfo.AppDir, "output");
            try { Directory.CreateDirectory(root); } catch { }
            string day = Path.Combine(root, DateTime.Now.ToString("yyyyMMdd"));
            try { Directory.CreateDirectory(day); } catch { }
            string name = "tela_" + mode + "_" + DateTime.Now.ToString("HHmmss") + ext;
            return UniquePath(Path.Combine(day, name));
        }

        // ---------------- tela 版本 / 帧数 ----------------

        static readonly Dictionary<string, string> telaVerCache = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        static readonly Dictionary<string, bool> localPathCache = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);

        /// <summary>
        /// 这个 tela 的 serve 认不认 `--allow-local-paths`（0.5.5 起才有这个开关）。
        /// 0.5.x 的 HTTP 接口默认**禁止**传本地文件路径（refs 会被 400 拒），必须带这个裸参数才放行。
        /// 判断方式：直接扫 exe 里有没有这个字符串（一次几毫秒，按路径+修改时间缓存）。
        /// </summary>
        public static bool ServeAllowsLocalPaths(string exe)
        {
            if (string.IsNullOrEmpty(exe) || !File.Exists(exe)) return false;
            string key = exe + "|" + File.GetLastWriteTimeUtc(exe).Ticks;
            lock (telaVerCache)
            {
                bool known;
                if (localPathCache.TryGetValue(key, out known)) return known;
            }
            bool found = false;
            try
            {
                byte[] needle = Encoding.ASCII.GetBytes("allow-local-paths");
                using (FileStream fs = new FileStream(exe, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                {
                    byte[] buf = new byte[8 * 1024 * 1024];
                    int keep = needle.Length - 1;
                    int carry = 0;
                    while (!found)
                    {
                        int n = fs.Read(buf, carry, buf.Length - carry);
                        if (n <= 0) break;
                        int total = carry + n;
                        if (IndexOf(buf, total, needle) >= 0) { found = true; break; }
                        carry = Math.Min(keep, total);
                        Array.Copy(buf, total - carry, buf, 0, carry);
                    }
                }
            }
            catch { found = false; }
            lock (telaVerCache) { localPathCache[key] = found; }
            return found;
        }

        static readonly Dictionary<string, string> engineHelpCache = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        static readonly Dictionary<string, string> engineHelpRunning = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        /// <summary>
        /// 读一次 `tela render --help` 的原文，缓存起来（每个 exe 一份）。
        /// 用来判断这个引擎到底认不认某个新参数——不同版本支持的面不一样，
        /// 不能只按版本号猜（0.5.18 就没有 --upscaler/--controlnet/--plato-key）。
        ///
        /// v0.7.3：探测失败不再写缓存，也不再阻塞调用方。
        /// 引擎首次启动要拉起 CUDA 运行时，可能要十几秒；旧代码 8 秒就放弃，
        /// 还把空结果缓存住——结果整个进程都判成"引擎不支持"，
        /// 把用户配好的 Plato Key 直接禁掉清空，8B 编码器配对就再也用不了了。
        /// </summary>
        public static string EngineHelp(string exe)
        {
            if (string.IsNullOrEmpty(exe) || !File.Exists(exe)) return "";
            string key = exe + "|" + File.GetLastWriteTimeUtc(exe).Ticks;
            lock (engineHelpCache)
            {
                string known;
                if (engineHelpCache.TryGetValue(key, out known)) return known;
                // 别的线程正在探这个引擎：直接说"还不知道"，别让界面线程排队干等
                if (engineHelpRunning.ContainsKey(key)) return "";
                engineHelpRunning[key] = "1";
            }
            string text = "";
            try
            {
                ProcessStartInfo si = new ProcessStartInfo(exe, "render --help");
                si.UseShellExecute = false;
                si.CreateNoWindow = true;
                si.RedirectStandardOutput = true;
                si.RedirectStandardError = true;
                si.WorkingDirectory = Path.GetDirectoryName(exe);
                using (Process p = Process.Start(si))
                {
                    // stdout / stderr 要同时排空：只读一个的话，子进程把另一个管道写满就会卡死，
                    // 连带 stdout 等不到 EOF，界面直接冻住。
                    // 用 Task.Factory 包同步读法，不依赖 4.5 才有的 ReadToEndAsync。
                    var outTask = System.Threading.Tasks.Task.Factory.StartNew(delegate { return p.StandardOutput.ReadToEnd(); });
                    var errTask = System.Threading.Tasks.Task.Factory.StartNew(delegate { return p.StandardError.ReadToEnd(); });
                    try { if (outTask.Wait(20000)) text = outTask.Result; } catch { }
                    string err = "";
                    try { if (errTask.Wait(2000)) err = errTask.Result; } catch { }
                    try { if (!p.WaitForExit(2000)) { try { p.Kill(); } catch { } } } catch { }
                    if (text.Length < 200) text += err;
                }
            }
            catch { text = ""; }
            lock (engineHelpCache)
            {
                engineHelpRunning.Remove(key);
                // 只缓存成功的结果。失败不缓存，下次还能再探。
                if (text.Length > 0) engineHelpCache[key] = text;
            }
            return text;
        }

        /// <summary>这个引擎认不认某个命令行参数（扫 render --help 原文）。</summary>
        public static bool EngineHasFlag(string exe, string flag)
        {
            string help = EngineHelp(exe);
            if (help.Length == 0) return false;
            return help.IndexOf(flag, StringComparison.OrdinalIgnoreCase) >= 0;
        }

        /// <summary>
        /// 引擎认不认某个参数：1 = 支持，0 = 明确不支持，-1 = 没探出来。
        /// 「没探出来」和「不支持」必须分开——引擎没就绪 / 探测超时时，
        /// 不能当成"不支持"，否则会误清用户已经配好的选项。
        /// </summary>
        public static int EngineFlagState(string exe, string flag)
        {
            string help = EngineHelp(exe);
            if (help.Length > 0)
                return help.IndexOf(flag, StringComparison.OrdinalIgnoreCase) >= 0 ? 1 : 0;
            // 探不出来时的兜底：plato-key 从 tela 0.5.20 起就有
            if (flag == "--plato-key")
            {
                double v = ParseVersionNumber(TelaVersion(exe));
                if (v > 0 && v >= 0.5.20) return 1;
            }
            return -1;
        }

        /// <summary>从 "0.5.21" / "tela 0.5.21" 这类文本里取出 x.y.z 数字。</summary>
        public static double ParseVersionNumber(string s)
        {
            if (string.IsNullOrEmpty(s)) return 0;
            try
            {
                System.Text.RegularExpressions.Match m =
                    System.Text.RegularExpressions.Regex.Match(s, @"\d+(\.\d+){1,2}");
                if (!m.Success) return 0;
                double d = 0;
                try { d = double.Parse(m.Value, System.Globalization.CultureInfo.InvariantCulture); } catch { }
                return d;
            }
            catch { return 0; }
        }

        /// <summary>
        /// 这个 tela 是 cu128 还是 cu134 构建：看 bin 目录里的 CUDA 运行时 DLL 后缀。
        /// 0.5.20 起 Windows 分两种包，混用会报缺 DLL。
        /// </summary>
        public static string EngineCudaVariant(string exe)
        {
            try
            {
                string dir = Path.GetDirectoryName(exe);
                if (File.Exists(Path.Combine(dir, "cudart64_13.dll"))) return "cu134";
                if (File.Exists(Path.Combine(dir, "cudart64_12.dll"))) return "cu128";
            }
            catch { }
            return "";
        }

        static int IndexOf(byte[] haystack, int length, byte[] needle)
        {
            for (int i = 0; i <= length - needle.Length; i++)
            {
                int j = 0;
                while (j < needle.Length && haystack[i + j] == needle[j]) j++;
                if (j == needle.Length) return i;
            }
            return -1;
        }

        /// <summary>
        /// 读 tela.exe 的版本（`--version` 不加载 CUDA，几十毫秒）。按路径缓存，避免每敲一个字就 spawn 一次。
        /// 解析 "sfumato tela 0.4.27 (abi v2)" → "0.4.27"。
        /// </summary>
        public static string TelaVersion(string exe)
        {
            if (string.IsNullOrEmpty(exe)) return "";
            // 缓存键带上修改时间：下载页更新引擎会覆盖同一个路径，不带时间会一直显示旧版本
            string key = exe;
            try
            {
                if (File.Exists(exe))
                    key = exe + "|" + File.GetLastWriteTimeUtc(exe).Ticks;
            }
            catch { }
            lock (telaVerCache) { string v; if (telaVerCache.TryGetValue(key, out v)) return v; }
            string ver = "";
            try
            {
                if (!File.Exists(exe)) return "";
                ProcessStartInfo si = new ProcessStartInfo(exe, "--version");
                si.UseShellExecute = false;
                si.CreateNoWindow = true;
                si.RedirectStandardOutput = true;
                si.RedirectStandardError = true;
                si.WorkingDirectory = Path.GetDirectoryName(exe);
                using (Process p = Process.Start(si))
                {
                    string line = p.StandardOutput.ReadLine();
                    try { p.StandardError.ReadLine(); } catch { }
                    p.WaitForExit(8000);
                    ver = ParseVersion(line);
                }
            }
            catch { }
            if (ver.Length > 0) lock (telaVerCache) { telaVerCache[key] = ver; }
            return ver;
        }

        /// <summary>从任意一行文字里挑出第一个 x.y[.z] 版本号。</summary>
        public static string ParseVersion(string text)
        {
            if (string.IsNullOrEmpty(text)) return "";
            foreach (string tok in text.Split(new char[] { ' ', '\t', '(', ')', ',' }, StringSplitOptions.RemoveEmptyEntries))
            {
                string t = tok.Trim();
                if (t.Length > 1 && (t[0] == 'v' || t[0] == 'V')) t = t.Substring(1);   // "v0.4.11"
                int dots = 0; bool digits = t.Length > 0;
                foreach (char c in t)
                {
                    if (c == '.') dots++;
                    else if (c < '0' || c > '9') { digits = false; break; }
                }
                if (digits && dots >= 1) return t;
            }
            return "";
        }

        /// <summary>版本号比较：VersionAtLeast("0.4.27","0.4.24") == true。</summary>
        public static bool VersionAtLeast(string have, string want)
        {
            if (string.IsNullOrEmpty(have)) return false;
            string[] a = have.Split('.'), b = (want ?? "").Split('.');
            int n = Math.Max(a.Length, b.Length);
            for (int i = 0; i < n; i++)
            {
                int x = 0, y = 0;
                if (i < a.Length) int.TryParse(a[i], out x);
                if (i < b.Length) int.TryParse(b[i], out y);
                if (x != y) return x > y;
            }
            return true;
        }

        /// <summary>
        /// 拆蒙版说明：tela 的写法是 path[:invert][:grow=N][:feather=N]。
        /// 注意不能按第一个冒号拆——Windows 盘符就是冒号（"E:\..."），
        /// 只有出现在扩展名之后（.png:）的那个冒号才是后缀。
        /// </summary>
        public static string SplitMaskSpec(string spec, out string suffix)
        {
            suffix = "";
            if (string.IsNullOrEmpty(spec)) return spec;
            int dot = spec.LastIndexOf('.');
            if (dot <= 0) return spec;
            // 扩展名结束的位置：.png 之后
            int end = dot + 1;
            while (end < spec.Length && char.IsLetterOrDigit(spec[end])) end++;
            int colon = end < spec.Length ? spec.IndexOf(':', end) : -1;
            if (colon > 0)
            {
                suffix = spec.Substring(colon);
                return spec.Substring(0, colon);
            }
            return spec;
        }

        /// <summary>
        /// 局部重绘的输出尺寸 = 底图尺寸（宽高各自向下对齐 32）。
        /// 抽出来是为了界面显示和自检用同一套算法，不各写一份。
        /// </summary>
        public static bool InpaintSize(string imgPath, out int w, out int h)
        {
            w = 0; h = 0;
            if (string.IsNullOrEmpty(imgPath) || !File.Exists(imgPath)) return false;
            try
            {
                using (System.Drawing.Image im = System.Drawing.Image.FromFile(imgPath))
                {
                    w = im.Width - im.Width % 32;
                    h = im.Height - im.Height % 32;
                    return w > 0 && h > 0;
                }
            }
            catch { return false; }
        }

        /// <summary>
        /// 宽高比 + 百万像素 → 宽高（宽高各对齐 multiple，默认 32）。
        /// 和 ComfyUI 的分辨率选择器一个思路：锚定比例和总像素量，而不是手写两个数。
        /// </summary>
        /// <summary>百万像素默认值：生视频 1 MP，生图（AI 生图页）16 MP。</summary>
        public const double DefaultMpVideo = 1.0;
        public const double DefaultMpImage = 16.0;
        public static double DefaultMegapixels(string mode)
        {
            return mode == "image" ? DefaultMpImage : DefaultMpVideo;
        }

        public static void ResolutionFor(double aspectW, double aspectH, double megapixels, int multiple, out int w, out int h)
        {
            w = 832; h = 480;
            if (aspectW <= 0 || aspectH <= 0 || megapixels <= 0) return;
            if (multiple <= 0) multiple = 32;
            double px = megapixels * 1000000.0;
            double scale = Math.Sqrt(px / (aspectW * aspectH));
            int wi = (int)Math.Round(aspectW * scale / multiple) * multiple;
            int hi = (int)Math.Round(aspectH * scale / multiple) * multiple;
            wi = Math.Max(multiple, Math.Min(8192, wi));
            hi = Math.Max(multiple, Math.Min(8192, hi));
            w = wi; h = hi;
        }

        /// <summary>读图片分辨率。读不到返回 false。</summary>
        public static bool ImageSize(string path, out int w, out int h)
        {
            w = 0; h = 0;
            if (string.IsNullOrEmpty(path) || !File.Exists(path)) return false;
            try
            {
                using (System.Drawing.Image im = System.Drawing.Image.FromFile(path))
                {
                    w = im.Width; h = im.Height;
                }
            }
            catch { }
            return w > 0 && h > 0;
        }

        /// <summary>按给定宽高比、当前总像素量算输出尺寸（对齐 32）。</summary>
        public static void FitAspect(int srcW, int srcH, double megapixels, out int w, out int h)
        {
            w = 832; h = 480;
            if (srcW <= 0 || srcH <= 0 || megapixels <= 0) return;
            ResolutionFor(srcW, srcH, megapixels, 32, out w, out h);
        }

        /// <summary>
        /// 0.5.20 的 HTTP 接口里 controlnet 只收「裸模型名」（不能带路径分隔符），
        /// 引擎只在 models\model_patches 下找。所以外部路径要先硬链接/复制进去，再传文件名。
        /// 返回裸文件名（失败返回空串），note 是给日志的说明。
        /// </summary>
        public static string LinkIntoModelPatches(string file, string modelsDir, out string note)
        {
            note = "";
            if (string.IsNullOrEmpty(file) || !File.Exists(file)) return "";
            string dir = Path.Combine(modelsDir, "model_patches");
            string name = Path.GetFileName(file);
            string dst = Path.Combine(dir, name);
            try
            {
                Directory.CreateDirectory(dir);
                string fullSrc = Path.GetFullPath(file);
                string fullDst = Path.GetFullPath(dst);
                if (string.Equals(fullSrc, fullDst, StringComparison.OrdinalIgnoreCase)) return name;
                if (File.Exists(dst))
                {
                    try { if (new FileInfo(dst).Length == new FileInfo(fullSrc).Length) return name; }
                    catch { }
                }
                bool linked = CreateHardLink(fullDst, fullSrc, IntPtr.Zero);
                if (!linked)
                {
                    File.Copy(fullSrc, dst, true);
                    note = "ControlNet 模型已复制到 " + dst + "（HTTP 接口只认 model_patches 里的裸文件名）";
                }
                else
                {
                    note = "ControlNet 模型已硬链接到 " + dst;
                }
                return name;
            }
            catch (Exception ex)
            {
                note = "ControlNet 模型放不进 model_patches：" + ex.Message;
                return "";
            }
        }

        /// <summary>同盘硬链接（不占双份空间），跨盘或失败时退回复制。成功返回 true。</summary>
        public static bool LinkOrCopy(string src, string dst)
        {
            long wantLen = -1;
            bool copied = false;
            try
            {
                if (string.IsNullOrEmpty(src) || !File.Exists(src)) return false;
                wantLen = new FileInfo(src).Length;
                string s = Path.GetFullPath(src), d = Path.GetFullPath(dst);
                if (string.Equals(s, d, StringComparison.OrdinalIgnoreCase)) return true;
                string dir = Path.GetDirectoryName(d);
                if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
                if (File.Exists(d)) File.Delete(d);
                if (CreateHardLink(d, s, IntPtr.Zero)) return true;
                copied = true;
                File.Copy(s, d, true);
                return true;
            }
            catch
            {
                // 复制到一半失败会留下半截模型：删掉，别让它被当成完整文件
                try
                {
                    if (copied && File.Exists(dst) && (wantLen < 0 || new FileInfo(dst).Length != wantLen))
                        File.Delete(dst);
                }
                catch { }
                return false;
            }
        }

        [System.Runtime.InteropServices.DllImport("kernel32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode, SetLastError = true)]
        static extern bool CreateHardLink(string lpFileName, string lpExistingFileName, IntPtr reserved);

        /// <summary>
        /// pi-H3 的 DWD 适配器不是普通 LoRA：它自带整套 DiT 权重覆盖，
        /// 必须走 --dwd-adapter，按 LoRA 挂会报
        /// "contains DiT adapter weight overrides ... requires ':fold'"。
        /// </summary>
        public static bool IsDwdAdapter(string file)
        {
            if (string.IsNullOrEmpty(file)) return false;
            string n = Path.GetFileName(file).ToLowerInvariant();
            return n.IndexOf("dwd_adapter") >= 0 || n.IndexOf("pi_h3") >= 0;
        }

        /// <summary>DWD 适配器对应的步数（2step / 4step），默认 4。</summary>
        public static int DwdSteps(string file)
        {
            string n = (file ?? "").ToLowerInvariant();
            if (n.IndexOf("2step") >= 0) return 2;
            if (n.IndexOf("4step") >= 0) return 4;
            return 4;
        }

        /// <summary>一个 LoRA 的命令行写法：文件名:强度:branch（INT4 只能 branch）。</summary>
        public static string LoraSpec(string name, double strength)
        {
            if (string.IsNullOrEmpty(name)) return "";
            if (strength <= 0) return "";
            return name + ":" + strength.ToString("0.0#", System.Globalization.CultureInfo.InvariantCulture) + ":branch";
        }

        /// <summary>去掉空槽后的 LoRA 列表（界面顺序）。</summary>
        public static List<LoraPick> ActiveLoras(IList<LoraPick> picks)
        {
            List<LoraPick> list = new List<LoraPick>();
            if (picks == null) return list;
            foreach (LoraPick p in picks)
                if (p != null && !p.IsEmpty && p.Strength > 0) list.Add(p);
            return list;
        }

        /// <summary>拼好的一串 spec，用 | 连起来（serve 重启比较 / 日志用）。</summary>
        public static string LoraSignature(IList<LoraPick> picks)
        {
            List<string> specs = new List<string>();
            foreach (LoraPick p in ActiveLoras(picks)) specs.Add(LoraSpec(p.Name, p.Strength));
            return string.Join("|", specs.ToArray());
        }

        /// <summary>tela 的视频帧数只认 17k+5（22/39/56/73/124/209…）。给少了它会自己往上凑，
        /// 结果就是「填 1 秒实际出 1.63 秒」，所以这里先对齐，界面显示真实时长。
        /// </summary>
        public static int SnapFrames(int want)
        {
            if (want <= 1) return want;            // 静帧
            if (want <= 22) return 22;
            int k = (want - 5 + 16) / 17;          // 向上取整到 17 的倍数
            return 17 * k + 5;
        }

        public static double FramesToSeconds(int frames) { return frames / 24.0; }

        /// <summary>不超过 have 的最大 17k+5 帧（Viggle 重制的输出不能比源视频长）。不足 22 帧返回 0。</summary>
        public static int SnapFramesAtMost(int have)
        {
            if (have < 22) return 0;
            int k = (have - 5) / 17;
            if (k < 1) return 0;
            return 17 * k + 5;
        }

        /// <summary>
        /// Viggle 重制实际要发的帧数：不能超过源视频帧数（tela 会报
        /// remake guide has N frames, M needed）。srcFrames&lt;=0（没读到）就不动。
        /// </summary>
        public static int FitViggleFrames(int want, int srcFrames)
        {
            if (srcFrames <= 0) return want;
            int fit = SnapFramesAtMost(srcFrames);
            if (fit <= 0) return 0;          // 源视频太短，调用方要拦
            return want > fit ? fit : want;
        }

        // ---------------- 二进制 / DELETE ----------------

        /// <summary>GET 二进制（下载 /v1/videos/{id}/content 的 mp4）。</summary>
        public static byte[] HttpGetBytes(string url, int timeoutSec = 300)
        {
            HttpWebRequest req = (HttpWebRequest)WebRequest.Create(url);
            req.Timeout = timeoutSec * 1000;
            req.ReadWriteTimeout = timeoutSec * 1000;
            req.Proxy = null;
            using (WebResponse r = req.GetResponse())
            using (Stream s = r.GetResponseStream())
            using (MemoryStream ms = new MemoryStream())
            {
                byte[] buf = new byte[1 << 16];
                int n;
                while ((n = s.Read(buf, 0, buf.Length)) > 0) ms.Write(buf, 0, n);
                return ms.ToArray();
            }
        }

        public static string HttpDelete(string url, int timeoutSec = 30)
        {            HttpWebRequest req = (HttpWebRequest)WebRequest.Create(url);
            req.Method = "DELETE";
            req.Timeout = timeoutSec * 1000;
            req.Proxy = null;
            try
            {
                using (WebResponse r = req.GetResponse())
                using (Stream s = r.GetResponseStream())
                using (StreamReader sr = new StreamReader(s, Encoding.UTF8))
                    return sr.ReadToEnd();
            }
            catch (WebException we)
            {
                string body = "";
                try
                {
                    if (we.Response != null)
                        using (Stream es = we.Response.GetResponseStream())
                        using (StreamReader er = new StreamReader(es, Encoding.UTF8))
                            body = er.ReadToEnd();
                }
                catch { }
                throw new Exception("HTTP DELETE 失败" + (body.Length > 0 ? "：" + body : ""), we);
            }
        }

        // ---------------- 外部工具（tela refmod / ffmpeg） ----------------

        /// <summary>
        /// 同步跑一个程序，返回退出码，输出（stdout+stderr）放 output。
        /// 用于 `tela refmod` 这种一次性命令，和 ffmpeg 拼接。
        /// </summary>
        public static int RunTool(string exe, string args, int timeoutMs, out string output)
        {
            output = "";
            try
            {
                ProcessStartInfo si = new ProcessStartInfo(exe, args);
                si.UseShellExecute = false;
                si.CreateNoWindow = true;
                si.RedirectStandardOutput = true;
                si.RedirectStandardError = true;
                try { si.StandardOutputEncoding = Encoding.UTF8; si.StandardErrorEncoding = Encoding.UTF8; } catch { }
                si.WorkingDirectory = Path.GetDirectoryName(exe);
                StringBuilder sb = new StringBuilder();
                using (Process p = new Process())
                {
                    p.StartInfo = si;
                    p.OutputDataReceived += delegate(object s, DataReceivedEventArgs e) { if (e.Data != null) sb.AppendLine(e.Data); };
                    p.ErrorDataReceived += delegate(object s, DataReceivedEventArgs e) { if (e.Data != null) sb.AppendLine(e.Data); };
                    p.Start();
                    p.BeginOutputReadLine();
                    p.BeginErrorReadLine();
                    if (!p.WaitForExit(timeoutMs))
                    {
                        try { p.Kill(); } catch { }
                        output = sb.ToString();
                        return -1;
                    }
                    p.WaitForExit();
                    output = sb.ToString();
                    return p.ExitCode;
                }
            }
            catch (Exception ex)
            {
                output = ex.Message;
                return -1;
            }
        }

        /// <summary>用 ffmpeg 抽视频最后一帧（分镜接戏用）。</summary>
        public static bool LastFrame(string ffmpeg, string video, string png)
        {
            try
            {
                if (File.Exists(png)) File.Delete(png);
                string args = "-y -sseof -0.30 -i \"" + video + "\" -update 1 -q:v 1 \"" + png + "\"";
                string o;
                int code = RunTool(ffmpeg, args, 120000, out o);
                return code == 0 && File.Exists(png) && new FileInfo(png).Length > 1024;
            }
            catch { return false; }
        }

        /// <summary>拼 mp4：先试无损 concat（同参数最快），不行再重编码。</summary>
        public static bool ConcatMp4(string ffmpeg, List<string> files, string outPath, out string log)
        {
            log = "";
            try
            {
                string dir = Path.GetDirectoryName(outPath);
                if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
                string listFile = Path.Combine(AppInfo.PartsDir, "concat_" + Guid.NewGuid().ToString("N").Substring(0, 8) + ".txt");
                StringBuilder sb = new StringBuilder();
                foreach (string f in files) sb.AppendLine("file '" + f.Replace("'", "'\\''").Replace("\\", "/") + "'");
                File.WriteAllText(listFile, sb.ToString(), new UTF8Encoding(false));

                string o;
                int code = RunTool(ffmpeg, "-y -f concat -safe 0 -i \"" + listFile + "\" -c copy \"" + outPath + "\"", 600000, out o);
                log = o;
                if (code == 0 && File.Exists(outPath) && new FileInfo(outPath).Length > 1024)
                {
                    try { File.Delete(listFile); } catch { }
                    return true;
                }
                // 参数不完全一致时 -c copy 会失败，退回重编码
                code = RunTool(ffmpeg, "-y -f concat -safe 0 -i \"" + listFile
                    + "\" -c:v libx264 -crf 16 -pix_fmt yuv420p -c:a aac -b:a 192k \"" + outPath + "\"", 1800000, out o);
                log += Environment.NewLine + o;
                try { File.Delete(listFile); } catch { }
                return code == 0 && File.Exists(outPath) && new FileInfo(outPath).Length > 1024;
            }
            catch (Exception ex)
            {
                log = ex.Message;
                return false;
            }
        }

        // ---------------- 资源 ----------------

        public static long AvailPhysMB()
        {
            try
            {
                Native.MEMORYSTATUSEX m = new Native.MEMORYSTATUSEX();
                m.dwLength = (uint)System.Runtime.InteropServices.Marshal.SizeOf(m);
                if (!Native.GlobalMemoryStatusEx(ref m)) return -1;
                return (long)(m.ullAvailPhys / (1024 * 1024));
            }
            catch { return -1; }
        }

        public static long TotalPhysMB()
        {
            try
            {
                Native.MEMORYSTATUSEX m = new Native.MEMORYSTATUSEX();
                m.dwLength = (uint)System.Runtime.InteropServices.Marshal.SizeOf(m);
                if (!Native.GlobalMemoryStatusEx(ref m)) return -1;
                return (long)(m.ullTotalPhys / (1024 * 1024));
            }
            catch { return -1; }
        }

        /// <summary>
        /// 给 tela 的常驻内存上限（H3_HOST_PIN_LIMIT_MB）：可用内存 − 4 GB，下限 2 GB。
        /// 让 tela 宁可走 mmap 分页，也别把整机内存吃光。
        /// </summary>
        public static int AutoRamLimitMb()
        {
            long avail = AvailPhysMB(), total = TotalPhysMB();
            if (total <= 0) return 0;
            // 给系统留 6 GB（跑 5 秒长片时实测过只剩 4 MB 的情况，4 GB 不够）
            long lim = (avail > 0 ? avail : total) - 6144;
            long cap = total - 6144;
            if (lim > cap) lim = cap;
            // 再套一层 tela 自己的默认（总内存的一半），取小的那个：
            // 内存宽裕时等于官方默认（不改变性能），吃紧时才收紧
            long half = total / 2;
            if (lim > half) lim = half;
            if (lim < 2048) lim = 2048;
            if (lim > 262144) lim = 262144;
            return (int)lim;
        }

        /// <summary>用 nvidia-smi 读显存，返回 (freeMB, totalMB)；失败 (-1,-1)。</summary>
        public static void GpuMemory(out long freeMb, out long totalMb)
        {
            freeMb = -1; totalMb = -1;
            try
            {
                ProcessStartInfo si = new ProcessStartInfo("nvidia-smi",
                    "--query-gpu=memory.free,memory.total --format=csv,noheader,nounits");
                si.UseShellExecute = false;
                si.RedirectStandardOutput = true;
                si.CreateNoWindow = true;
                using (Process p = Process.Start(si))
                {
                    string line = p.StandardOutput.ReadLine();
                    p.WaitForExit(3000);
                    if (string.IsNullOrEmpty(line)) return;
                    string[] parts = line.Split(',');
                    if (parts.Length >= 2)
                    {
                        long f, t;
                        if (long.TryParse(parts[0].Trim(), out f) && long.TryParse(parts[1].Trim(), out t))
                        { freeMb = f; totalMb = t; }
                    }
                }
            }
            catch { }
        }
    }

    /// <summary>Windows API。</summary>
    internal static class Native
    {
        [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
        public struct MEMORYSTATUSEX
        {
            public uint dwLength;
            public uint dwMemoryLoad;
            public ulong ullTotalPhys;
            public ulong ullAvailPhys;
            public ulong ullTotalPageFile;
            public ulong ullAvailPageFile;
            public ulong ullTotalVirtual;
            public ulong ullAvailVirtual;
            public ulong ullAvailExtendedVirtual;
        }

        [System.Runtime.InteropServices.DllImport("kernel32.dll", SetLastError = true)]
        public static extern bool GlobalMemoryStatusEx(ref MEMORYSTATUSEX lpBuffer);
    }
}
