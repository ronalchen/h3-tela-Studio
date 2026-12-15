// SelfTest.cs - 内置回归测试（--selftest）
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace TelaStudio
{
    public static class SelfTest
    {
        static int pass, fail;
        static List<string> failures = new List<string>();

        static void Check(bool ok, string name)
        {
            if (ok) pass++;
            else { fail++; failures.Add(name); Console.WriteLine("FAIL  " + name); }
        }

        public static int Run()
        {
            Console.WriteLine("tela-Studio " + AppInfo.Version + " 自检");
            Console.WriteLine("--------------------------------");

            // 路径与编码
            Check(!Core.HasNonAscii(@"E:\h3-tela\ref.png"), "纯英文路径判定为安全");
            Check(Core.HasNonAscii(@"E:\resource\测试\美女\a.png"), "中文路径判定为不安全");
            Check(Core.HasNonAscii("E:\\h3-tela\\ref.png") == false, "反斜杠不影响判定");

            // serve 参数：0.5.5 起 HTTP 默认禁止本地路径，必须补裸参数 --allow-local-paths
            string plain = ServeHost.BuildArgs(@"E:\m", "a.safetensors", new List<string>(), "", "8765", false);
            Check(plain.IndexOf("--allow-local-paths") < 0, "老引擎不塞 --allow-local-paths");
            Check(plain.IndexOf("--listen 127.0.0.1:8765") >= 0, "serve 参数里有监听地址");
            string open = ServeHost.BuildArgs(@"E:\m", "a.safetensors", new List<string> { "x:1:branch" }, "", "8765", true);
            Check(open.IndexOf(" --allow-local-paths") >= 0, "新引擎会带 --allow-local-paths");
            Check(open.IndexOf("--allow-local-paths on") < 0, "开关必须是裸参数，不能带值");
            Check(open.IndexOf("--lora \"x:1:branch\"") >= 0, "LoRA 参数仍然正确");
            Check(!Core.ServeAllowsLocalPaths(""), "空路径不认为支持本地路径");

            // v0.5.0：小编码器 / Plato Key 走 serve 启动参数
            string enc = ServeHost.BuildArgs(@"E:\m", "a.safetensors", new List<string>(), "", "8765", true,
                @"E:\m\text_encoders\qwen3vl_2b.safetensors", @"E:\m\plato_keys\k.safetensors");
            Check(enc.IndexOf("--text-encoder") >= 0, "serve 参数带 --text-encoder");
            Check(enc.IndexOf("--plato-key") >= 0, "serve 参数带 --plato-key");
            Check(enc.IndexOf("qwen3vl_2b.safetensors") >= 0, "编码器路径原样进参数");
            string noEnc = ServeHost.BuildArgs(@"E:\m", "a.safetensors", new List<string>(), "", "8765", true);
            Check(noEnc.IndexOf("--text-encoder") < 0, "没选小编码器就不塞参数");
            Check(!Core.ServeAllowsLocalPaths(@"E:\nope\tela.exe"), "不存在的 exe 不认为支持");

            // 扫 exe 字符串的实现要能跨 8 MB 读块边界找到关键字（真引擎 120 MB，关键字可能在任意位置）
            string probeDir = Path.Combine(Path.GetTempPath(), "tela_selftest_probe_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(probeDir);
            try
            {
                byte[] want = Encoding.ASCII.GetBytes("allow-local-paths");
                string withFlag = Path.Combine(probeDir, "with.exe");
                string without = Path.Combine(probeDir, "without.exe");
                using (FileStream fs = new FileStream(withFlag, FileMode.Create, FileAccess.Write))
                {
                    fs.SetLength(9L * 1024 * 1024);                    // 9 MB，关键字故意压在 8 MB 边界上
                    fs.Seek(8L * 1024 * 1024 - 5, SeekOrigin.Begin);
                    fs.Write(want, 0, want.Length);
                }
                using (FileStream fs = new FileStream(without, FileMode.Create, FileAccess.Write))
                    fs.SetLength(9L * 1024 * 1024);
                Check(Core.ServeAllowsLocalPaths(withFlag), "能在 exe 里扫到 allow-local-paths（跨读块边界）");
                Check(!Core.ServeAllowsLocalPaths(without), "没有关键字时判定为不支持");
            }
            finally { try { Directory.Delete(probeDir, true); } catch { } }

            // 输出不覆盖
            string tmp = Path.Combine(Path.GetTempPath(), "tela_selftest_" + Guid.NewGuid().ToString("N") + ".mp4");
            File.WriteAllText(tmp, "x");
            string u = Core.UniquePath(tmp);
            Check(u != tmp && u.EndsWith("_2.mp4"), "同名文件自动加 _2");
            File.WriteAllText(u, "x");
            string u3 = Core.UniquePath(tmp);
            Check(u3.EndsWith("_3.mp4"), "再撞名加 _3");
            try { File.Delete(tmp); File.Delete(u); File.Delete(u3); } catch { }

            string fresh = Path.Combine(Path.GetTempPath(), "tela_selftest_fresh_" + Guid.NewGuid().ToString("N") + ".mp4");
            Check(Core.UniquePath(fresh) == fresh, "不存在的路径原样返回");

            // 默认输出名
            string o1 = Core.MakeDefaultOutput("ref2va", ".mp4");
            Check(o1.Contains("tela_ref2va_"), "默认输出名带模式");
            Check(o1.EndsWith(".mp4"), "默认输出名扩展名正确");
            Check(o1.Contains(DateTime.Now.ToString("yyyyMMdd")), "默认输出按日期分目录");

            // JSON
            Dictionary<string, object> body = new Dictionary<string, object>();
            body["prompt"] = "中文提示词";
            body["size"] = "832x480";
            string json = Core.ToJson(body);
            Check(json.Contains("832x480"), "JSON 含尺寸");
            Dictionary<string, object> back = Core.ParseJson(json);
            Check(back != null && (string)back["prompt"] == "中文提示词", "JSON 往返中文不丢");

            // 帧数换算（界面用秒，tela 用帧）
            int f49 = (int)Math.Round(2.0417 * 24);
            Check(f49 == 49, "2.04 秒 → 49 帧");
            int f73 = (int)Math.Round(3.0417 * 24);
            Check(f73 == 73, "3.04 秒 → 73 帧");

            // Viggle：输出帧数不能超过源视频帧数（tela: remake guide has N frames, M needed）
            Check(Core.SnapFramesAtMost(73) == 73, "源 73 帧 → 最多 73 帧");
            Check(Core.SnapFramesAtMost(80) == 73, "源 80 帧 → 最多 73 帧");
            Check(Core.SnapFramesAtMost(20) == 0, "源不足 22 帧 → 不能跑");
            Check(Core.FitViggleFrames(124, 73) == 73, "要 124 帧、源 73 → 改成 73");
            Check(Core.FitViggleFrames(56, 73) == 56, "要 56 帧、源 73 → 不动");
            Check(Core.FitViggleFrames(124, 0) == 124, "读不到源帧数 → 不动");

            // LoRA 分支后缀
            string lora = "pika_h3_flex_ref2va_v1_bf16.safetensors";
            string spec = lora + ":1.0:branch";
            Check(spec.EndsWith(":branch"), "INT4 用 :branch");
            Check(!spec.Contains(":fold"), "不出现 :fold");

            // 多 LoRA（最多 5 个）：spec 拼接、空槽、签名（serve 重启比较用）
            Check(Core.LoraSpec(lora, 1.0) == lora + ":1.0:branch", "LoRA spec 强度 1.0");
            Check(Core.LoraSpec(lora, 0.75) == lora + ":0.75:branch", "LoRA spec 强度 0.75");
            Check(Core.LoraSpec("", 1.0) == "", "空文件名不出 spec");
            Check(Core.LoraSpec(lora, 0) == "", "强度 0 = 不挂");
            List<LoraPick> picks = new List<LoraPick>();
            picks.Add(new LoraPick(lora, 1.0));
            picks.Add(new LoraPick("", 1.0));
            picks.Add(new LoraPick("style.safetensors", 0.7));
            Check(Core.ActiveLoras(picks).Count == 2, "多 LoRA 去掉空槽");
            Check(Core.LoraSignature(picks) == lora + ":1.0:branch|style.safetensors:0.7:branch",
                "多 LoRA 签名顺序正确");
            Check(Core.LoraSignature(new List<LoraPick>()) == "", "没有 LoRA 时签名是空串");
            Check(Core.LoraSignature(new List<LoraPick> { new LoraPick(lora, 1.0) }) != Core.LoraSignature(picks),
                "改了一个 LoRA 签名就会变（会重启 serve）");

            // 资源读取
            Check(Core.TotalPhysMB() > 0, "能读物理内存总量");
            Check(Core.AvailPhysMB() > 0, "能读可用物理内存");

            // 模型目录约定
            string md = AppInfo.DefaultModels;
            Check(md.EndsWith("models"), "默认模型目录以 models 结尾");

            // ---------- 环境检测 ----------
            Check(EnvCheck.FmtVer(12080) == "12.8", "CUDA 12080 → 12.8");
            Check(EnvCheck.FmtVer(13040) == "13.4", "驱动 13040 → 13.4");
            Check(EnvCheck.FmtVer(0) == "—", "读不到版本显示破折号");
            Check(EnvCheck.DecodeStartError(unchecked((int)0xC0000135), "x").Contains("VC++"),
                "0xC0000135 指到 VC++ 运行库");
            Check(EnvCheck.DecodeStartError(unchecked((int)0xC000007B), "x").Contains("重新解压"),
                "0xC000007B 指到包损坏");

            // 一份健康的 doctor 输出（程序化构造，不依赖本机显卡）
            Dictionary<string, object> doc = FakeDoctor(120, "supported", 16275, 110000);
            Check(doc != null, "构造的 doctor 数据可解析");
            Check(Core.ParseJson(Core.ToJson(doc)) != null, "doctor 数据 JSON 往返正常");

            LocalFacts good = new LocalFacts();
            good.TelaExeExists = true; good.VcRuntimePresent = true; good.FfmpegFound = true;
            good.OutputWritable = true; good.DiskFreeGb = 500; good.CheckpointCount = 3;
            good.TextEncoder = true; good.VideoVae = true; good.AudioVae = true; good.ImageVae = true;
            good.RanDoctor = true;
            EnvReport rGood = EnvCheck.Evaluate(doc, good, @"E:\h3-tela\tela\bin\tela.exe", @"E:\h3-tela\models");
            Check(!rGood.HasFatal, "健康环境：无缺失项");
            Check(rGood.Summary.Contains("正常"), "健康环境：摘要写「正常」");
            Check(rGood.PendingFixes().Count == 0, "健康环境：不需要安装任何东西");

            LocalFacts bad = new LocalFacts();
            bad.TelaExeExists = true; bad.VcRuntimePresent = false; bad.FfmpegFound = false;
            bad.OutputWritable = true; bad.DiskFreeGb = 500; bad.RanDoctor = true;
            EnvReport rBad = EnvCheck.Evaluate(doc, bad, @"E:\tela\bin\tela.exe", @"E:\h3-tela\models");
            Check(rBad.HasFatal, "缺 ffmpeg/运行库/模型：判定有缺失");
            List<EnvFix> fix = rBad.PendingFixes();
            Check(fix.Contains(EnvFix.Ffmpeg), "缺项里有「装 ffmpeg」");
            Check(fix.Contains(EnvFix.VcRedist), "缺项里有「装 VC++」");
            Check(fix.Contains(EnvFix.Models), "缺项里有「下模型」");
            Check(rBad.ToText().Contains("ffmpeg"), "报告文本含 ffmpeg 行");

            // 显卡太老（cc=75）
            EnvReport rOld = EnvCheck.Evaluate(FakeDoctor(75, "unsupported", 8192, 16384), good,
                @"E:\tela\bin\tela.exe", @"E:\h3-tela\models");
            Check(rOld.ToText().Contains("sm_89"), "老卡判定：提示需要 sm_89 以上");

            // tela 完全起不来：退回 WMI 结论
            LocalFacts dead = new LocalFacts();
            dead.TelaExeExists = true; dead.OutputWritable = true; dead.DiskFreeGb = 100;
            dead.VcRuntimePresent = true; dead.FfmpegFound = true;
            dead.GpuName = "NVIDIA GeForce RTX 3060"; dead.GpuDriver = "31.0.15.3699";
            dead.RunErr = EnvCheck.DecodeStartError(unchecked((int)0xC0000135), "x");
            EnvReport rDead = EnvCheck.Evaluate(null, dead, @"E:\tela\bin\tela.exe", @"E:\h3-tela\models");
            Check(rDead.HasFatal, "tela 起不来：判定有缺失");
            Check(rDead.ToText().Contains("RTX 3060"), "tela 起不来：还能说清是哪张卡");

            // 中文路径要提醒
            EnvReport rCn = EnvCheck.Evaluate(doc, good, @"E:\测试\tela.exe", @"E:\h3-tela\models");
            Check(rCn.ToText().Contains("中文"), "中文路径会提醒");
            Check(!rCn.PendingFixes().Contains(EnvFix.Manual), "人工项不混进一键安装");

            // 2D 图片 VAE 缺失要点出来（静帧 400 的根因）
            LocalFacts noImg = new LocalFacts();
            noImg.TelaExeExists = true; noImg.VcRuntimePresent = true; noImg.FfmpegFound = true;
            noImg.OutputWritable = true; noImg.DiskFreeGb = 500; noImg.CheckpointCount = 3;
            noImg.TextEncoder = true; noImg.VideoVae = true; noImg.AudioVae = true; noImg.RanDoctor = true;
            EnvReport rNoImg = EnvCheck.Evaluate(null, noImg, @"E:\tela\bin\tela.exe", @"E:\h3-tela\models");
            Check(rNoImg.ToText().Contains("2D 图片 VAE"), "缺 2D 图片 VAE 会单列一项");

            // ---------- v0.2.3：版本判定、帧数对齐、/v1 接口 ----------
            Check(Core.ParseVersion("sfumato tela 0.4.27 (abi v2)") == "0.4.27", "解析 tela --version");
            Check(Core.ParseVersion("sfumato tela doctor  v0.4.11 (abi v2)") == "0.4.11", "解析带 doctor 的版本行");
            Check(Core.ParseVersion("") == "", "空字符串不崩");
            Check(Core.VersionAtLeast("0.4.27", "0.4.24"), "0.4.27 ≥ 0.4.24");
            Check(!Core.VersionAtLeast("0.4.11", "0.4.24"), "0.4.11 < 0.4.24（该退回旧接口）");
            Check(Core.VersionAtLeast("0.5.0", "0.4.24"), "0.5.0 ≥ 0.4.24");
            Check(!Core.VersionAtLeast("", "0.4.24"), "读不到版本按不支持算");

            // tela 只认 17k+5 帧，不对齐就会出现「填 1 秒出 1.63 秒」
            Check(Core.SnapFrames(24) == 39, "24 帧 → 39");
            Check(Core.SnapFrames(49) == 56, "49 帧 → 56");
            Check(Core.SnapFrames(73) == 73, "73 帧本来就对");
            Check(Core.SnapFrames(141) == 141, "141 帧本来就对");
            Check(Core.SnapFrames(23) == 39, "23 帧 → 39");
            Check(Core.SnapFrames(1) == 1, "静帧仍是 1 帧");
            Check(Math.Abs(Core.FramesToSeconds(39) - 1.625) < 0.001, "39 帧 = 1.625 秒");

            // 环境检测要看 tela 版本新旧
            LocalFacts oldKernel = new LocalFacts();
            oldKernel.TelaExeExists = true; oldKernel.VcRuntimePresent = true; oldKernel.FfmpegFound = true;
            oldKernel.OutputWritable = true; oldKernel.DiskFreeGb = 500; oldKernel.CheckpointCount = 3;
            oldKernel.TextEncoder = true; oldKernel.VideoVae = true; oldKernel.AudioVae = true;
            oldKernel.ImageVae = true; oldKernel.RanDoctor = true; oldKernel.TelaVersion = "0.4.11";
            EnvReport rOldK = EnvCheck.Evaluate(doc, oldKernel, @"E:\tela\bin\tela.exe", @"E:\h3-tela\models");
            Check(rOldK.ToText().Contains("旧内核"), "旧内核会提示升级");

            LocalFacts newKernel = new LocalFacts();
            newKernel.TelaExeExists = true; newKernel.VcRuntimePresent = true; newKernel.FfmpegFound = true;
            newKernel.OutputWritable = true; newKernel.DiskFreeGb = 500; newKernel.CheckpointCount = 3;
            newKernel.TextEncoder = true; newKernel.VideoVae = true; newKernel.AudioVae = true;
            newKernel.ImageVae = true; newKernel.RanDoctor = true; newKernel.TelaVersion = "0.5.20";
            EnvReport rNewK = EnvCheck.Evaluate(doc, newKernel, @"E:\tela\bin\tela.exe", @"E:\h3-tela\models");
            Check(rNewK.ToText().Contains("0.5.20"), "新内核显示版本号");
            Check(!rNewK.PendingFixes().Contains(EnvFix.Tela), "新内核不该要求重下 tela");

            // 0.5.18：基础功能能用，但工具按 0.5.20 适配 → 应提示升级（不是「重下错误」）
            LocalFacts midKernel = newKernel;
            midKernel.TelaVersion = "0.5.18";
            EnvReport rMid = EnvCheck.Evaluate(doc, midKernel, @"E:\tela\bin\tela.exe", @"E:\h3-tela\models");
            Check(rMid.ToText().Contains("0.5.20"), "低一档引擎提示版本口径");

            // tela 版本号缓存（同一个 exe 读两次要走缓存、结果一致）
            string v1 = Core.TelaVersion(AppInfo.DefaultTelaExe);
            string v2 = Core.TelaVersion(AppInfo.DefaultTelaExe);
            Check(v1 == v2, "版本读取结果稳定（有缓存）");

            // ---------- v0.3.0：局部重绘 / RefMod / 分镜 ----------
            // 蒙版后缀：盘符的冒号不能被当成后缀（这条踩过坑，界面直接卡在「蒙版文件不存在：E」）
            string sfx;
            string mp1 = Core.SplitMaskSpec(@"E:\h3-tela\data\masks\m.png:feather=12", out sfx);
            Check(mp1 == @"E:\h3-tela\data\masks\m.png" && sfx == ":feather=12", "蒙版后缀拆得干净（盘符不吃）");
            string mp2 = Core.SplitMaskSpec(@"E:\h3-tela\data\masks\m.png", out sfx);
            Check(mp2 == @"E:\h3-tela\data\masks\m.png" && sfx == "", "无后缀的蒙版路径原样返回");
            string mp3 = Core.SplitMaskSpec(@"E:\m.png:invert:feather=8", out sfx);
            Check(mp3 == @"E:\m.png" && sfx == ":invert:feather=8", "多段后缀一起保留");
            Check(Core.SplitMaskSpec("", out sfx) == "" && sfx == "", "空蒙版不崩");

            Shot sh = new Shot();
            sh.Prompt = "a very long prompt that should be trimmed in the shot list";
            sh.Frames = 39;
            Check(sh.Label(0).StartsWith("1. "), "镜头标签带序号");
            Check(sh.Label(0).Contains("1.6s"), "镜头标签显示秒数");
            Check(sh.Label(0).Length < 40, "镜头标签不会太长");

            object jsArr = Core.ParseJsonArray("[{\"prompt\":\"a\"},{\"prompt\":\"b\",\"frames\":39}]");
            object[] shotArr = jsArr as object[];
            Check(shotArr != null && shotArr.Length == 2, "storyboard.json 解析成数组");
            Check(Core.ParseJsonArray("not json") == null, "坏 JSON 返回 null");

            // ---------- v0.3.1：宽高比 + 百万像素 ----------
            int rw, rh;
            Core.ResolutionFor(16, 9, 0.4, 32, out rw, out rh);
            Check(rw == 832 && rh == 480, "16:9 + 0.4MP → 832×480");
            Core.ResolutionFor(9, 16, 0.4, 32, out rw, out rh);
            Check(rw == 480 && rh == 832, "9:16 + 0.4MP → 480×832");
            Core.ResolutionFor(1, 1, 1.0, 32, out rw, out rh);
            Check(rw == rh && rw % 32 == 0, "1:1 + 1MP → 正方形且对齐 32");
            Core.ResolutionFor(16, 9, 0.4, 32, out rw, out rh);
            int px = rw * rh;
            Check(Math.Abs(px / 1000000.0 - 0.4) < 0.03, "总像素量接近填的百万像素");
            Core.ResolutionFor(0, 0, 0, 32, out rw, out rh);
            Check(rw > 0 && rh > 0, "非法比例回落到默认值不崩");

            // 百万像素不设区间：文生图最高 16 MP
            Core.ResolutionFor(1, 1, 16.0, 32, out rw, out rh);
            Check(rw == 4000 && rh == 4000, "1:1 + 16MP → 4000×4000");
            Check(rw <= 8192 && rh <= 8192, "16MP 不会超过 8192 上限");
            Core.ResolutionFor(16, 9, 16.0, 32, out rw, out rh);
            Check(Math.Abs(rw * rh / 1000000.0 - 16.0) < 0.6, "16:9 + 16MP ≈ 16 百万像素");
            Core.ResolutionFor(1, 1, 0.01, 32, out rw, out rh);
            Check(rw >= 32 && rw % 32 == 0, "0.01MP 也给出合法尺寸");

            // ---------- v0.3.8：局部重绘按底图尺寸，不选宽高比 ----------
            string tmpImg = Path.Combine(Path.GetTempPath(), "tela_selftest_inp_" + Guid.NewGuid().ToString("N") + ".png");
            try
            {
                using (System.Drawing.Bitmap bmp = new System.Drawing.Bitmap(900, 700))
                { bmp.Save(tmpImg, System.Drawing.Imaging.ImageFormat.Png); }
                int iw, ih;
                Check(Core.InpaintSize(tmpImg, out iw, out ih) && iw == 896 && ih == 672, "900×700 底图 → 896×672（对齐 32）");
            }
            catch (Exception ex) { Check(false, "局部重绘尺寸自检：造图失败 " + ex.Message); }
            finally { try { File.Delete(tmpImg); } catch { } }
            int iw2, ih2;
            Check(!Core.InpaintSize(@"E:\nope\none.png", out iw2, out ih2), "底图不存在时返回 false 不崩");
            Check(ih2 == 0 && iw2 == 0, "底图不存在时尺寸为 0");

            // ---------- v0.3.1：资源自限 ----------
            Check(Core.AutoRamLimitMb() == 0 || Core.AutoRamLimitMb() >= 2048, "内存上限要么 0（读不到）要么 ≥2GB");
            long am = Core.AvailPhysMB(), tm = Core.TotalPhysMB();
            if (am > 0 && tm > 0)
                Check(Core.AutoRamLimitMb() <= tm, "内存上限不超过物理内存");



            // /v1/images 的返回解析（这条踩过坑：数组不是 object[] 时取不到 b64）
            Dictionary<string, object> imgResp = Core.ParseJson(
                "{\"created\":1,\"data\":[{\"b64_json\":\"iVBORw0KGgo=\"}],\"tela\":{\"wall_ms\":1234,\"width\":832}}");
            Check(imgResp != null, "/v1/images 返回能解析");
            Check(Core.FirstB64(imgResp) == "iVBORw0KGgo=", "能取出第一张图的 b64");
            Check(Core.FirstB64(null) == "", "空返回不崩");
            Check(Core.FirstB64(Core.ParseJson("{\"data\":[]}")) == "", "空数组不崩");
            Dictionary<string, object> telaBlock = Core.Sub(imgResp, "tela");
            Check(telaBlock != null && Core.GetLong(telaBlock, "wall_ms") == 1234, "能取 tela 统计块");

            // doctor 里的 checkpoints 数组也要能数出来
            Dictionary<string, object> docArr = FakeDoctor(120, "supported", 16275, 48000);
            ((Dictionary<string, object>)docArr["models"])["checkpoints"] = new object[] { "a", "b", "c" };
            LocalFacts noLocalCk = new LocalFacts();
            noLocalCk.TelaExeExists = true; noLocalCk.VcRuntimePresent = true; noLocalCk.FfmpegFound = true;
            noLocalCk.OutputWritable = true; noLocalCk.DiskFreeGb = 500; noLocalCk.CheckpointCount = 0;
            noLocalCk.TextEncoder = true; noLocalCk.VideoVae = true; noLocalCk.AudioVae = true;
            noLocalCk.ImageVae = true; noLocalCk.RanDoctor = true; noLocalCk.TelaVersion = "0.4.27";
            EnvReport rArr = EnvCheck.Evaluate(docArr, noLocalCk, @"E:\tela\bin\tela.exe", @"E:\h3-tela\models");
            Check(rArr.ToText().Contains("找到 3 个 checkpoint"), "doctor 报的 checkpoint 能数出来");

            Check(EnvFixer.CanWrite(AppInfo.DataDir), "data 目录可写");
            Check(EnvFixer.SettingsPath.EndsWith("env.json"), "环境设置存在 data\\env.json");
            string praw, perr;
            Check(EnvCheck.Probe(@"E:\nope\tela.exe", "", out praw, out perr) == null, "tela 不存在时 Probe 返回空");
            Check(perr.Length > 0, "tela 不存在时给出原因");

            // ---------- Plato Key：头部解析 / schema / 维度配对 ----------
            string pkDir = Path.Combine(Path.GetTempPath(), "tela_selftest_pk_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(pkDir);
            try
            {
                string keyOk = Path.Combine(pkDir, "k_ok.safetensors");
                MakeSafetensors(keyOk,
                    "{\"weight\":{\"dtype\":\"F32\",\"shape\":[5120,2560],\"data_offsets\":[0,0]},"
                    + "\"mu_x\":{\"dtype\":\"F32\",\"shape\":[2560],\"data_offsets\":[0,0]},"
                    + "\"mu_y\":{\"dtype\":\"F32\",\"shape\":[5120],\"data_offsets\":[0,0]},"
                    + "\"scale\":{\"dtype\":\"F32\",\"shape\":[1],\"data_offsets\":[0,0]},"
                    + "\"weight_vision\":{\"dtype\":\"F32\",\"shape\":[5120,2560],\"data_offsets\":[0,0]},"
                    + "\"mu_x_vision\":{\"dtype\":\"F32\",\"shape\":[2560],\"data_offsets\":[0,0]},"
                    + "\"mu_y_vision\":{\"dtype\":\"F32\",\"shape\":[5120],\"data_offsets\":[0,0]}}");
                PlatoKeyProbe pk = PlatoKey.Probe(keyOk);
                Check(pk.Ok, "标准 Plato Key（weight/mu_x/mu_y）能通过自检");
                Check(pk.SourceDim == 2560 && pk.TargetDim == 5120, "能读出 2560 → 5120");
                Check(pk.HasVision && pk.HasScale, "能识别 vision 三件套和标量 scale");
                Check(pk.Warnings.Count == 0, "官方方向 weight[目标×来源] 不报转置警告");

                string keyTrans = Path.Combine(pkDir, "k_trans.safetensors");
                MakeSafetensors(keyTrans,
                    "{\"weight\":{\"dtype\":\"F32\",\"shape\":[2560,5120],\"data_offsets\":[0,0]},"
                    + "\"mu_x\":{\"dtype\":\"F32\",\"shape\":[2560],\"data_offsets\":[0,0]},"
                    + "\"mu_y\":{\"dtype\":\"F32\",\"shape\":[5120],\"data_offsets\":[0,0]}}");
                PlatoKeyProbe pkt = PlatoKey.Probe(keyTrans);
                Check(pkt.Ok && pkt.Warnings.Count > 0 && pkt.Warnings[0].IndexOf("来源×目标") >= 0,
                    "反方向 weight[来源×目标] 给警告但不拦");

                string keyR = Path.Combine(pkDir, "k_r.safetensors");
                MakeSafetensors(keyR,
                    "{\"R\":{\"dtype\":\"BF16\",\"shape\":[5120,4096],\"data_offsets\":[0,0]},"
                    + "\"donor_mean\":{\"dtype\":\"BF16\",\"shape\":[4096],\"data_offsets\":[0,0]},"
                    + "\"target_mean\":{\"dtype\":\"BF16\",\"shape\":[5120],\"data_offsets\":[0,0]}}");
                PlatoKeyProbe pkr = PlatoKey.Probe(keyR);
                Check(pkr.Ok && pkr.Schema.IndexOf("donor_mean") >= 0, "R / donor_mean / target_mean 写法也能认");
                Check(!pkr.HasVision, "没有 vision 张量的 key 标记为无 vision");
                Check(pkr.SourceDim == 4096, "R 写法也能读出 4096");

                string keyBad = Path.Combine(pkDir, "k_bad.safetensors");
                MakeSafetensors(keyBad,
                    "{\"weight\":{\"dtype\":\"I8\",\"shape\":[2560,5120,1],\"data_offsets\":[0,0]},"
                    + "\"mu_x\":{\"dtype\":\"F32\",\"shape\":[2560],\"data_offsets\":[0,0]},"
                    + "\"mu_y\":{\"dtype\":\"F32\",\"shape\":[5120],\"data_offsets\":[0,0]}}");
                PlatoKeyProbe pkb = PlatoKey.Probe(keyBad);
                Check(!pkb.Ok, "3 维权重被判为不可用");
                Check(pkb.Errors[0].IndexOf("必须是 2 维") >= 0, "3 维权重报出维度错误");

                string keyInt = Path.Combine(pkDir, "k_int.safetensors");
                MakeSafetensors(keyInt,
                    "{\"weight\":{\"dtype\":\"I8\",\"shape\":[5120,2560],\"data_offsets\":[0,0]},"
                    + "\"mu_x\":{\"dtype\":\"F32\",\"shape\":[2560],\"data_offsets\":[0,0]},"
                    + "\"mu_y\":{\"dtype\":\"F32\",\"shape\":[5120],\"data_offsets\":[0,0]}}");
                PlatoKeyProbe pki = PlatoKey.Probe(keyInt);
                Check(!pki.Ok && pki.Errors[0].IndexOf("必须是浮点") >= 0, "整型权重报出 dtype 错误");

                string keyNoSchema = Path.Combine(pkDir, "k_none.safetensors");
                MakeSafetensors(keyNoSchema, "{\"foo\":{\"dtype\":\"F32\",\"shape\":[4],\"data_offsets\":[0,0]}}");
                PlatoKeyProbe pkn = PlatoKey.Probe(keyNoSchema);
                Check(!pkn.Ok && pkn.Errors[0].IndexOf("unsupported PlatoKey schema") >= 0,
                    "不是 Plato Key 的文件给出 unsupported schema 提示");

                string enc4b = Path.Combine(pkDir, "qwen3vl_4b.safetensors");
                MakeSafetensors(enc4b,
                    "{\"model.language_model.embed_tokens.weight\":{\"dtype\":\"I8\",\"shape\":[151936,2560],\"data_offsets\":[0,0]}}");
                Check(PlatoKey.EncoderHidden(enc4b) == 2560, "能从编码器头里读出隐藏维度 2560");
                Check(PlatoKey.EncoderHidden(keyOk) == 0, "key 文件当编码器读时返回 0，不误判");

                string enc8b = Path.Combine(pkDir, "qwen3vl_8b.safetensors");
                MakeSafetensors(enc8b,
                    "{\"model.language_model.embed_tokens.weight\":{\"dtype\":\"I8\",\"shape\":[151936,4096],\"data_offsets\":[0,0]}}");

                Check(PlatoKey.CheckPair(pkDir, enc4b, keyOk) == "", "2560 的 key + 2560 编码器配对通过");
                Check(PlatoKey.CheckPair(pkDir, enc8b, keyOk).IndexOf("不配对") >= 0, "2560 的 key + 4096 编码器被判不配对");
                Check(PlatoKey.CheckPair(pkDir, "", keyOk).IndexOf("必须配一个小编码器") >= 0, "只填 key 不填编码器被拦");
                Check(PlatoKey.CheckPair(pkDir, enc4b, "").Length == 0, "不填 key 时不做配对检查");
                Check(PlatoKey.CheckPair(pkDir, enc4b, keyBad).IndexOf("检查没过") >= 0, "有问题的 key 在开跑前被拦");

                // 目标维度：本地放一个 4608 的假 32B 编码器，验证是从文件读而不是写死 5120
                Check(PlatoKey.H3TargetHidden(pkDir) == 5120, "没有 32B 编码器时目标维度用 5120 兜底");
                string pkModels = Path.Combine(pkDir, "models");
                Directory.CreateDirectory(Path.Combine(pkModels, "text_encoders"));
                MakeSafetensors(Path.Combine(pkModels, "text_encoders", "qwen3vl_32b_probe.safetensors"),
                    "{\"model.embed_tokens.weight\":{\"dtype\":\"BF16\",\"shape\":[151936,4608],\"data_offsets\":[0,0]}}");
                Check(PlatoKey.H3TargetHidden(pkModels) == 4608, "本地有 32B 编码器时从它读目标维度");

                string keyT = Path.Combine(pkDir, "k_t4096.safetensors");
                MakeSafetensors(keyT,
                    "{\"weight\":{\"dtype\":\"F32\",\"shape\":[4096,2560],\"data_offsets\":[0,0]},"
                    + "\"mu_x\":{\"dtype\":\"F32\",\"shape\":[2560],\"data_offsets\":[0,0]},"
                    + "\"mu_y\":{\"dtype\":\"F32\",\"shape\":[4096],\"data_offsets\":[0,0]}}");
                Check(PlatoKey.CheckPair(pkModels, enc4b, keyT).IndexOf("目标维度不对") >= 0,
                    "目标维度和 32B 对不上时给出提示");

                // 视觉塔检测：qwen_3_4b（纯文本，维度同为 2560）配 4B 的 key，带参考图时会报
                // vision inputs provided but vision tower is not loaded
                string encText = Path.Combine(pkDir, "qwen_3_4b.safetensors");
                MakeSafetensors(encText,
                    "{\"model.language_model.embed_tokens.weight\":{\"dtype\":\"I8\",\"shape\":[151936,2560],\"data_offsets\":[0,0]},"
                    + "\"model.language_model.layers.0.mlp.down_proj.weight\":{\"dtype\":\"I8\",\"shape\":[2560,2560],\"data_offsets\":[0,0]}}");
                string encVl = Path.Combine(pkDir, "qwen3vl_4b.safetensors");
                MakeSafetensors(encVl,
                    "{\"model.language_model.embed_tokens.weight\":{\"dtype\":\"I8\",\"shape\":[151936,2560],\"data_offsets\":[0,0]},"
                    + "\"model.visual.blocks.0.attn.qkv.weight\":{\"dtype\":\"I8\",\"shape\":[3840,1280],\"data_offsets\":[0,0]}}");
                Check(!PlatoKey.HasVisionTower(encText), "纯文本 qwen_3_4b 判为没有视觉塔");
                Check(PlatoKey.HasVisionTower(encVl), "qwen3vl_4b 判为有视觉塔");
                Check(PlatoKey.VisionProblem(encText, keyOk).IndexOf("vision tower") >= 0,
                    "纯文本编码器 + 带 vision 的 key：带参考图会被拦");
                Check(PlatoKey.VisionProblem(encVl, keyOk) == "", "VL 编码器 + 带 vision 的 key：检查通过");

                // tela 只收 embed_tokens 为浮点的编码器；ComfyUI 那份 int8_convrot 会在 serve 启动时被拒
                string encBf16 = Path.Combine(pkDir, "qwen3vl_4b_bf16.safetensors");
                MakeSafetensors(encBf16,
                    "{\"model.embed_tokens.weight\":{\"dtype\":\"BF16\",\"shape\":[151936,2560],\"data_offsets\":[0,0]}}");
                Check(PlatoKey.EmbedDtype(encBf16) == "BF16", "能读出 embed_tokens 的 dtype");
                Check(PlatoKey.EmbedProblem(encBf16) == "", "embed 是 BF16 的编码器判为 tela 可用");
                Check(PlatoKey.EmbedProblem(encText).IndexOf("convrot") >= 0, "embed 是 INT8 的编码器被判 tela 不收");
            }
            finally { try { Directory.Delete(pkDir, true); } catch { } }

            // ---------- 放大预设：引擎认的名字 + 必备权重文件名 ----------
            MainForm.UpPreset up2 = MainForm.UpscalePreset(0);
            Check(up2.Engine == "relayvsr-x2", "放大 2× 用引擎认的名字 relayvsr-x2");
            Check(Array.IndexOf(up2.Dit, "relayvsr_x2_lightx2v_int8_convrot.safetensors") >= 0, "2× 认识 int8 DiT 文件名");
            Check(Array.IndexOf(up2.Vae, "relayvsr_flash_vae_x2_fp32.safetensors") >= 0, "2× 认识 Flash VAE 文件名");
            Check(MainForm.UpscalePreset(1).Engine == "relayvsr-x4", "4× 用 relayvsr-x4");
            Check(MainForm.UpscalePreset(2).Engine == "seedvr2-3b", "SeedVR2 3B 用 seedvr2-3b");
            Check(Array.IndexOf(MainForm.UpscalePreset(2).Vae, "ema_vae_fp16.safetensors") >= 0,
                "SeedVR2 认 ema_vae_fp16.safetensors");
            Check(MainForm.UpscalePreset(3).Engine == "seedvr2-7b", "SeedVR2 7B 用 seedvr2-7b");
            Check(MainForm.UpscalePreset(99).Engine == "relayvsr-x2", "未知选中项回落到 2×");

            // ---------- 模型目录打分：下了一半的空壳目录不能顶掉真目录 ----------
            string mdRoot = Path.Combine(Path.GetTempPath(), "tela_selftest_md_" + Guid.NewGuid().ToString("N"));
            try
            {
                string fake = Path.Combine(mdRoot, "empty", "diffusion_models");
                string real = Path.Combine(mdRoot, "real", "diffusion_models");
                Directory.CreateDirectory(fake);
                Directory.CreateDirectory(real);
                Directory.CreateDirectory(Path.Combine(mdRoot, "real", "vae"));
                MakeSizedFile(Path.Combine(fake, "half.safetensors"), 9L * 1024 * 1024);
                MakeSizedFile(Path.Combine(real, "big.safetensors"), 17L * 1024 * 1024);
                MakeSizedFile(Path.Combine(mdRoot, "real", "vae", "v.safetensors"), 17L * 1024 * 1024);
                Check(AppInfo.ModelDirScore(Path.Combine(mdRoot, "empty")) == 0, "只有几 MB 残包的空壳目录得 0 分");
                Check(AppInfo.ModelDirScore(Path.Combine(mdRoot, "real")) >= 2, "有真权重的目录得分更高");
                Check(AppInfo.ModelDirScore(Path.Combine(mdRoot, "nope")) == 0, "不存在的模型目录得 0 分");
            }
            finally { try { Directory.Delete(mdRoot, true); } catch { } }

            // ---------- 百万像素默认：生视频 1 MP / 生图 16 MP ----------
            Check(Core.DefaultMegapixels("ref2va") == 1.0, "生视频（Ref2VA）默认 1 MP");
            Check(Core.DefaultMegapixels("fl2va") == 1.0, "生视频（FL2VA）默认 1 MP");
            Check(Core.DefaultMegapixels("viggle") == 1.0, "生视频（Viggle）默认 1 MP");
            Check(Core.DefaultMegapixels("image") == 16.0, "生图默认 16 MP");
            Check(Core.DefaultMpVideo == 1.0 && Core.DefaultMpImage == 16.0, "常量值 1 / 16");

            // ---------- 审查修掉的几处回归 ----------
            Dictionary<string, object> jsonNested = Core.ParseJson("{\"shots\":[{\"a\":1}],\"ref\":[\"x\",\"y\"]}");
            Check(jsonNested != null && Core.ToObjectList(jsonNested["shots"]).Count == 1, "嵌套 JSON 数组（ArrayList）也能数出镜头");
            Check(jsonNested != null && Core.ToObjectList(jsonNested["ref"]).Count == 2, "\"ref\":[...] 数组能读出来");
            Check(Core.ToObjectList("not-an-array").Count == 0, "字符串不会被当数组读");
            Check(Core.ToObjectList(new object[] { 1, 2 }).Count == 2, "顶层 object[] 照常读");
            Check(Core.LooksLikeOom("CUDA out of memory") && Core.LooksLikeOom("显存不足"), "真正的 OOM 文案能认出来");
            Check(!Core.LooksLikeOom("内存上限 24159 MB（给系统留出余量）"), "普通“内存上限”提示不再误报 OOM");
            Check(!Core.LooksLikeOom("room zoom bloom"), "英文单词里的 oom 不再误报");
            Check(Core.UniquePath("rel_no_dir.mp4") == "rel_no_dir.mp4", "无目录的相对路径不崩");

            // ---------- 手机竖拍视频的旋转元数据 ----------
            int rotW = 1920, rotH = 1080;
            EnvFixer.ApplyVideoRotation(90, ref rotW, ref rotH);
            Check(rotW == 1080 && rotH == 1920, "视频旋转 90° 宽高对调");
            rotW = 832; rotH = 480;
            EnvFixer.ApplyVideoRotation(-90, ref rotW, ref rotH);
            Check(rotW == 480 && rotH == 832, "视频旋转 -90° 宽高对调");
            rotW = 832; rotH = 480;
            EnvFixer.ApplyVideoRotation(180, ref rotW, ref rotH);
            Check(rotW == 832 && rotH == 480, "视频旋转 180° 宽高不变");
            rotW = 832; rotH = 480;
            EnvFixer.ApplyVideoRotation(0, ref rotW, ref rotH);
            Check(rotW == 832 && rotH == 480, "没有旋转元数据时宽高不变");

            // ---------- nvidia-smi 新老输出都要能挑对 tela 包 ----------
            string pickWhy;
            Check(ModelDownloadForm.PickTelaAsset(
                "| NVIDIA-SMI 616.92   KMD Version: 616.92   CUDA UMD Version: 13.4 |", out pickWhy)
                == "tela-windows-x86_64-cu134.zip", "CUDA UMD Version: 13.4 选 cu134");
            Check(ModelDownloadForm.PickTelaAsset(
                "| NVIDIA-SMI 570.86   Driver Version: 570.86   CUDA Version: 12.8 |", out pickWhy)
                == "tela-windows-x86_64-cu128.zip", "CUDA Version: 12.8 选 cu128");
            Check(ModelDownloadForm.PickTelaAsset("no cuda info here", out pickWhy)
                == "tela-windows-x86_64-cu128.zip", "读不到版本时回退 cu128");

            // ---------- v0.7.2：界面设置的存取往返 ----------
            // 这是这次修复的核心：以前退出再开，配置全丢。现在必须能存进去、再读回来。
            string sfPath = StudioSettings.FilePath;
            string sfBackup = sfPath + ".selftest.bak";
            bool sfHad = File.Exists(sfPath);
            try
            {
                if (sfHad) File.Copy(sfPath, sfBackup, true);
                File.Delete(sfPath);

                StudioSettings.Set("selftest.text", "hello 配置");
                StudioSettings.Set("selftest.num", 42);
                StudioSettings.Set("selftest.flag", true);
                Check(StudioSettings.Save(), "设置能落盘");

                // 清掉内存缓存，模拟"重启"
                StudioSettings.Load();
                Check(StudioSettings.Get("selftest.text", "") == "hello 配置", "重启后字符串设置读得回来");
                Check(StudioSettings.GetInt("selftest.num", 0) == 42, "重启后整数设置读得回来");
                Check(StudioSettings.GetBool("selftest.flag", false), "重启后布尔设置读得回来");
                Check(StudioSettings.GetDouble("selftest.num", 0) == 42.0, "整数也能当小数读");

                // 坏文件不能让程序起不来
                File.WriteAllText(sfPath, "{ this is not json");
                StudioSettings.Load();
                Check(StudioSettings.Get("selftest.text", "fallback") == "fallback", "设置文件损坏时退回默认值，不抛异常");

                // 半截文件（模拟写到一半被强杀）
                File.WriteAllText(sfPath, "{\"a\":");
                StudioSettings.Load();
                Check(StudioSettings.Get("a", "fallback") == "fallback", "设置文件是半截 JSON 时也能退回默认值");
            }
            finally
            {
                try
                {
                    File.Delete(sfPath);
                    if (sfHad && File.Exists(sfBackup)) File.Move(sfBackup, sfPath);
                    else if (File.Exists(sfBackup)) File.Delete(sfBackup);
                }
                catch { }
                StudioSettings.Load();
            }

            // ---------- v0.7.3：引擎能力探测的三态判断 ----------
            // 探测失败（引擎没就绪 / 超时）必须算"没探出来"，不能算"不支持"，
            // 否则用户配好的 Plato Key 会被悄悄禁掉清空，8B 编码器配对就再也用不了。
            Check(Core.VersionAtLeast("0.5.20", "0.5.20"), "版本比较：0.5.20 ≥ 0.5.20");
            Check(Core.VersionAtLeast("0.5.21", "0.5.20"), "版本比较：0.5.21 ≥ 0.5.20");
            Check(!Core.VersionAtLeast("0.5.19", "0.5.20"), "版本比较：0.5.19 < 0.5.20");
            Check(!Core.VersionAtLeast("0.5.2", "0.5.20"), "版本比较：0.5.2 < 0.5.20（补丁号不能当小数比）");
            Check(!Core.VersionAtLeast("", "0.5.20"), "版本比较：读不到版本按不支持算");
            Check(Core.EngineFlagState("", "--plato-key") == -1, "引擎为空时判定为「没探出来」而不是「不支持」");
            Check(Core.EngineFlagState("E:\\不存在的路径\\tela.exe", "--plato-key") == -1,
                "引擎路径无效时判定为「没探出来」而不是「不支持」");

            Console.WriteLine("--------------------------------");
            Console.WriteLine("通过 " + pass + " 项，失败 " + fail + " 项");
            if (fail > 0)
            {
                foreach (string s in failures) Console.WriteLine("  - " + s);
                return 1;
            }
            return 0;
        }
        /// <summary>造一个只有头的 safetensors（自检用，不写权重数据）。</summary>
        static void MakeSafetensors(string path, string json)
        {
            byte[] buf = Encoding.UTF8.GetBytes(json);
            using (FileStream fs = new FileStream(path, FileMode.Create, FileAccess.Write))
            {
                fs.Write(BitConverter.GetBytes((ulong)buf.Length), 0, 8);
                fs.Write(buf, 0, buf.Length);
            }
        }

        /// <summary>造一个指定长度的空文件（自检用，测模型目录打分）。</summary>
        static void MakeSizedFile(string path, long bytes)
        {
            using (FileStream fs = new FileStream(path, FileMode.Create, FileAccess.Write))
                fs.SetLength(bytes);
        }

        /// <summary>造一份 tela doctor 结构（单测用，不依赖本机显卡）。</summary>
        static Dictionary<string, object> FakeDoctor(int cc, string support, long vramTotal, long ramTotal)
        {
            Dictionary<string, object> d = new Dictionary<string, object>();
            d["abi_version"] = 2;
            d["ok"] = true;

            Dictionary<string, object> gpu = new Dictionary<string, object>();
            gpu["name"] = "NVIDIA GeForce RTX Test";
            gpu["cc"] = cc;
            gpu["support"] = support;
            gpu["ok"] = true;
            gpu["driver_version"] = 13040;
            gpu["runtime_version"] = 12080;
            gpu["vram_total_mb"] = vramTotal;
            gpu["vram_free_mb"] = vramTotal - 1000;
            d["gpu"] = gpu;

            Dictionary<string, object> host = new Dictionary<string, object>();
            host["ram_total_mb"] = ramTotal;
            host["ram_avail_mb"] = ramTotal / 2;
            d["host"] = host;

            Dictionary<string, object> media = new Dictionary<string, object>();
            media["ffmpeg"] = true;
            media["ffprobe"] = true;
            d["media"] = media;

            Dictionary<string, object> m = new Dictionary<string, object>();
            m["text_encoder"] = true;
            m["video_vae_enc"] = true;
            m["video_vae_dec"] = true;
            m["audio_vae"] = true;
            m["image_vae"] = "minimax_h3_image_vae_fp16.safetensors";
            d["models"] = m;
            return d;
        }
    }
}
