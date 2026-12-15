// StudioShell.cs - v0.5.0 外壳：左侧导航 / 右侧广告位 / 放大·控制·高级三个新页
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Threading;
using System.Windows.Forms;

namespace TelaStudio
{
    public partial class MainForm
    {
        // 左侧导航
        Panel navPanel;
        readonly List<Button> navBtns = new List<Button>();
        readonly List<TabPage> navPages = new List<TabPage>();
        Label lblNavVer, lblNavEngine, lblNavCuda, lblNavEnv;

        // 右侧广告位
        Panel adPanel;

        // 新页签
        TabPage tabUpscale, tabControl, tabAdv;

        // 高级页控件
        ComboBox cboTextEnc, cboPlatoKey, cboStepCache, cboRefScale, cboPixFmt, cboSparkReblock;
        NumericUpDown numGpuLimit, numStepThresh;
        CheckBox chkSwigluOff, chkPromptOnly;
        TextBox txtPins, txtAudioWin, txtNameTemplate;
        Label lblAdvEngine;

        // 控制页控件
        CheckBox chkCtrlOn;
        ComboBox cboControlModel;
        TextBox txtControlPath;
        NumericUpDown numCtrlStrength, numCtrlStart, numCtrlEnd;

        // 放大页控件
        TextBox txtUpscaleIn, txtUpscaleOut;
        ComboBox cboUpscaler;
        CheckBox chkUpDetail;
        NumericUpDown numUpInterval;
        Button btnUpscaleStart;
        Label lblUpHint;

        static readonly Color NavBg = Color.FromArgb(17, 21, 25);
        static readonly Color NavFg = Color.FromArgb(196, 208, 214);
        static readonly Color NavSel = Color.FromArgb(22, 130, 110);

        // ---------------- 左侧导航 ----------------

        void BuildNav()
        {
            navPanel = new SmokeSurface();
            navPanel.SetBounds(10, 74, 168, 780);
            navPanel.BackColor = NavBg;
            navPanel.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Bottom;
            Controls.Add(navPanel);

            string[] names = new string[] {
                "多模态参考 Ref2VA", "首尾帧 FL2VA", "AI 生图", "视频改写 Viggle",
                "放大 Upscale", "控制 ControlNet", "分镜 Storyboard", "高级选项"
            };
            string[] icons = new string[] { "◈", "▣", "✎", "▤", "⤢", "⌗", "☰", "⚙" };
            // 导航顺序 ≠ TabPages 顺序（局部重绘隐藏、新页随后追加），必须按页对象绑定
            navPages.Clear();
            navPages.Add(tabRef);
            navPages.Add(tabFL);
            navPages.Add(tabImg);
            navPages.Add(tabViggle);
            navPages.Add(tabUpscale);
            navPages.Add(tabControl);
            navPages.Add(tabBoard);
            navPages.Add(tabAdv);
            for (int i = 0; i < names.Length; i++)
            {
                int idx = i;
                Button b = new Button();
                b.Text = names[i];
                b.TextAlign = ContentAlignment.MiddleLeft;
                b.Padding = new Padding(14, 0, 4, 0);
                b.FlatStyle = FlatStyle.Flat;
                b.FlatAppearance.BorderSize = 0;
                b.SetBounds(0, 6 + i * 44, 168, 40);
                b.BackColor = NavBg;
                b.ForeColor = NavFg;
                b.Font = new Font("Microsoft YaHei UI", 9.5f, FontStyle.Bold);
                b.Cursor = Cursors.Hand;
                b.Tag = "nav";
                b.Click += delegate { SelectNav(idx); };
                navPanel.Controls.Add(b);
                navBtns.Add(b);
            }

            // 版本/环境：统一放导航底部，粉丝对不上版本时看这里
            lblNavVer = new Label();
            lblNavVer.ForeColor = Color.FromArgb(190, 206, 214);
            lblNavVer.SetBounds(12, 612, 150, 18);
            navPanel.Controls.Add(lblNavVer);

            lblNavEngine = new Label();
            lblNavEngine.ForeColor = Color.FromArgb(150, 170, 176);
            lblNavEngine.SetBounds(12, 632, 150, 18);
            navPanel.Controls.Add(lblNavEngine);

            lblNavCuda = new Label();
            lblNavCuda.ForeColor = Color.FromArgb(150, 170, 176);
            lblNavCuda.SetBounds(12, 652, 150, 18);
            navPanel.Controls.Add(lblNavCuda);

            lblNavEnv = new Label();
            lblNavEnv.ForeColor = Color.FromArgb(150, 200, 170);
            lblNavEnv.SetBounds(12, 680, 150, 34);
            navPanel.Controls.Add(lblNavEnv);

            UpdateNavVersionText();
        }

        /// <summary>导航底部的版本说明：本程序版本 + 当前引擎实际版本 + cu 构建。</summary>
        void UpdateNavVersionText()
        {
            if (lblNavVer == null) return;
            lblNavVer.Text = "tela-Studio v" + AppInfo.Version;
            string exe = txtTela == null ? "" : (txtTela.Text ?? "").Trim();
            string ver = Core.TelaVersion(exe);
            lblNavEngine.Text = ver.Length > 0 ? "引擎 tela " + ver : "引擎 未检测";
            string cu = Core.EngineCudaVariant(exe);
            lblNavCuda.Text = cu.Length > 0 ? cu + " 构建" : "cu128 / cu134";
            lblNavCuda.ForeColor = cu.Length > 0 ? Color.FromArgb(150, 200, 180) : Color.FromArgb(180, 160, 120);

            if (lblNavEnv != null)
            {
                string env;
                Color c = Color.FromArgb(150, 200, 170);
                if (envReport == null) { env = "环境 检测中…"; c = Color.FromArgb(170, 170, 150); }
                else if (envReport.HasFatal) { env = "环境 × 有缺失"; c = Color.FromArgb(255, 150, 150); }
                else if (envReport.WarnCount > 0) { env = "环境 ! " + envReport.WarnCount + " 项注意"; c = Color.FromArgb(255, 210, 120); }
                else env = "环境 √ 正常";
                lblNavEnv.Text = env + Environment.NewLine + "适配 tela ≥ " + AppInfo.EngineMin;
                lblNavEnv.ForeColor = c;
            }
        }

        void SelectNav(int idx)
        {
            if (idx < 0 || idx >= navPages.Count) return;
            if (!tabs.TabPages.Contains(navPages[idx])) return;
            tabs.SelectedTab = navPages[idx];
        }

        void HighlightNav()
        {
            if (tabs == null || navBtns.Count == 0) return;
            TabPage cur = tabs.SelectedTab;
            for (int i = 0; i < navBtns.Count && i < navPages.Count; i++)
            {
                bool on = (navPages[i] == cur);
                navBtns[i].BackColor = on ? NavSel : NavBg;
                navBtns[i].ForeColor = on ? Color.White : NavFg;
                navBtns[i].Invalidate();
            }
        }

        // ---------------- 右侧广告位 ----------------

        class AdItem
        {
            public string Label, Mono, Url;
            public Color Ring;
        }

        readonly List<AdItem> ads = new List<AdItem>();
        int adHover = -1;
        int adTop = 36;
        int adStep = 92;

        void BuildAds()
        {
            adPanel = new SmokeSurface();
            adPanel.SetBounds(ClientSize.Width - 128, 74, 118, 780);
            adPanel.BackColor = NavBg;
            adPanel.Anchor = AnchorStyles.Top | AnchorStyles.Right | AnchorStyles.Bottom;
            Controls.Add(adPanel);

            ads.Clear();
            ads.Add(new AdItem { Label = "油管\n大圣Ai自习室", Mono = "YT", Ring = Color.FromArgb(255, 60, 60),
                Url = "https://www.youtube.com/@%E5%A4%A7%E5%9C%A3Ai%E8%87%AA%E4%B9%A0%E5%AE%A4" });
            ads.Add(new AdItem { Label = "B站\n大圣Ai", Mono = "B", Ring = Color.FromArgb(80, 190, 255),
                Url = "https://space.bilibili.com/2083795366" });
            ads.Add(new AdItem { Label = "GitHub\n源码仓库", Mono = "GH", Ring = Color.FromArgb(220, 220, 220),
                Url = "https://github.com/dsAI-Q/h3-tela-Studio" });
            ads.Add(new AdItem { Label = "RH 中国站\n邀请码", Mono = "CN", Ring = Color.FromArgb(255, 150, 60),
                Url = "https://www.runninghub.cn?inviteCode=cn-v1038" });
            ads.Add(new AdItem { Label = "RH AI 站\n邀请码", Mono = "AI", Ring = Color.FromArgb(255, 120, 90),
                Url = "https://www.runninghub.ai?inviteCode=rh-v1079" });
            ads.Add(new AdItem { Label = "腾讯文档\n团队空间", Mono = "QQ", Ring = Color.FromArgb(90, 200, 255),
                Url = "https://docs.qq.com/doc/DSk1wV1pzRFpqYVNB?no_promotion=1&is_blank_or_template=blank" });
            ads.Add(new AdItem { Label = "大圣Ai\n播客", Mono = "播", Ring = Color.FromArgb(180, 140, 255),
                Url = "https://dashengai.net/" });

            // 整列由面板自己画：不再给每个圆钮一个子控件，圆外就不会出现方形底
            adPanel.Paint += AdPanelPaint;
            adPanel.MouseMove += delegate(object s, MouseEventArgs e)
            {
                int h = AdHit(e.Location);
                if (h != adHover) { adHover = h; adPanel.Invalidate(); }
                adPanel.Cursor = h >= 0 ? Cursors.Hand : Cursors.Default;
            };
            adPanel.MouseLeave += delegate { if (adHover != -1) { adHover = -1; adPanel.Invalidate(); } };
            adPanel.MouseClick += delegate(object s, MouseEventArgs e)
            {
                int h = AdHit(e.Location);
                if (h >= 0 && h < ads.Count) OpenUrl(ads[h].Url);
            };

            // 生成时用的坐标只用于定位/命中
            LayoutAds();
        }

        void LayoutAds()
        {
            if (adPanel == null) return;
            adTop = 34;
            int n = Math.Max(1, ads.Count);
            adStep = Math.Max(70, (adPanel.Height - adTop - 30) / n);
        }

        Rectangle AdCircle(int i)
        {
            if (adPanel == null) return Rectangle.Empty;
            int side = Math.Min(52, adStep - 34);
            if (side < 30) side = 30;
            int x = (adPanel.Width - side) / 2;
            int y = adTop + i * adStep + 6;
            return new Rectangle(x, y, side, side);
        }

        int AdHit(Point p)
        {
            for (int i = 0; i < ads.Count; i++)
            {
                Rectangle r = AdCircle(i);
                r.Inflate(6, 6);
                if (r.Contains(p)) return i;
            }
            return -1;
        }

        void AdPanelPaint(object s, PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
            LayoutAds();

            using (Font hf = new Font("Microsoft YaHei UI", 10f, FontStyle.Bold))
            using (SolidBrush hb = new SolidBrush(Color.FromArgb(255, 200, 90)))
            {
                SizeF sz = g.MeasureString("✦ UP推荐", hf);
                g.DrawString("✦ UP推荐", hf, hb, (adPanel.Width - sz.Width) / 2f, 8f);
            }

            for (int i = 0; i < ads.Count; i++)
            {
                AdItem it = ads[i];
                Rectangle r = AdCircle(i);
                bool on = (i == adHover);
                if (on)
                {
                    // hover：环形呼吸光（暖黄，静态一层，不做动画循环）
                    try
                    {
                        Rectangle gr = r;
                        gr.Inflate(9, 9);
                        using (GraphicsPath gp = new GraphicsPath())
                        {
                            gp.AddEllipse(gr);
                            using (PathGradientBrush pgb = new PathGradientBrush(gp))
                            {
                                pgb.CenterColor = Color.FromArgb(70, 255, 205, 120);
                                pgb.SurroundColors = new Color[] { Color.FromArgb(0, 255, 205, 120) };
                                g.FillPath(pgb, gp);
                            }
                        }
                    }
                    catch { }
                }
                using (SolidBrush fill = new SolidBrush(Color.FromArgb(on ? 55 : 36, 44, 51)))
                    g.FillEllipse(fill, r);
                Color ring = on ? Color.FromArgb(255, 214, 120) : Color.FromArgb(206, 166, 70);   // 暗黄
                using (Pen pen = new Pen(ring, on ? 3f : 2f))
                    g.DrawEllipse(pen, r);
                using (Font f = new Font("Microsoft YaHei UI", it.Mono.Length > 2 ? 9f : 11f, FontStyle.Bold))
                using (SolidBrush tb = new SolidBrush(Color.White))
                {
                    SizeF sz = g.MeasureString(it.Mono, f);
                    g.DrawString(it.Mono, f, tb, r.X + (r.Width - sz.Width) / 2f, r.Y + (r.Height - sz.Height) / 2f);
                }

                string[] lines = it.Label.Split('\n');
                using (Font lf = new Font("Microsoft YaHei UI", 9f, FontStyle.Bold))
                using (SolidBrush lb = new SolidBrush(on ? Color.White : Color.FromArgb(200, 212, 220)))
                {
                    float ly = r.Bottom + 4;
                    foreach (string line in lines)
                    {
                        SizeF ls = g.MeasureString(line, lf);
                        g.DrawString(line, lf, lb, (adPanel.Width - ls.Width) / 2f, ly);
                        ly += lf.Height + 1;
                    }
                }
            }
        }

        static void OpenUrl(string url)
        {
            try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); }
            catch (Exception ex) { MessageBox.Show("打不开链接：" + ex.Message + "\r\n\r\n" + url, "提示"); }
        }

        static string SmokePrefPath
        {
            get { return Path.Combine(AppInfo.DataDir, "ui.cfg"); }
        }

        static bool LoadSmokePref()
        {
            try
            {
                if (!File.Exists(SmokePrefPath)) return true;
                return File.ReadAllText(SmokePrefPath).IndexOf("smoke=0") < 0;
            }
            catch { return true; }
        }

        static void SaveSmokePref(bool on)
        {
            try { File.WriteAllText(SmokePrefPath, "smoke=" + (on ? "1" : "0"), new System.Text.UTF8Encoding(false)); }
            catch { }
        }

        /// <summary>左侧导航项：图标固定列 + 文字左对齐（自绘，避免图标宽度把文字挤歪）。</summary>
        class NavButton : Button
        {
            public string Icon = "";
            public string Label = "";
            public bool Selected = false;
            bool hover;

            public NavButton()
            {
                SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer
                    | ControlStyles.UserPaint | ControlStyles.SupportsTransparentBackColor, true);
                FlatStyle = FlatStyle.Flat;
                FlatAppearance.BorderSize = 0;
                BackColor = Color.Transparent;
                Cursor = Cursors.Hand;
                TabStop = false;
                MouseEnter += delegate { hover = true; Invalidate(); };
                MouseLeave += delegate { hover = false; Invalidate(); };
            }

            protected override void OnPaintBackground(PaintEventArgs e)
            {
                e.Graphics.Clear(Color.FromArgb(14, 19, 26));
                SmokeFx.Paint(e.Graphics, this);
                using (SolidBrush b = new SolidBrush(Color.FromArgb(120, 9, 13, 19)))
                    e.Graphics.FillRectangle(b, ClientRectangle);
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                Graphics g = e.Graphics;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                Rectangle r = new Rectangle(4, 3, Width - 8, Height - 6);
                using (GraphicsPath path = SmokeFx.RoundRect(r, 10))
                {
                    if (Selected)
                        using (SolidBrush b = new SolidBrush(Color.FromArgb(235, 24, 132, 112)))
                            g.FillPath(b, path);
                    else if (hover)
                        using (SolidBrush b = new SolidBrush(Color.FromArgb(26, 255, 255, 255)))
                            g.FillPath(b, path);
                }
                Color fg = Selected ? Color.White : Color.FromArgb(205, 218, 226);
                using (Font fi = new Font("Microsoft YaHei UI", 11f, FontStyle.Bold))
                using (SolidBrush b = new SolidBrush(Selected ? Color.White : Color.FromArgb(150, 200, 180)))
                {
                    SizeF sz = g.MeasureString(Icon, fi);
                    g.DrawString(Icon, fi, b, 12f, (Height - sz.Height) / 2f - 1);
                }
                using (Font fl = new Font("Microsoft YaHei UI", 10f, FontStyle.Bold))
                using (SolidBrush b = new SolidBrush(fg))
                {
                    float ty = (Height - fl.Height) / 2f;
                    g.DrawString(Label, fl, b, 42f, ty);
                }
            }
        }

        /// <summary>圆形按钮：一圈品牌色 + 中间两个字母，点开对应网站。</summary>
        class RoundLink : Button
        {
            public string Mono = "?";
            public Color RingColor = Color.White;
            bool hover;

            public RoundLink()
            {
                SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer
                    | ControlStyles.UserPaint | ControlStyles.SupportsTransparentBackColor, true);
                FlatStyle = FlatStyle.Flat;
                FlatAppearance.BorderSize = 0;
                BackColor = Color.Transparent;     // 不要黑底方块，圆外直接透出卡片
                Cursor = Cursors.Hand;
                TabStop = false;
                MouseEnter += delegate { hover = true; Invalidate(); };
                MouseLeave += delegate { hover = false; Invalidate(); };
            }

            protected override void OnPaintBackground(PaintEventArgs e)
            {
                // 圆外铺和卡片一致的实色（必须不透明，否则会透出后面的文字，像黑方块/重影）
                e.Graphics.Clear(Color.FromArgb(14, 19, 26));
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                Graphics g = e.Graphics;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                // 窗口被等比拉伸时保持正圆：取短边做直径
                int side = Math.Min(Width, Height);
                int pad = 3;
                Rectangle r = new Rectangle((Width - side) / 2 + pad, (Height - side) / 2 + pad,
                    side - pad * 2, side - pad * 2);
                Color ring = hover ? ControlPaint.Light(RingColor) : RingColor;
                using (SolidBrush fill = new SolidBrush(Color.FromArgb(38, 44, 50)))
                    g.FillEllipse(fill, r);
                using (Pen pen = new Pen(ring, hover ? 3f : 2f))
                    g.DrawEllipse(pen, r);
                string fontName = "Segoe UI";
                using (Font f = new Font(fontName, Mono.Length > 2 ? 8f : 10f, FontStyle.Bold))
                using (SolidBrush tb = new SolidBrush(Color.White))
                {
                    SizeF sz = g.MeasureString(Mono, f);
                    g.DrawString(Mono, f, tb, r.X + (r.Width - sz.Width) / 2f, r.Y + (r.Height - sz.Height) / 2f);
                }
            }
        }

        // ---------------- 新页签 ----------------

        void BuildExtraTabs()
        {
            BuildUpscaleTab();
            BuildControlTab();
            BuildAdvTab();
        }

        void BuildUpscaleTab()
        {
            tabUpscale = new SmokeTabPage("放大 Upscale");
            tabUpscale.BackColor = Color.White;
            tabs.TabPages.Add(tabUpscale);

            Label t = new Label();
            t.Text = "把现成的视频/图片放大（RelayVSR 2×/4×、SeedVR2）。这是独立跑引擎，不用先渲染。";
            t.SetBounds(12, 8, 960, 20);
            tabUpscale.Controls.Add(t);

            Label i1 = new Label(); i1.Text = "输入文件（视频或图片）"; i1.SetBounds(12, 40, 200, 20);
            tabUpscale.Controls.Add(i1);
            txtUpscaleIn = new TextBox(); txtUpscaleIn.SetBounds(12, 62, 700, 24);
            txtUpscaleIn.AllowDrop = true;
            txtUpscaleIn.DragEnter += delegate(object s, DragEventArgs e)
            { e.Effect = e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None; };
            txtUpscaleIn.DragDrop += delegate(object s, DragEventArgs e)
            {
                string[] fs = e.Data.GetData(DataFormats.FileDrop) as string[];
                if (fs != null && fs.Length > 0) txtUpscaleIn.Text = fs[0];
            };
            tabUpscale.Controls.Add(txtUpscaleIn);
            Button b1 = new Button(); b1.Text = "选择…"; b1.SetBounds(720, 61, 70, 26);
            b1.Click += delegate
            {
                OpenFileDialog d = new OpenFileDialog();
                d.Filter = "视频或图片|*.mp4;*.webm;*.mov;*.mkv;*.png;*.jpg;*.jpeg;*.webp|所有文件|*.*";
                if (d.ShowDialog(this) == DialogResult.OK) txtUpscaleIn.Text = d.FileName;
            };
            tabUpscale.Controls.Add(b1);

            Label u1 = new Label(); u1.Text = "放大方式"; u1.SetBounds(12, 98, 80, 20);
            tabUpscale.Controls.Add(u1);
            cboUpscaler = new ComboBox();
            cboUpscaler.SetBounds(96, 96, 260, 24);
            cboUpscaler.DropDownStyle = ComboBoxStyle.DropDownList;
            cboUpscaler.Items.AddRange(new object[] {
                "RelayVSR 2×（快，推荐）",
                "RelayVSR 4×",
                "SeedVR2 2×（细节更好，慢）",
                "SeedVR2-7B 2×（最强，最慢）"
            });
            cboUpscaler.SelectedIndex = 0;
            tabUpscale.Controls.Add(cboUpscaler);

            chkUpDetail = new CheckBox();
            chkUpDetail.Text = "保留细节（RelayVSR :detail=1.0）";
            chkUpDetail.SetBounds(376, 96, 240, 24);
            chkUpDetail.Checked = true;
            tabUpscale.Controls.Add(chkUpDetail);

            Label u2 = new Label(); u2.Text = "关键帧间隔"; u2.SetBounds(628, 98, 90, 20);
            tabUpscale.Controls.Add(u2);
            numUpInterval = new NumericUpDown();
            numUpInterval.SetBounds(718, 96, 60, 24);
            numUpInterval.Minimum = 1; numUpInterval.Maximum = 120; numUpInterval.Value = 15;
            tabUpscale.Controls.Add(numUpInterval);

            Label o1 = new Label(); o1.Text = "输出文件（留空 = 自动放到 output）"; o1.SetBounds(12, 136, 300, 20);
            tabUpscale.Controls.Add(o1);
            txtUpscaleOut = new TextBox(); txtUpscaleOut.SetBounds(12, 158, 700, 24);
            tabUpscale.Controls.Add(txtUpscaleOut);
            Button b2 = new Button(); b2.Text = "选择…"; b2.SetBounds(720, 157, 70, 26);
            b2.Click += delegate
            {
                SaveFileDialog d = new SaveFileDialog();
                d.Filter = "视频|*.mp4|图片|*.png";
                if (d.ShowDialog(this) == DialogResult.OK) txtUpscaleOut.Text = d.FileName;
            };
            tabUpscale.Controls.Add(b2);

            btnUpscaleStart = new Button();
            btnUpscaleStart.Text = "开始放大";
            btnUpscaleStart.SetBounds(12, 200, 140, 34);
            btnUpscaleStart.BackColor = Color.FromArgb(22, 130, 110);
            btnUpscaleStart.ForeColor = Color.White;
            btnUpscaleStart.Font = new Font("Microsoft YaHei UI", 10f, FontStyle.Bold);
            btnUpscaleStart.Click += delegate { StartUpscale(); };
            tabUpscale.Controls.Add(btnUpscaleStart);

            lblUpHint = new Label();
            lblUpHint.ForeColor = Color.Gray;
            lblUpHint.SetBounds(166, 208, 800, 44);
            lblUpHint.Text = "放大要两个文件：DiT 放 models\\diffusion_models，VAE 放 models\\vae（RelayVSR x2 = relayvsr_x2_lightx2v_int8_convrot + relayvsr_flash_vae_x2_fp32，共约 4.9 GB）。缺哪个会直接告诉你。";
            tabUpscale.Controls.Add(lblUpHint);
        }

        void BuildControlTab()
        {
            tabControl = new SmokeTabPage("控制 ControlNet");
            tabControl.BackColor = Color.White;
            tabs.TabPages.Add(tabControl);

            Label t = new Label();
            t.Text = "给 Ref2VA / 首尾帧 / 生图加姿态·深度·边缘控制（0.5.20+ 的 ControlNet-Union v2）。";
            t.SetBounds(12, 8, 960, 20);
            tabControl.Controls.Add(t);

            chkCtrlOn = new CheckBox();
            chkCtrlOn.Text = "启用 ControlNet（生成时带上）";
            chkCtrlOn.SetBounds(12, 40, 300, 24);
            tabControl.Controls.Add(chkCtrlOn);

            Label m1 = new Label(); m1.Text = "ControlNet 模型"; m1.SetBounds(12, 76, 140, 20);
            tabControl.Controls.Add(m1);
            cboControlModel = new ComboBox();
            cboControlModel.SetBounds(150, 74, 620, 24);
            cboControlModel.DropDownStyle = ComboBoxStyle.DropDownList;
            tabControl.Controls.Add(cboControlModel);
            Button rb = new Button(); rb.Text = "刷新"; rb.SetBounds(780, 73, 60, 26);
            rb.Click += delegate { RefreshControlModels(); };
            tabControl.Controls.Add(rb);
            Button br = new Button(); br.Text = "浏览…"; br.SetBounds(848, 73, 70, 26);
            br.Click += delegate
            {
                OpenFileDialog d = new OpenFileDialog();
                d.Filter = "ControlNet|*.safetensors|所有文件|*.*";
                try { d.InitialDirectory = Path.Combine(txtModels.Text.Trim(), "model_patches"); } catch { }
                if (d.ShowDialog(this) == DialogResult.OK)
                {
                    string f = d.FileName;
                    if (!cboControlModel.Items.Contains(f)) cboControlModel.Items.Add(f);
                    cboControlModel.SelectedItem = f;
                    chkCtrlOn.Checked = true;
                }
            };
            tabControl.Controls.Add(br);

            Label c1 = new Label(); c1.Text = "控制图/视频（姿态、深度、Canny）"; c1.SetBounds(12, 112, 260, 20);
            tabControl.Controls.Add(c1);
            txtControlPath = new TextBox(); txtControlPath.SetBounds(12, 134, 700, 24);
            txtControlPath.AllowDrop = true;
            txtControlPath.DragEnter += delegate(object s, DragEventArgs e)
            { e.Effect = e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None; };
            txtControlPath.DragDrop += delegate(object s, DragEventArgs e)
            {
                string[] fs = e.Data.GetData(DataFormats.FileDrop) as string[];
                if (fs != null && fs.Length > 0) txtControlPath.Text = fs[0];
            };
            tabControl.Controls.Add(txtControlPath);
            Button cp = new Button(); cp.Text = "选择…"; cp.SetBounds(720, 133, 70, 26);
            cp.Click += delegate
            {
                OpenFileDialog d = new OpenFileDialog();
                d.Filter = "图片或视频|*.png;*.jpg;*.jpeg;*.webp;*.mp4;*.mov;*.webm|所有文件|*.*";
                if (d.ShowDialog(this) == DialogResult.OK) txtControlPath.Text = d.FileName;
            };
            tabControl.Controls.Add(cp);

            Label s1 = new Label(); s1.Text = "强度"; s1.SetBounds(12, 172, 40, 20);
            tabControl.Controls.Add(s1);
            numCtrlStrength = new NumericUpDown();
            numCtrlStrength.SetBounds(56, 170, 60, 24);
            numCtrlStrength.DecimalPlaces = 2; numCtrlStrength.Increment = 0.05m;
            numCtrlStrength.Minimum = 0; numCtrlStrength.Maximum = 2; numCtrlStrength.Value = 1.0m;
            tabControl.Controls.Add(numCtrlStrength);

            Label s2 = new Label(); s2.Text = "起始"; s2.SetBounds(140, 172, 40, 20);
            tabControl.Controls.Add(s2);
            numCtrlStart = new NumericUpDown();
            numCtrlStart.SetBounds(184, 170, 60, 24);
            numCtrlStart.DecimalPlaces = 2; numCtrlStart.Increment = 0.05m;
            numCtrlStart.Minimum = 0; numCtrlStart.Maximum = 1; numCtrlStart.Value = 0m;
            tabControl.Controls.Add(numCtrlStart);

            Label s3 = new Label(); s3.Text = "结束"; s3.SetBounds(268, 172, 40, 20);
            tabControl.Controls.Add(s3);
            numCtrlEnd = new NumericUpDown();
            numCtrlEnd.SetBounds(312, 170, 60, 24);
            numCtrlEnd.DecimalPlaces = 2; numCtrlEnd.Increment = 0.05m;
            numCtrlEnd.Minimum = 0; numCtrlEnd.Maximum = 1; numCtrlEnd.Value = 1m;
            tabControl.Controls.Add(numCtrlEnd);

            Label hint = new Label();
            hint.ForeColor = Color.Gray;
            hint.SetBounds(12, 210, 960, 80);
            hint.Text = "用法：在这页选好模型和控制图 → 去左侧「多模态参考 / 首尾帧 / AI 生图」填提示词 → 点底部「开始生成」。\r\n"
                + "限制（tela 会直接拒）：ControlNet 不能和长视频窗口化、步进缓存、DnA 参考缓存同用；\r\n"
                + "模型不是 H3 Fun 专用的话要自己确认输入通道对得上。0.5.20 以下引擎没有这个参数，这里会自动置灰。";
            tabControl.Controls.Add(hint);
        }

        void BuildAdvTab()
        {
            tabAdv = new SmokeTabPage("高级选项");
            tabAdv.BackColor = Color.White;
            tabs.TabPages.Add(tabAdv);

            Label t = new Label();
            t.Text = "省内存 / 提速 / 参考策略。没把握就保持默认，默认等价于「不改引擎行为」。";
            t.SetBounds(12, 8, 960, 20);
            tabAdv.Controls.Add(t);

            Label a1 = new Label(); a1.Text = "文本编码器"; a1.SetBounds(12, 40, 90, 20);
            tabAdv.Controls.Add(a1);
            cboTextEnc = new ComboBox();
            cboTextEnc.SetBounds(104, 38, 400, 24);
            cboTextEnc.DropDownStyle = ComboBoxStyle.DropDownList;
            cboTextEnc.DropDownWidth = 640;
            cboTextEnc.SelectedIndexChanged += delegate { MarkEncTouched(); };
            tabAdv.Controls.Add(cboTextEnc);
            Button b1 = new Button(); b1.Text = "浏览…"; b1.SetBounds(512, 37, 62, 26);
            b1.Click += delegate
            {
                OpenFileDialog d = new OpenFileDialog();
                d.Filter = "文本编码器|*.safetensors|所有文件|*.*";
                try { d.InitialDirectory = Path.Combine(txtModels.Text.Trim(), "text_encoders"); } catch { }
                if (d.ShowDialog(this) == DialogResult.OK)
                {
                    if (!cboTextEnc.Items.Contains(d.FileName)) cboTextEnc.Items.Add(d.FileName);
                    cboTextEnc.SelectedItem = d.FileName;
                }
            };
            tabAdv.Controls.Add(b1);

            Label a2 = new Label(); a2.Text = "Plato Key"; a2.SetBounds(584, 40, 78, 20);
            tabAdv.Controls.Add(a2);
            cboPlatoKey = new ComboBox();
            cboPlatoKey.SetBounds(666, 38, 236, 24);
            cboPlatoKey.DropDownStyle = ComboBoxStyle.DropDownList;
            cboPlatoKey.DropDownWidth = 640;
            cboPlatoKey.SelectedIndexChanged += delegate { MarkKeyTouched(); };
            tabAdv.Controls.Add(cboPlatoKey);
            Button bPlato = new Button(); bPlato.Text = "管理…"; bPlato.SetBounds(908, 37, 64, 26);
            bPlato.Click += delegate { OpenPlatoManager(); };
            tabAdv.Controls.Add(bPlato);

            Label a3 = new Label();
            a3.ForeColor = Color.Gray;
            a3.SetBounds(12, 66, 976, 18);
            a3.Text = "换成 2B/4B/8B 小编码器后，25.6 GB 的 32B 不再常驻内存；「管理…」里导入 key、看维度和配对（引擎 0.5.20+）。";
            tabAdv.Controls.Add(a3);

            Label g1 = new Label(); g1.Text = "GPU 占用上限 %"; g1.SetBounds(12, 96, 110, 20);
            tabAdv.Controls.Add(g1);
            numGpuLimit = new NumericUpDown();
            numGpuLimit.SetBounds(126, 94, 60, 24);
            numGpuLimit.Minimum = 0; numGpuLimit.Maximum = 100; numGpuLimit.Value = 0;
            tabAdv.Controls.Add(numGpuLimit);
            Label g2 = new Label(); g2.Text = "0=不限；填 80 = 跑片时电脑还能干别的（变慢）"; g2.ForeColor = Color.Gray;
            g2.SetBounds(194, 96, 400, 20);
            tabAdv.Controls.Add(g2);

            chkSwigluOff = new CheckBox();
            chkSwigluOff.Text = "SwiGLU 精细模式（皮肤/颗粒更细，略慢）";
            chkSwigluOff.SetBounds(600, 94, 360, 24);
            tabAdv.Controls.Add(chkSwigluOff);

            Label c1 = new Label(); c1.Text = "spark 分块复用"; c1.SetBounds(12, 130, 110, 20);
            tabAdv.Controls.Add(c1);
            cboSparkReblock = new ComboBox();
            cboSparkReblock.SetBounds(126, 128, 90, 24);
            cboSparkReblock.DropDownStyle = ComboBoxStyle.DropDownList;
            cboSparkReblock.Items.AddRange(new object[] { "默认", "on", "off" });
            cboSparkReblock.SelectedIndex = 0;
            tabAdv.Controls.Add(cboSparkReblock);

            Label c2 = new Label(); c2.Text = "步进缓存"; c2.SetBounds(236, 130, 70, 20);
            tabAdv.Controls.Add(c2);
            cboStepCache = new ComboBox();
            cboStepCache.SetBounds(308, 128, 90, 24);
            cboStepCache.DropDownStyle = ComboBoxStyle.DropDownList;
            cboStepCache.Items.AddRange(new object[] { "关闭", "tea", "reuse", "taylor" });
            cboStepCache.SelectedIndex = 0;
            tabAdv.Controls.Add(cboStepCache);

            Label c3 = new Label(); c3.Text = "阈值"; c3.SetBounds(410, 130, 40, 20);
            tabAdv.Controls.Add(c3);
            numStepThresh = new NumericUpDown();
            numStepThresh.SetBounds(452, 128, 60, 24);
            numStepThresh.DecimalPlaces = 2; numStepThresh.Increment = 0.05m;
            numStepThresh.Minimum = 0; numStepThresh.Maximum = 1; numStepThresh.Value = 0.30m;
            tabAdv.Controls.Add(numStepThresh);
            Label c4 = new Label(); c4.Text = "25 步基模用 tea 0.30"; c4.ForeColor = Color.Gray;
            c4.SetBounds(520, 130, 180, 20);
            tabAdv.Controls.Add(c4);

            Label r1 = new Label(); r1.Text = "参考图策略"; r1.SetBounds(710, 130, 90, 20);
            tabAdv.Controls.Add(r1);
            cboRefScale = new ComboBox();
            cboRefScale.SetBounds(802, 128, 164, 24);
            cboRefScale.DropDownStyle = ComboBoxStyle.DropDownList;
            cboRefScale.Items.AddRange(new object[] { "默认", "match 对齐总像素", "max 短边≤2048" });
            cboRefScale.SelectedIndex = 0;
            tabAdv.Controls.Add(cboRefScale);

            chkPromptOnly = new CheckBox();
            chkPromptOnly.Text = "参考图/视频只进提示词编码器（:prompt，省显存、更快）";
            chkPromptOnly.SetBounds(12, 160, 560, 24);
            tabAdv.Controls.Add(chkPromptOnly);

            Label p1 = new Label(); p1.Text = "锁定帧 pins"; p1.SetBounds(600, 162, 90, 20);
            tabAdv.Controls.Add(p1);
            txtPins = new TextBox(); txtPins.SetBounds(694, 160, 120, 24);
            tabAdv.Controls.Add(txtPins);
            Label p2 = new Label(); p2.Text = "如 0 或 12,184"; p2.ForeColor = Color.Gray;
            p2.SetBounds(820, 162, 140, 20);
            tabAdv.Controls.Add(p2);

            Label w1 = new Label(); w1.Text = "音频锁定窗口"; w1.SetBounds(12, 196, 100, 20);
            tabAdv.Controls.Add(w1);
            txtAudioWin = new TextBox(); txtAudioWin.SetBounds(116, 194, 140, 24);
            tabAdv.Controls.Add(txtAudioWin);
            Label w2 = new Label(); w2.Text = "如 0.4s-2.8s；只锁这一段的配音"; w2.ForeColor = Color.Gray;
            w2.SetBounds(264, 196, 300, 20);
            tabAdv.Controls.Add(w2);

            Label f1 = new Label(); f1.Text = "像素格式"; f1.SetBounds(580, 196, 70, 20);
            tabAdv.Controls.Add(f1);
            cboPixFmt = new ComboBox();
            cboPixFmt.SetBounds(654, 194, 100, 24);
            cboPixFmt.DropDownStyle = ComboBoxStyle.DropDownList;
            cboPixFmt.Items.AddRange(new object[] { "默认 yuv420p", "yuv444p 保色" });
            cboPixFmt.SelectedIndex = 0;
            tabAdv.Controls.Add(cboPixFmt);

            Label n1 = new Label(); n1.Text = "命名模板"; n1.SetBounds(12, 232, 70, 20);
            tabAdv.Controls.Add(n1);
            txtNameTemplate = new TextBox(); txtNameTemplate.SetBounds(86, 230, 520, 24);
            txtNameTemplate.Text = "";
            tabAdv.Controls.Add(txtNameTemplate);
            Label n2 = new Label(); n2.Text = "如 %date%_%prompt%_s%seed%（留空=默认）"; n2.ForeColor = Color.Gray;
            n2.SetBounds(612, 232, 360, 20);
            tabAdv.Controls.Add(n2);

            lblAdvEngine = new Label();
            lblAdvEngine.ForeColor = Color.FromArgb(20, 110, 60);
            lblAdvEngine.SetBounds(12, 268, 960, 20);
            tabAdv.Controls.Add(lblAdvEngine);

            Label tail = new Label();
            tail.ForeColor = Color.Gray;
            tail.SetBounds(12, 292, 960, 40);
            tail.Text = "引擎能力按版本自动判断：0.5.20 以下的引擎不支持的项目会在开跑前直接提示，不会跑到一半才失败。";
            tabAdv.Controls.Add(tail);

            // v0.7.2：告诉用户配置存在哪、什么时候存的（以前改完就丢，根本不知道有这回事）
            lblAdvSave = new Label();
            lblAdvSave.ForeColor = Color.Gray;
            lblAdvSave.SetBounds(12, 318, 780, 20);
            lblAdvSave.Text = "设置自动保存";
            tabAdv.Controls.Add(lblAdvSave);

            btnAdvReset = new Button();
            btnAdvReset.Text = "恢复默认";
            btnAdvReset.SetBounds(806, 315, 84, 26);
            btnAdvReset.Click += delegate { ResetAdvancedDefaults(); };
            tabAdv.Controls.Add(btnAdvReset);

            Button btnAdvSaveNow = new Button();
            btnAdvSaveNow.Text = "立即保存";
            btnAdvSaveNow.SetBounds(896, 315, 76, 26);
            btnAdvSaveNow.Click += delegate { SaveSettingsNow(); Log("设置已保存"); };
            tabAdv.Controls.Add(btnAdvSaveNow);
        }

        /// <summary>刷新「控制」页的模型下拉：模型目录 model_patches + ComfyUI 的 controlnet 目录。</summary>
        void RefreshControlModels()
        {
            if (cboControlModel == null) return;
            object keep = cboControlModel.SelectedItem;
            cboControlModel.Items.Clear();
            List<string> found = new List<string>();
            try
            {
                string md = txtModels.Text.Trim();
                foreach (string sub in new string[] { "model_patches", "controlnet" })
                {
                    string d = Path.Combine(md, sub);
                    if (!Directory.Exists(d)) continue;
                    foreach (string f in Directory.GetFiles(d, "*.safetensors"))
                        if (!found.Contains(f)) found.Add(f);
                }
                // ComfyUI 里常见的 controlnet 目录（用户已下过的模型直接复用）
                string comfy = @"E:\Comfyui\Comfyui-xiaozhuAI\ComfyUI\models\controlnet";
                if (Directory.Exists(comfy))
                    foreach (string f in Directory.GetFiles(comfy, "*.safetensors"))
                        if (!found.Contains(f)) found.Add(f);
            }
            catch { }
            found.Sort(StringComparer.OrdinalIgnoreCase);
            foreach (string f in found) cboControlModel.Items.Add(f);
            if (keep != null && cboControlModel.Items.Contains(keep)) cboControlModel.SelectedItem = keep;
            else if (cboControlModel.Items.Count > 0) cboControlModel.SelectedIndex = 0;
        }

        /// <summary>高级页「Plato Key → 管理…」：导入 / 校验 / 配对，选完把编码器和 key 一起回填。</summary>
        void OpenPlatoManager()
        {
            string md = txtModels == null ? "" : txtModels.Text.Trim();
            if (md.Length == 0)
            {
                MessageBox.Show(this, "先设置模型目录（顶部「模型目录」）。", "提示");
                return;
            }
            string curKey = (cboPlatoKey != null && cboPlatoKey.SelectedIndex > 0 && cboPlatoKey.SelectedItem != null)
                ? cboPlatoKey.SelectedItem.ToString() : "";
            string curEnc = (cboTextEnc != null && cboTextEnc.SelectedIndex > 0 && cboTextEnc.SelectedItem != null)
                ? cboTextEnc.SelectedItem.ToString() : "";

            using (PlatoKeyForm d = new PlatoKeyForm(md, curKey, curEnc))
            {
                if (d.ShowDialog(this) != DialogResult.OK) return;
                RefreshEncoders();
                if (cboTextEnc != null && d.SelectedEncoder.Length > 0)
                {
                    if (!cboTextEnc.Items.Contains(d.SelectedEncoder)) cboTextEnc.Items.Add(d.SelectedEncoder);
                    cboTextEnc.SelectedItem = d.SelectedEncoder;
                }
                if (cboPlatoKey != null && d.SelectedKey.Length > 0)
                {
                    if (!cboPlatoKey.Items.Contains(d.SelectedKey)) cboPlatoKey.Items.Add(d.SelectedKey);
                    cboPlatoKey.SelectedItem = d.SelectedKey;
                }
                string problem = PlatoKey.CheckPair(md, d.SelectedEncoder, d.SelectedKey);
                if (problem.Length > 0)
                {
                    MessageBox.Show(this, problem, "配对检查");
                    return;
                }
                PlatoKeyProbe p = PlatoKey.Probe(d.SelectedKey);
                Log("已选 Plato Key：" + PlatoKey.Describe(p) + "　配小编码器 " + Path.GetFileName(d.SelectedEncoder)
                    + "（改这两个会重启 tela serve）");
            }
        }

        /// <summary>高级页的文本编码器 / Plato Key 下拉。</summary>
        void RefreshEncoders()
        {
            if (cboTextEnc == null) return;
            object keep = cboTextEnc.SelectedItem, keepKey = cboPlatoKey.SelectedItem;
            cboTextEnc.Items.Clear();
            cboTextEnc.Items.Add("（默认 32B，25.6 GB）");
            cboPlatoKey.Items.Clear();
            cboPlatoKey.Items.Add("（不用）");
            try
            {
                string md = txtModels.Text.Trim();
                string te = Path.Combine(md, "text_encoders");
                if (Directory.Exists(te))
                {
                    // 能用的排前面：embed 是浮点（tela 收）且带视觉塔（能带参考图）；
                    // ComfyUI 那种 embed 也 INT8 量化的文件排最后，选错了开跑前会被拦。
                    List<string> vl = new List<string>(), other = new List<string>();
                    foreach (string f in Directory.GetFiles(te, "*.safetensors"))
                    {
                        bool ok = PlatoKey.EmbedProblem(f).Length == 0 && PlatoKey.HasVisionTower(f);
                        if (ok) vl.Add(f); else other.Add(f);
                    }
                    vl.Sort(delegate(string a, string b)
                    {
                        bool ah = PlatoKey.IsH3EncoderName(Path.GetFileName(a));
                        bool bh = PlatoKey.IsH3EncoderName(Path.GetFileName(b));
                        if (ah != bh) return ah ? -1 : 1;
                        return string.Compare(a, b, StringComparison.OrdinalIgnoreCase);
                    });
                    other.Sort(StringComparer.OrdinalIgnoreCase);
                    foreach (string f in vl) cboTextEnc.Items.Add(f);
                    foreach (string f in other) cboTextEnc.Items.Add(f);
                }
                string pk = Path.Combine(md, "plato_keys");
                if (Directory.Exists(pk))
                    foreach (string f in Directory.GetFiles(pk, "*.safetensors"))
                        cboPlatoKey.Items.Add(f);
            }
            catch { }
            // 下面这几行是程序自己在重置下拉，不算"用户改了配置"，
            // 别把「用户主动改成默认」和「程序刷新列表」混为一谈（否则会误清掉已存的配置）。
            settingsSuppressTouch = true;
            try
            {
                cboTextEnc.SelectedIndex = 0;
                cboPlatoKey.SelectedIndex = 0;
                if (keep != null && cboTextEnc.Items.Contains(keep)) cboTextEnc.SelectedItem = keep;
                if (keepKey != null && cboPlatoKey.Items.Contains(keepKey)) cboPlatoKey.SelectedItem = keepKey;
            }
            finally { settingsSuppressTouch = false; }

            string exe = txtTela == null ? "" : txtTela.Text.Trim();
            // v0.7.3：三态判断。探不出来（-1）不等于引擎不支持（0）——
            // 探测失败就当没这回事，绝不清掉用户已经选好的 key。
            int platoState = Core.EngineFlagState(exe, "--plato-key");
            cboPlatoKey.Enabled = platoState != 0;
            if (platoState == 0)
            {
                cboPlatoKey.Items[0] = "（这个引擎不支持）";
                settingsSuppressTouch = true;   // 引擎确实不支持，清掉旧 key（程序行为，不算用户改配置）
                try { cboPlatoKey.SelectedIndex = 0; }
                finally { settingsSuppressTouch = false; }
            }
            else if (platoState < 0)
            {
                Log("引擎能力暂未探明，Plato Key 保持当前设置（稍后会自动补回）");
            }
        }

        /// <summary>高级页顶部的引擎能力说明。</summary>
        void RefreshAdvancedInfo()        {
            if (lblAdvEngine == null) return;
            string exe = txtTela == null ? "" : txtTela.Text.Trim();
            string ver = Core.TelaVersion(exe);
            string cu = Core.EngineCudaVariant(exe);
            bool adv = Core.EngineHasFlag(exe, "--gpu-limit");
            bool up = Core.EngineHasFlag(exe, "--upscaler");
            bool cn = Core.EngineHasFlag(exe, "--controlnet");
            int ps = Core.EngineFlagState(exe, "--plato-key");
            lblAdvEngine.Text = "当前引擎：" + (ver.Length > 0 ? "tela " + ver : "未检测")
                + (cu.Length > 0 ? "（" + cu + "）" : "")
                + "　省内存参数：" + (adv ? "支持" : "未确认")
                + "　放大：" + (up ? "支持" : "未确认")
                + "　ControlNet：" + (cn ? "支持" : "未确认")
                + "　Plato Key：" + (ps == 1 ? "支持" : ps == 0 ? "不支持" : "未检测");
            if (btnUpscaleStart != null) btnUpscaleStart.Enabled = up || ver.Length == 0;
            // 用户换了引擎路径后 Plato Key 下拉的可用状态也要跟着变（RefreshEncoders 只在启动/换模型目录时跑）
            if (cboPlatoKey != null && cboPlatoKey.Items.Count > 0)
            {
                // 探不出来时按"可用"处理：宁可让用户自己挑，也不要把配好的 key 悄悄清掉
                bool plato = ps != 0;
                cboPlatoKey.Enabled = plato;
                string first = cboPlatoKey.Items[0] == null ? "" : cboPlatoKey.Items[0].ToString();
                if (!plato && first.StartsWith("（不用"))
                    cboPlatoKey.Items[0] = "（这个引擎不支持）";
                else if (plato && first.StartsWith("（这个引擎不支持"))
                    cboPlatoKey.Items[0] = "（不用）";
                if (!plato && cboPlatoKey.SelectedIndex > 0)
                {
                    // 引擎确实不支持时的清空是程序行为，不算用户改配置（存的 key 不会被抹掉）
                    settingsSuppressTouch = true;
                    try { cboPlatoKey.SelectedIndex = 0; }
                    finally { settingsSuppressTouch = false; }
                }
            }
        }

        // ---------------- 放大（独立跑引擎） ----------------

        Process upscaleProc;

        /// <summary>放大预设：引擎认的 --upscaler 名字 + 必备权重 + VAE 候选（引擎自己在 models\vae 里找）。</summary>
        internal class UpPreset
        {
            public string Engine = "";
            public string[] Dit = new string[0];
            public string[] Vae = new string[0];
            public string Download = "";
        }

        internal static UpPreset UpscalePreset(int index)
        {
            UpPreset p = new UpPreset();
            switch (index)
            {
                case 1:
                    p.Engine = "relayvsr-x4";
                    p.Dit = new string[] { "relayvsr_x4_lightx2v_int8_convrot.safetensors", "relayvsr_x4_lightx2v_bf16.safetensors", "relayvsr_x4_lightx2v_fp16.safetensors" };
                    p.Vae = new string[] { "relayvsr_flash_vae_x4_fp32.safetensors", "relayvsr_flash_vae_x4_bf16.safetensors" };
                    p.Download = "4× 的权重下载页还没放：要自己找 relayvsr_x4_lightx2v_*.safetensors 和 relayvsr_flash_vae_x4_*.safetensors。";
                    break;
                case 2:
                    p.Engine = "seedvr2-3b";
                    p.Dit = new string[] { "seedvr2_3b_int8_convrot.safetensors", "seedvr2_ema_3b_fp16.safetensors", "seedvr2_ema_3b_fp8_e4m3fn.safetensors" };
                    p.Vae = new string[] { "seedvr2_ema_vae_fp16.safetensors", "ema_vae_fp16.safetensors", "seedvr2_ema_vae_bf16.safetensors" };
                    p.Download = "用下载页「⑥ 下载放大模型 SeedVR2 3B」（会一起下 ema_vae_fp16）。";
                    break;
                case 3:
                    p.Engine = "seedvr2-7b";
                    p.Dit = new string[] { "seedvr2_ema_7b_fp16.safetensors", "seedvr2_7b_sharp_fp16.safetensors", "seedvr2_ema_7b_sharp_fp16.safetensors" };
                    p.Vae = new string[] { "seedvr2_ema_vae_fp16.safetensors", "ema_vae_fp16.safetensors" };
                    p.Download = "7B 下载页没提供：要自己找 seedvr2_ema_7b_fp16.safetensors（约 30 GB）。";
                    break;
                default:
                    p.Engine = "relayvsr-x2";
                    p.Dit = new string[] { "relayvsr_x2_lightx2v_int8_convrot.safetensors", "relayvsr_x2_lightx2v_bf16.safetensors", "relayvsr_x2_lightx2v_fp16.safetensors" };
                    p.Vae = new string[] { "relayvsr_flash_vae_x2_fp32.safetensors", "relayvsr_flash_vae_x2_bf16.safetensors" };
                    p.Download = "用下载页「⑤ 下载放大模型 RelayVSR x2」（DiT + Flash VAE 一起下）。";
                    break;
            }
            return p;
        }

        static long FileLen(string path)
        {
            try { return File.Exists(path) ? new FileInfo(path).Length : 0; }
            catch { return 0; }
        }

        static string FirstExisting(string dir, string[] names)
        {
            if (names == null || !Directory.Exists(dir)) return "";
            foreach (string n in names)
            {
                try
                {
                    string f = Path.Combine(dir, n);
                    if (File.Exists(f)) return f;
                }
                catch { }
            }
            return "";
        }

        string ApplyNameTemplate(string tpl, RenderJob j)
        {
            string s = tpl ?? "";
            s = s.Replace("%date%", DateTime.Now.ToString("yyyy-MM-dd"))
                 .Replace("%time%", DateTime.Now.ToString("HHmmss"))
                 .Replace("%seed%", j.Seed.ToString())
                 .Replace("%w%", j.Width.ToString())
                 .Replace("%h%", j.Height.ToString())
                 .Replace("%frames%", j.Frames.ToString())
                 .Replace("%model%", Path.GetFileNameWithoutExtension(j.Checkpoint == null ? "" : j.Checkpoint));
            if (s.IndexOf("%prompt%", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                string p = (j.Prompt ?? "").Replace("\r", " ").Replace("\n", " ").Trim();
                if (p.Length > 24) p = p.Substring(0, 24);
                foreach (char bad in Path.GetInvalidFileNameChars()) p = p.Replace(bad, '_');
                s = s.Replace("%prompt%", p);
            }
            foreach (char bad in Path.GetInvalidFileNameChars()) s = s.Replace(bad, '_');
            s = s.Trim().Trim('.');
            return s.Length > 120 ? s.Substring(0, 120) : s;
        }

        void StartUpscale()
        {
            if (worker != null && worker.IsAlive) { Log("已有任务在跑"); return; }
            string exe = txtTela.Text.Trim();
            if (!File.Exists(exe)) { Log("找不到 tela.exe，请先选程序"); return; }
            string input = txtUpscaleIn.Text.Trim();
            if (input.Length == 0 || !File.Exists(input)) { MessageBox.Show(this, "先选要放大的视频或图片", "提示"); return; }
            if (!Core.EngineHasFlag(exe, "--upscaler"))
            {
                Log("这个 tela 引擎没有 --upscaler（要 0.5.20+，当前 " + Core.TelaVersion(exe) + "）；先升级引擎再用放大页");
                return;
            }

            string outPath = txtUpscaleOut.Text.Trim();
            if (outPath.Length == 0)
            {
                string ext2 = Path.GetExtension(input);
                if (ext2.Length == 0) ext2 = ".mp4";
                outPath = Path.Combine(AppInfo.AppDir, "output",
                    Path.GetFileNameWithoutExtension(input) + "_up" + ext2);
            }
            outPath = Core.UniquePath(outPath);

            string modelsDir = txtModels == null ? "" : txtModels.Text.Trim();
            if (modelsDir.Length == 0 || !Directory.Exists(modelsDir))
            {
                MessageBox.Show(this, "先设置模型目录（顶部「模型目录」）。\r\n\r\n放大模型放 models\\diffusion_models，VAE 放 models\\vae。", "提示");
                return;
            }

            int pick = cboUpscaler.SelectedIndex;
            UpPreset up = UpscalePreset(pick);
            string dit = FirstExisting(Path.Combine(modelsDir, "diffusion_models"), up.Dit);
            if (dit.Length == 0)
            {
                string msg = "放大模型没找到。\r\n\r\n目录：" + Path.Combine(modelsDir, "diffusion_models")
                    + "\r\n需要：" + string.Join(" 或 ", up.Dit) + "\r\n\r\n" + up.Download;
                Log("放大：缺 " + up.Engine + " 的权重（" + up.Dit[0] + "）");
                MessageBox.Show(this, msg, "缺放大模型", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            long ditLen = FileLen(dit);
            if (ditLen < 200L * 1024 * 1024)
            {
                string msg = "这个权重是残包，跑不了：\r\n\r\n" + dit + "\r\n只有 "
                    + (ditLen / 1048576.0).ToString("0.0") + " MB（正常应该是几个 GB）。\r\n\r\n"
                    + "删掉它重新下，或者把完整的那个文件放进来。";
                Log("放大：权重是残包（" + Path.GetFileName(dit) + " 只有 " + (ditLen / 1048576.0).ToString("0.0") + " MB）");
                MessageBox.Show(this, msg, "权重是残包", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            string vae = FirstExisting(Path.Combine(modelsDir, "vae"), up.Vae);
            if (vae.Length == 0)
            {
                string msg = "缺放大用的 VAE，只放 DiT 是跑不起来的（引擎会报 VAE not found）。\r\n\r\n目录："
                    + Path.Combine(modelsDir, "vae") + "\r\n需要：" + up.Vae[0] + "\r\n\r\n" + up.Download;
                Log("放大：缺 VAE（" + up.Vae[0] + "）");
                MessageBox.Show(this, msg, "缺 VAE", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            long vaeLen = FileLen(vae);
            if (vaeLen < 4L * 1024 * 1024)
            {
                string msg = "这个 VAE 是残包：\r\n\r\n" + vae + "\r\n只有 "
                    + (vaeLen / 1048576.0).ToString("0.0") + " MB。删掉重新下。";
                Log("放大：VAE 是残包（" + Path.GetFileName(vae) + " 只有 " + (vaeLen / 1048576.0).ToString("0.0") + " MB）");
                MessageBox.Show(this, msg, "VAE 是残包", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            string spec = up.Engine;
            if (up.Engine.StartsWith("relayvsr"))
            {
                if (chkUpDetail.Checked) spec += ":detail=1.0";
                spec += ":interval=" + (int)numUpInterval.Value;
            }

            string vram = numVram.Value > 0 ? ((int)numVram.Value) + "mb" : AutoVramBudget();
            // --models 必须给：render 不像 serve 那样知道模型目录，不给就 "upscaler not found"
            string args = "render -i \"" + input + "\" --upscaler \"" + spec + "\""
                + " --models \"" + modelsDir + "\""
                + " -o \"" + outPath + "\""
                + (string.IsNullOrEmpty(vram) || vram == "auto" ? "" : " --vram-budget " + vram);

            Log("放大：" + Path.GetFileName(input) + " → " + up.Engine + "（" + Path.GetFileName(dit)
                + " + " + Path.GetFileName(vae) + "）");
            Log("命令：" + exe + " " + args);

            // 放大走独立 `tela render --upscaler`，而常驻 serve 会占着约 12 GB 显存，
            // 不先停掉就会在引擎显存预检直接 out of memory（和 RefMod 是同一个坑）。
            if (serve != null && serve.IsRunning)
            {
                Log("放大是独立命令行，先停掉常驻 tela serve（它占着显存）；下次出片会自动重启。");
                try { serve.Stop(); } catch { }
                Thread.Sleep(400);
            }
            try
            {
                System.Diagnostics.Process[] others = System.Diagnostics.Process.GetProcessesByName("tela");
                if (others.Length > 0)
                    Log("提醒：系统里还有 " + others.Length + " 个 tela.exe 在占显存，放大可能还是显存不够。");
            }
            catch { }
            int ramLimit = numRamLimit != null && numRamLimit.Value > 0 ? (int)numRamLimit.Value : 0;

            cancelRequested = false;
            btnStart.Enabled = false;
            btnUpscaleStart.Enabled = false;
            btnCancel.Enabled = true;
            bar.Style = ProgressBarStyle.Marquee;
            bar.MarqueeAnimationSpeed = 30;
            SetStatus("放大中…");

            string outFinal = outPath;
            List<string> lastErrors = new List<string>();
            worker = new Thread(delegate ()
            {
                try
                {
                    ProcessStartInfo si = new ProcessStartInfo(exe, args);
                    si.UseShellExecute = false;
                    si.CreateNoWindow = true;
                    si.RedirectStandardOutput = true;
                    si.RedirectStandardError = true;
                    si.WorkingDirectory = Path.GetDirectoryName(exe);
                    string ffDir = EnvFixer.FfmpegDirForPath();
                    if (ffDir != null)
                    {
                        string oldPath = si.EnvironmentVariables["PATH"];
                        si.EnvironmentVariables["PATH"] = ffDir + ";" + (oldPath == null ? "" : oldPath);
                    }
                    int ram = ramLimit > 0 ? ramLimit : Core.AutoRamLimitMb();
                    if (ram > 0) si.EnvironmentVariables["H3_HOST_PIN_LIMIT_MB"] = ram.ToString();

                    DataReceivedEventHandler onLine = delegate(object s, DataReceivedEventArgs e)
                    {
                        if (e.Data == null) return;
                        string line = e.Data.Trim();
                        if (line.Length == 0) return;
                        bool isErr = line.IndexOf("tela:", StringComparison.OrdinalIgnoreCase) >= 0
                            || line.IndexOf("error", StringComparison.OrdinalIgnoreCase) >= 0
                            || line.IndexOf("fail", StringComparison.OrdinalIgnoreCase) >= 0
                            || line.IndexOf("not found", StringComparison.OrdinalIgnoreCase) >= 0
                            || line.IndexOf("invalid", StringComparison.OrdinalIgnoreCase) >= 0
                            || line.IndexOf("cannot", StringComparison.OrdinalIgnoreCase) >= 0
                            || line.IndexOf("unsupported", StringComparison.OrdinalIgnoreCase) >= 0;
                        if (isErr)
                        {
                            lock (lastErrors)
                            {
                                lastErrors.Add(line.Length > 300 ? line.Substring(0, 300) : line);
                                if (lastErrors.Count > 4) lastErrors.RemoveAt(0);
                            }
                        }
                        if (isErr || line.IndexOf('%') >= 0 || line.IndexOf("step", StringComparison.OrdinalIgnoreCase) >= 0
                            || line.IndexOf("upscal", StringComparison.OrdinalIgnoreCase) >= 0
                            || line.IndexOf("vae", StringComparison.OrdinalIgnoreCase) >= 0
                            || line.IndexOf("tela:perf", StringComparison.OrdinalIgnoreCase) >= 0)
                            Log("  " + (line.Length > 200 ? line.Substring(0, 200) : line));
                    };
                    using (Process p = new Process())
                    {
                        p.StartInfo = si;
                        p.OutputDataReceived += onLine;
                        p.ErrorDataReceived += onLine;
                        upscaleProc = p;
                        p.Start();
                        p.BeginOutputReadLine();
                        p.BeginErrorReadLine();
                        while (!p.HasExited)
                        {
                            if (cancelRequested) { try { p.Kill(); } catch { } break; }
                            Thread.Sleep(300);
                        }
                        upscaleProc = null;
                    }

                    if (cancelRequested) { Finish(false, "已取消放大"); return; }
                    if (!File.Exists(outFinal))
                    {
                        string why = "";
                        lock (lastErrors)
                            if (lastErrors.Count > 0)
                                why = "\r\n\r\n引擎最后说：" + Environment.NewLine
                                    + string.Join(Environment.NewLine, lastErrors.ToArray());
                        Finish(false, "放大没出文件" + why);
                        return;
                    }
                    Log("放大完成：" + outFinal);
                    try { Process.Start("explorer.exe", "/select,\"" + outFinal + "\""); } catch { }
                    Finish(true, "放大完成 → " + outFinal);
                }
                catch (Exception ex) { Finish(false, "放大失败：" + ex.Message); }
            });
            worker.IsBackground = true;
            worker.Start();
        }
    }
}
