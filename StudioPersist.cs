// StudioPersist.cs - v0.7.2：界面设置的读回与保存
//
// v0.7.1 的问题：高级选项里配好的文本编码器、Plato Key、显存上限等，退出再开全部回到默认值，
// 模型目录和 tela 路径也要重选。根因是程序里根本没有"把界面写回磁盘"的代码——所有控件都是
// BuildXxx() 里直接赋默认值，从来没有读过任何配置文件。
//
// 这里的做法（尽量少动原逻辑）：
//   1) 启动时：先读 data\studio-settings.json，把"模型目录 / tela 路径"先填回去，
//      再刷新资源（这样下拉列表是按用户自己的模型目录生成的），
//      最后把高级选项和常用生成参数逐项回填。
//   2) 运行中：主窗体 1 秒心跳比对一次界面快照，变了就落盘（秒级保存，不用手动点"保存"）。
//   3) 退出时：FormClosing 再强制存一次，防止最后一步改动没赶上心跳。
//
// 兼容性：文件不存在/损坏/字段缺失/指向的文件被删了，都退回默认值，不影响程序启动。
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Text;
using System.Windows.Forms;

namespace TelaStudio
{
    public partial class MainForm
    {
        bool settingsApplying = false;      // 正在回填，别让自动保存把默认值写回去
        string lastSettingsSnapshot = "";   // 上次落盘的界面快照，用来判断"有没有变"
        Label lblAdvSave;                   // 高级页底部的保存状态行
        Button btnAdvReset;                 // 高级页的「恢复默认」

        // 「用户主动改的」和「程序重置的」要分得清：
        // 用户把编码器手动选成「默认 32B」= 想清掉这项配置；
        // 程序换模型目录后把下拉重置 = 只想刷新列表，不该顺手把用户的配置抹了。
        bool encUserTouched = false, keyUserTouched = false;
        bool settingsSuppressTouch = false;

        // ==================== 启动：读回 ====================

        /// <summary>在 RefreshResources 之前调用：先把路径类设置填回输入框。</summary>
        void LoadSettingsOnStartup()
        {
            settingsApplying = true;
            try
            {
                StudioSettings.Load();
                string tela = StudioSettings.Get("tela_exe", "");
                if (tela.Length > 0 && txtTela != null) txtTela.Text = tela;
                string md = StudioSettings.Get("models_dir", "");
                if (md.Length > 0 && txtModels != null) txtModels.Text = md;
            }
            catch { }
            finally { settingsApplying = false; }

            // v0.7.3：后台先把引擎能力探出来。
            // 引擎首次启动要拉起 CUDA 运行时，冷启动可能要十几秒；放界面线程上会卡住，
            // 探出来缓存好，后面要用就不用等了。
            string warmExe = txtTela == null ? "" : txtTela.Text.Trim();
            if (warmExe.Length > 0)
                System.Threading.ThreadPool.QueueUserWorkItem(delegate
                {
                    try { Core.EngineHelp(warmExe); } catch { }
                });
        }

        /// <summary>在 RefreshResources 之后调用：下拉列表建好之后才能把选项对回去。</summary>
        void ApplySavedSettings()
        {
            settingsApplying = true;
            settingsSuppressTouch = true;
            try
            {
                ApplyAdvancedSettings();
                ApplyGenerationSettings();
            }
            catch { }
            finally { settingsSuppressTouch = false; settingsApplying = false; }
            lastSettingsSnapshot = BuildSettingsSnapshot();
            UpdateSaveStatus(StudioSettings.LastSaved);
            ScheduleDelayedRestore();
        }

        /// <summary>
        /// v0.7.3：启动后延迟再补一次回填。
        /// 引擎能力是异步探出来的，探明之前 Plato Key 下拉可能还停在"（不用）"上；
        /// 这一步等探测有结果后，把存的配置补回去。
        /// </summary>
        void ScheduleDelayedRestore()
        {
            string exe = txtTela == null ? "" : txtTela.Text.Trim();
            if (exe.Length == 0) return;
            string savedEnc = StudioSettings.Get("adv.text_encoder", "");
            string savedKey = StudioSettings.Get("adv.plato_key", "");
            if (savedEnc.Length == 0 && savedKey.Length == 0) return;
            System.Threading.ThreadPool.QueueUserWorkItem(delegate
            {
                try { System.Threading.Thread.Sleep(4000); } catch { }
                int ps = -1;
                try { ps = Core.EngineFlagState(exe, "--plato-key"); } catch { }
                if (ps == 0) return;      // 引擎确实不支持：保持原样，不动用户的配置
                try
                {
                    if (IsDisposed) return;
                    BeginInvoke(new Action(delegate { RestoreSavedSelections(savedEnc, savedKey); }));
                }
                catch { }
            });
        }

        /// <summary>把存的文本编码器 / Plato Key 补回下拉（只在当前停在占位项时才补）。</summary>
        void RestoreSavedSelections(string savedEnc, string savedKey)
        {
            try
            {
                settingsSuppressTouch = true;
                try
                {
                    if (cboTextEnc != null && cboTextEnc.SelectedIndex == 0 && savedEnc.Length > 0)
                        SelectPathItem(cboTextEnc, savedEnc);
                    if (cboPlatoKey != null && cboPlatoKey.SelectedIndex == 0 && savedKey.Length > 0)
                        SelectPathItem(cboPlatoKey, savedKey);
                }
                finally { settingsSuppressTouch = false; }
                lastSettingsSnapshot = BuildSettingsSnapshot();
                UpdateSaveStatus(StudioSettings.LastSaved);
                Log("已按保存的配置补回文本编码器 / Plato Key");
            }
            catch { }
        }

        void ApplyAdvancedSettings()
        {
            // 文本编码器 / Plato Key：存的是完整路径。下拉里没有但文件还在，就补进下拉再选。
            SelectPathItemLogged(cboTextEnc, StudioSettings.Get("adv.text_encoder", ""), "文本编码器");
            SelectPathItemLogged(cboPlatoKey, StudioSettings.Get("adv.plato_key", ""), "Plato Key");

            if (numGpuLimit != null)
            {
                int v = StudioSettings.GetInt("adv.gpu_limit", 0);
                if (v >= numGpuLimit.Minimum && v <= numGpuLimit.Maximum) numGpuLimit.Value = v;
            }
            if (chkSwigluOff != null) chkSwigluOff.Checked = StudioSettings.GetBool("adv.swiglu", chkSwigluOff.Checked);
            if (cboSparkReblock != null) SetIndex(cboSparkReblock, StudioSettings.GetInt("adv.spark_reblock", cboSparkReblock.SelectedIndex));
            if (cboStepCache != null) SetIndex(cboStepCache, StudioSettings.GetInt("adv.step_cache", cboStepCache.SelectedIndex));
            if (numStepThresh != null)
            {
                double d = StudioSettings.GetDouble("adv.step_thresh", (double)numStepThresh.Value);
                decimal nd = (decimal)d;
                if (nd < numStepThresh.Minimum) nd = numStepThresh.Minimum;
                if (nd > numStepThresh.Maximum) nd = numStepThresh.Maximum;
                numStepThresh.Value = nd;
            }
            if (cboRefScale != null) SetIndex(cboRefScale, StudioSettings.GetInt("adv.ref_scale", cboRefScale.SelectedIndex));
            if (chkPromptOnly != null) chkPromptOnly.Checked = StudioSettings.GetBool("adv.prompt_only", chkPromptOnly.Checked);
            if (txtPins != null) txtPins.Text = StudioSettings.Get("adv.pins", txtPins.Text);
            if (txtAudioWin != null) txtAudioWin.Text = StudioSettings.Get("adv.audio_win", txtAudioWin.Text);
            if (cboPixFmt != null) SetIndex(cboPixFmt, StudioSettings.GetInt("adv.pix_fmt", cboPixFmt.SelectedIndex));
            if (txtNameTemplate != null) txtNameTemplate.Text = StudioSettings.Get("adv.name_tpl", txtNameTemplate.Text);
        }

        void ApplyGenerationSettings()
        {
            // 模型 / LoRA：下拉里存的是文件名，按名字对回去
            SelectNameItem(cboCkpt, StudioSettings.Get("gen.ckpt", ""));
            SelectNameItem(cboLora, StudioSettings.Get("gen.lora", ""));

            // 质量档先设：它会连带改采样器/步数/CFG，后面再按存的值覆盖回来
            if (cboQuality != null) SetIndex(cboQuality, StudioSettings.GetInt("gen.quality", cboQuality.SelectedIndex));
            if (cboSampler != null) SetIndex(cboSampler, StudioSettings.GetInt("gen.sampler", cboSampler.SelectedIndex));
            SetNum(numSteps, StudioSettings.GetInt("gen.steps", numSteps == null ? 0 : (int)numSteps.Value));
            SetNum(numCfg, (int)StudioSettings.GetDouble("gen.cfg", numCfg == null ? 0 : (double)numCfg.Value));
            SetNum(numCrf, StudioSettings.GetInt("gen.crf", numCrf == null ? 0 : (int)numCrf.Value));
            if (numSeed != null && numSeed.Minimum < 0) SetNum(numSeed, StudioSettings.GetInt("gen.seed", (int)numSeed.Value));
            // 时长单位就是"秒"（numSec 两位小数），别再乘 100
            SetNumDec(numSec, (decimal)StudioSettings.GetDouble("gen.sec", numSec == null ? 0 : (double)numSec.Value));
            if (numSec != null) numSec.Value = Math.Round(numSec.Value / 0.25m) * 0.25m;   // 对齐到 0.25 秒
            SetNum(numVram, StudioSettings.GetInt("gen.vram", numVram == null ? 0 : (int)numVram.Value));
            SetNum(numRamLimit, StudioSettings.GetInt("gen.ram", numRamLimit == null ? 0 : (int)numRamLimit.Value));
            if (cboRefCache != null) SetIndex(cboRefCache, StudioSettings.GetInt("gen.ref_cache", cboRefCache.SelectedIndex));
            if (chkWide != null) chkWide.Checked = StudioSettings.GetBool("gen.wide", chkWide.Checked);
            SetNum(numWinFrames, StudioSettings.GetInt("gen.win_frames", numWinFrames == null ? 0 : (int)numWinFrames.Value));
            SetNum(numWinOverlap, StudioSettings.GetInt("gen.win_overlap", numWinOverlap == null ? 0 : (int)numWinOverlap.Value));
            if (cboWinBlend != null) SetIndex(cboWinBlend, StudioSettings.GetInt("gen.win_blend", cboWinBlend.SelectedIndex));
            if (chkAspectRef != null) chkAspectRef.Checked = StudioSettings.GetBool("gen.aspect_ref", chkAspectRef.Checked);
            if (chkAspectFL != null) chkAspectFL.Checked = StudioSettings.GetBool("gen.aspect_fl", chkAspectFL.Checked);
            if (chkAspectImgEdit != null) chkAspectImgEdit.Checked = StudioSettings.GetBool("gen.aspect_img", chkAspectImgEdit.Checked);
            if (chkAspectVig != null) chkAspectVig.Checked = StudioSettings.GetBool("gen.aspect_vig", chkAspectVig.Checked);
            if (numKeyUntil != null) SetNumDec(numKeyUntil, (decimal)StudioSettings.GetDouble("gen.key_until", (double)numKeyUntil.Value));

            // 分辨率：先宽高比，再像素量（像素量会重算宽高）
            if (cboAspect != null) SetIndex(cboAspect, StudioSettings.GetInt("gen.aspect", cboAspect.SelectedIndex));
            if (numMP != null)
            {
                double mp = StudioSettings.GetDouble("gen.mp", (double)numMP.Value);
                if (mp > 0.01 && mp < 64) numMP.Value = (decimal)mp;
            }
            mpVideo = (decimal)StudioSettings.GetDouble("gen.mp_video", (double)mpVideo);
            mpImage = (decimal)StudioSettings.GetDouble("gen.mp_image", (double)mpImage);
            // 宽高比变了但像素量没变时不会触发 ValueChanged，这里手动重算一次，宽高才跟得上一致
            ApplyAspectChoice();

            // 多 LoRA（第 2~5 个）
            string ex = StudioSettings.Get("gen.extra_loras", "");
            if (ex.Length > 0)
            {
                List<LoraPick> list = new List<LoraPick>();
                string[] parts = ex.Split('|');
                foreach (string p in parts)
                {
                    if (p.Trim().Length == 0) continue;
                    string[] kv = p.Split('@');
                    if (kv.Length < 2) continue;
                    double st = 1.0;
                    try { st = double.Parse(kv[1], CultureInfo.InvariantCulture); } catch { }
                    list.Add(new LoraPick(kv[0], st));
                }
                extraLoras = list;
                RefreshLoraHint();
            }
        }

        // ==================== 运行中：自动保存 ====================

        /// <summary>心跳里调：界面变了就落盘。变了才写，稳态下不产生磁盘写入。</summary>
        void SaveSettingsIfChanged()
        {
            if (settingsApplying) return;
            string snap;
            try { snap = BuildSettingsSnapshot(); }
            catch { return; }
            if (snap == lastSettingsSnapshot) return;
            SaveSettingsNow();
        }

        /// <summary>强制保存一次（退出时、心跳触发时都走这里）。</summary>
        void SaveSettingsNow()
        {
            try
            {
                CollectSettings();
                bool ok = StudioSettings.Save();
                lastSettingsSnapshot = BuildSettingsSnapshot();
                UpdateSaveStatus(ok ? StudioSettings.LastSaved : DateTime.MinValue);
            }
            catch { }
        }

        /// <summary>把界面上的值收进 StudioSettings（还没落盘）。</summary>
        void CollectSettings()
        {
            if (txtTela != null) StudioSettings.Set("tela_exe", txtTela.Text.Trim());
            if (txtModels != null) StudioSettings.Set("models_dir", txtModels.Text.Trim());

            StudioSettings.Set("adv.text_encoder", EffectiveTextEncoder());
            StudioSettings.Set("adv.plato_key", EffectivePlatoKey());
            if (numGpuLimit != null) StudioSettings.Set("adv.gpu_limit", (int)numGpuLimit.Value);
            if (chkSwigluOff != null) StudioSettings.Set("adv.swiglu", chkSwigluOff.Checked);
            if (cboSparkReblock != null) StudioSettings.Set("adv.spark_reblock", cboSparkReblock.SelectedIndex);
            if (cboStepCache != null) StudioSettings.Set("adv.step_cache", cboStepCache.SelectedIndex);
            if (numStepThresh != null) StudioSettings.Set("adv.step_thresh", (double)numStepThresh.Value);
            if (cboRefScale != null) StudioSettings.Set("adv.ref_scale", cboRefScale.SelectedIndex);
            if (chkPromptOnly != null) StudioSettings.Set("adv.prompt_only", chkPromptOnly.Checked);
            if (txtPins != null) StudioSettings.Set("adv.pins", txtPins.Text.Trim());
            if (txtAudioWin != null) StudioSettings.Set("adv.audio_win", txtAudioWin.Text.Trim());
            if (cboPixFmt != null) StudioSettings.Set("adv.pix_fmt", cboPixFmt.SelectedIndex);
            if (txtNameTemplate != null) StudioSettings.Set("adv.name_tpl", txtNameTemplate.Text);

            StudioSettings.Set("gen.ckpt", Sel(cboCkpt));
            StudioSettings.Set("gen.lora", Sel(cboLora));
            if (cboQuality != null) StudioSettings.Set("gen.quality", cboQuality.SelectedIndex);
            if (cboSampler != null) StudioSettings.Set("gen.sampler", cboSampler.SelectedIndex);
            if (numSteps != null) StudioSettings.Set("gen.steps", (int)numSteps.Value);
            if (numCfg != null) StudioSettings.Set("gen.cfg", (double)numCfg.Value);
            if (numCrf != null) StudioSettings.Set("gen.crf", (int)numCrf.Value);
            if (numSeed != null) StudioSettings.Set("gen.seed", (int)numSeed.Value);
            if (numSec != null) StudioSettings.Set("gen.sec", (double)numSec.Value);
            if (numVram != null) StudioSettings.Set("gen.vram", (int)numVram.Value);
            if (numRamLimit != null) StudioSettings.Set("gen.ram", (int)numRamLimit.Value);
            if (cboRefCache != null) StudioSettings.Set("gen.ref_cache", cboRefCache.SelectedIndex);
            if (chkWide != null) StudioSettings.Set("gen.wide", chkWide.Checked);
            if (numWinFrames != null) StudioSettings.Set("gen.win_frames", (int)numWinFrames.Value);
            if (numWinOverlap != null) StudioSettings.Set("gen.win_overlap", (int)numWinOverlap.Value);
            if (cboWinBlend != null) StudioSettings.Set("gen.win_blend", cboWinBlend.SelectedIndex);
            if (chkAspectRef != null) StudioSettings.Set("gen.aspect_ref", chkAspectRef.Checked);
            if (chkAspectFL != null) StudioSettings.Set("gen.aspect_fl", chkAspectFL.Checked);
            if (chkAspectImgEdit != null) StudioSettings.Set("gen.aspect_img", chkAspectImgEdit.Checked);
            if (chkAspectVig != null) StudioSettings.Set("gen.aspect_vig", chkAspectVig.Checked);
            if (numKeyUntil != null) StudioSettings.Set("gen.key_until", (double)numKeyUntil.Value);
            if (cboAspect != null) StudioSettings.Set("gen.aspect", cboAspect.SelectedIndex);
            if (numMP != null) StudioSettings.Set("gen.mp", (double)numMP.Value);
            StudioSettings.Set("gen.mp_video", (double)mpVideo);
            StudioSettings.Set("gen.mp_image", (double)mpImage);

            List<string> ex = new List<string>();
            foreach (LoraPick lp in extraLoras)
            {
                if (lp == null || lp.IsEmpty) continue;
                ex.Add(lp.Name + "@" + lp.Strength.ToString("R", CultureInfo.InvariantCulture));
            }
            StudioSettings.Set("gen.extra_loras", string.Join("|", ex.ToArray()));
        }

        /// <summary>界面快照：用来判断设置有没有变。</summary>
        string BuildSettingsSnapshot()
        {
            StringBuilder sb = new StringBuilder();
            sb.Append("tela=").Append(txtTela == null ? "" : txtTela.Text).Append('\n');
            sb.Append("models=").Append(txtModels == null ? "" : txtModels.Text).Append('\n');
            sb.Append("enc=").Append(EffectiveTextEncoder()).Append('\n');
            sb.Append("key=").Append(EffectivePlatoKey()).Append('\n');
            sb.Append("gpulim=").Append(numGpuLimit == null ? "" : numGpuLimit.Value.ToString(CultureInfo.InvariantCulture)).Append('\n');
            sb.Append("swiglu=").Append(chkSwigluOff == null ? "" : chkSwigluOff.Checked.ToString()).Append('\n');
            sb.Append("spark=").Append(cboSparkReblock == null ? "" : cboSparkReblock.SelectedIndex.ToString()).Append('\n');
            sb.Append("stepc=").Append(cboStepCache == null ? "" : cboStepCache.SelectedIndex.ToString()).Append('\n');
            sb.Append("thresh=").Append(numStepThresh == null ? "" : numStepThresh.Value.ToString(CultureInfo.InvariantCulture)).Append('\n');
            sb.Append("refscale=").Append(cboRefScale == null ? "" : cboRefScale.SelectedIndex.ToString()).Append('\n');
            sb.Append("promptonly=").Append(chkPromptOnly == null ? "" : chkPromptOnly.Checked.ToString()).Append('\n');
            sb.Append("pins=").Append(txtPins == null ? "" : txtPins.Text).Append('\n');
            sb.Append("awin=").Append(txtAudioWin == null ? "" : txtAudioWin.Text).Append('\n');
            sb.Append("pixfmt=").Append(cboPixFmt == null ? "" : cboPixFmt.SelectedIndex.ToString()).Append('\n');
            sb.Append("nametpl=").Append(txtNameTemplate == null ? "" : txtNameTemplate.Text).Append('\n');
            sb.Append("ckpt=").Append(Sel(cboCkpt)).Append('\n');
            sb.Append("lora=").Append(Sel(cboLora)).Append('\n');
            sb.Append("quality=").Append(cboQuality == null ? "" : cboQuality.SelectedIndex.ToString()).Append('\n');
            sb.Append("sampler=").Append(cboSampler == null ? "" : cboSampler.SelectedIndex.ToString()).Append('\n');
            sb.Append("steps=").Append(numSteps == null ? "" : numSteps.Value.ToString(CultureInfo.InvariantCulture)).Append('\n');
            sb.Append("cfg=").Append(numCfg == null ? "" : numCfg.Value.ToString(CultureInfo.InvariantCulture)).Append('\n');
            sb.Append("crf=").Append(numCrf == null ? "" : numCrf.Value.ToString(CultureInfo.InvariantCulture)).Append('\n');
            sb.Append("seed=").Append(numSeed == null ? "" : numSeed.Value.ToString(CultureInfo.InvariantCulture)).Append('\n');
            sb.Append("sec=").Append(numSec == null ? "" : numSec.Value.ToString(CultureInfo.InvariantCulture)).Append('\n');
            sb.Append("vram=").Append(numVram == null ? "" : numVram.Value.ToString(CultureInfo.InvariantCulture)).Append('\n');
            sb.Append("ram=").Append(numRamLimit == null ? "" : numRamLimit.Value.ToString(CultureInfo.InvariantCulture)).Append('\n');
            sb.Append("refcache=").Append(cboRefCache == null ? "" : cboRefCache.SelectedIndex.ToString()).Append('\n');
            sb.Append("wide=").Append(chkWide == null ? "" : chkWide.Checked.ToString()).Append('\n');
            sb.Append("winf=").Append(numWinFrames == null ? "" : numWinFrames.Value.ToString(CultureInfo.InvariantCulture)).Append('\n');
            sb.Append("wino=").Append(numWinOverlap == null ? "" : numWinOverlap.Value.ToString(CultureInfo.InvariantCulture)).Append('\n');
            sb.Append("winb=").Append(cboWinBlend == null ? "" : cboWinBlend.SelectedIndex.ToString()).Append('\n');
            sb.Append("areff=").Append(chkAspectRef == null ? "" : chkAspectRef.Checked.ToString()).Append('\n');
            sb.Append("afl=").Append(chkAspectFL == null ? "" : chkAspectFL.Checked.ToString()).Append('\n');
            sb.Append("aimg=").Append(chkAspectImgEdit == null ? "" : chkAspectImgEdit.Checked.ToString()).Append('\n');
            sb.Append("avig=").Append(chkAspectVig == null ? "" : chkAspectVig.Checked.ToString()).Append('\n');
            sb.Append("keyuntil=").Append(numKeyUntil == null ? "" : numKeyUntil.Value.ToString(CultureInfo.InvariantCulture)).Append('\n');
            sb.Append("aspect=").Append(cboAspect == null ? "" : cboAspect.SelectedIndex.ToString()).Append('\n');
            sb.Append("mp=").Append(numMP == null ? "" : numMP.Value.ToString(CultureInfo.InvariantCulture)).Append('\n');
            List<string> ex = new List<string>();
            foreach (LoraPick lp in extraLoras)
            {
                if (lp == null || lp.IsEmpty) continue;
                ex.Add(lp.Name + "@" + lp.Strength.ToString("R", CultureInfo.InvariantCulture));
            }
            sb.Append("exloras=").Append(string.Join("|", ex.ToArray()));
            return sb.ToString();
        }

        // ==================== 界面上的提示 ====================

        /// <summary>高级页底部的状态行：告诉用户配置存在哪、什么时候存的。</summary>
        void UpdateSaveStatus(DateTime when)
        {
            if (lblAdvSave == null) return;
            string p = "";
            try { p = StudioSettings.FilePath; } catch { }
            if (when == DateTime.MinValue)
                lblAdvSave.Text = "设置自动保存：" + p;
            else
                lblAdvSave.Text = "设置已自动保存 " + when.ToString("HH:mm:ss") + "　→　" + p;
            lblAdvSave.ForeColor = when == DateTime.MinValue ? Color.Gray : Color.FromArgb(20, 110, 60);
        }

        /// <summary>高级页「恢复默认」：把高级选项按出厂值复位（模型目录和 tela 路径不动）。</summary>
        void ResetAdvancedDefaults()
        {
            if (MessageBox.Show(this, "把「高级选项」恢复成默认？（模型目录和 tela 路径不受影响）", "恢复默认",
                MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
            settingsApplying = true;
            settingsSuppressTouch = true;
            try
            {
                if (cboTextEnc != null) cboTextEnc.SelectedIndex = 0;
                if (cboPlatoKey != null) cboPlatoKey.SelectedIndex = 0;
                if (numGpuLimit != null) numGpuLimit.Value = 0;
                if (chkSwigluOff != null) chkSwigluOff.Checked = false;
                if (cboSparkReblock != null) cboSparkReblock.SelectedIndex = 0;
                if (cboStepCache != null) cboStepCache.SelectedIndex = 0;
                if (numStepThresh != null) numStepThresh.Value = 0.30m;
                if (cboRefScale != null) cboRefScale.SelectedIndex = 0;
                if (chkPromptOnly != null) chkPromptOnly.Checked = false;
                if (txtPins != null) txtPins.Text = "";
                if (txtAudioWin != null) txtAudioWin.Text = "";
                if (cboPixFmt != null) cboPixFmt.SelectedIndex = 0;
                if (txtNameTemplate != null) txtNameTemplate.Text = "";
            }
            finally { settingsSuppressTouch = false; settingsApplying = false; }
            encUserTouched = true;    // 用户主动恢复默认：编码器和 key 就是不要了
            keyUserTouched = true;
            SaveSettingsNow();
            Log("高级选项已恢复默认");
        }

        // ==================== 小工具 ====================

        static string Sel(ComboBox c)
        {
            if (c == null || c.SelectedItem == null) return "";
            return c.SelectedItem.ToString();
        }

        /// <summary>下拉里现在这个文本编码器的"有效值"：空/占位项时看用户是不是主动改成默认的。</summary>
        string EffectiveTextEncoder()
        {
            string cur = Sel(cboTextEnc);
            if (cur.Length > 0 && !IsPlaceholder(cur)) return cur;
            if (encUserTouched) return "";                    // 用户主动选了「默认 32B」→ 清掉这项配置
            string old = StudioSettings.Get("adv.text_encoder", "");
            if (old.Length > 0) { try { if (File.Exists(old)) return old; } catch { } }
            return "";
        }

        /// <summary>下拉里现在这个 Plato Key 的"有效值"。</summary>
        string EffectivePlatoKey()
        {
            string cur = Sel(cboPlatoKey);
            if (cur.Length > 0 && !IsPlaceholder(cur)) return cur;
            if (keyUserTouched) return "";                    // 用户主动选了「不用」→ 清掉这项配置
            string old = StudioSettings.Get("adv.plato_key", "");
            if (old.Length > 0) { try { if (File.Exists(old)) return old; } catch { } }
            return "";
        }

        /// <summary>「（默认 32B，25.6 GB）」「（不用）」「（这个引擎不支持）」这类占位项不是真实路径。</summary>
        static bool IsPlaceholder(string s)
        {
            return s != null && s.Length > 0 && s.StartsWith("（");
        }

        /// <summary>用户在界面上动了文本编码器下拉。</summary>
        void MarkEncTouched()
        {
            if (!settingsSuppressTouch) encUserTouched = true;
        }

        /// <summary>用户在界面上动了 Plato Key 下拉。</summary>
        void MarkKeyTouched()
        {
            if (!settingsSuppressTouch) keyUserTouched = true;
        }

        static void SetIndex(ComboBox c, int i)
        {
            if (c == null) return;
            if (i < 0 || i >= c.Items.Count) return;
            c.SelectedIndex = i;
        }

        static void SetNum(NumericUpDown n, int v)
        {
            if (n == null) return;
            decimal d = v;
            if (d < n.Minimum) d = n.Minimum;
            if (d > n.Maximum) d = n.Maximum;
            n.Value = d;
        }

        /// <summary>带小数的数值框（时长、音频锁定窗口这类）。</summary>
        static void SetNumDec(NumericUpDown n, decimal v)
        {
            if (n == null) return;
            if (v < n.Minimum) v = n.Minimum;
            if (v > n.Maximum) v = n.Maximum;
            n.Value = v;
        }

        /// <summary>按完整路径选下拉项；下拉里没有但文件还在，就补进去再选（用户手动「浏览…」选的编码器也能记住）。</summary>
        static bool SelectPathItem(ComboBox c, string path)
        {
            if (c == null || path == null || path.Length == 0) return false;
            for (int i = 0; i < c.Items.Count; i++)
            {
                string s = c.Items[i] == null ? "" : c.Items[i].ToString();
                if (string.Equals(s, path, StringComparison.OrdinalIgnoreCase)) { c.SelectedIndex = i; return true; }
            }
            try { if (File.Exists(path)) c.Items.Add(path); } catch { }
            for (int i = 0; i < c.Items.Count; i++)
            {
                string s = c.Items[i] == null ? "" : c.Items[i].ToString();
                if (string.Equals(s, path, StringComparison.OrdinalIgnoreCase)) { c.SelectedIndex = i; return true; }
            }
            return false;
        }

        /// <summary>回填下拉并记一笔日志：回填不上时要让人看得见，别悄悄丢配置。</summary>
        bool SelectPathItemLogged(ComboBox c, string path, string what)
        {
            bool ok = SelectPathItem(c, path);
            if (!ok && path != null && path.Length > 0)
                Log("没能回填" + what + "：" + Path.GetFileName(path));
            else if (ok)
                Log("已回填" + what + "：" + Path.GetFileName(path));
            return ok;
        }

        /// <summary>按文件名选下拉项（模型/LoRA 下拉里存的是文件名）。</summary>
        static void SelectNameItem(ComboBox c, string name)
        {
            if (c == null || name == null || name.Length == 0) return;
            for (int i = 0; i < c.Items.Count; i++)
            {
                string s = c.Items[i] == null ? "" : c.Items[i].ToString();
                if (string.Equals(s, name, StringComparison.OrdinalIgnoreCase)) { c.SelectedIndex = i; return; }
            }
        }
    }
}
