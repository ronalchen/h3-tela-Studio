// MainForm.cs - tela-Studio 主界面
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace TelaStudio
{
    public partial class MainForm : Form
    {
        // 头部
        TextBox txtTela, txtModels;
        Label lblExeState, lblStatus, lblMem;
        Button btnPickTela, btnPickModels, btnFree;
        EnvReport envReport;   // 最近一次环境检测结果（不给空就说明还没查）

        // 页签
        TabControl tabs;
        TabPage tabRef, tabFL, tabImg, tabViggle, tabInpaint, tabBoard;

        // 局部重绘（第 5 页）
        TextBox txtCanvas, txtMask, txtPromptInp;
        NumericUpDown numDenoise;
        CheckBox chkFaceFix, chkDiffDiff;
        Button btnPickCanvas, btnPickMask, btnMakeMask;

        // 分镜（第 6 页）
        ListBox lstShots, lstShotRefs;
        TextBox txtBoardPrompt, txtBoardFirst;
        NumericUpDown numShotSec;
        CheckBox chkShotChain;
        ComboBox cboShotRefMod;
        Button btnShotAdd, btnShotDup, btnShotDel, btnShotUp, btnShotDown, btnShotExport;
        Button btnShotRefAdd, btnShotRefClear, btnShotApply;
        List<Shot> shots = new List<Shot>();
        int shotIndex = -1;

        // RefMod（Ref2VA 页）
        ComboBox cboRefMod;
        NumericUpDown numRefModStrength;
        RadioButton rbVigSwap, rbVigEdit;
        TextBox txtVigSrc, txtVigPins, txtPromptVig;
        ListBox lstVigRefs;
        Label lblVigSrcInfo;                 // 源视频：帧数/时长（Viggle 输出不能比它长）
        int vigSrcFrames;                    // 0 = 还没读出来
        string lastVigProbe = "";
        Button btnVigSrc, btnVigRefAdd, btnVigRefClear;
        TextBox txtPromptRef, txtPromptFL, txtPromptImg;
        ListBox lstRefs, lstRefVideos, lstRefAudios;
        TextBox txtFirst, txtLast;
        RadioButton rbT2I, rbImgEdit;
        ListBox lstImgRefs;
        Button btnAddImgRef, btnClearImgRef;
        Button btnAddRef, btnClearRef, btnAddVideo, btnClearVideo, btnAddAudio, btnClearAudio, btnPickFirst, btnPickLast;
        Label lblRefHint;

        // 参数
        NumericUpDown numW, numH, numSec, numSteps, numSeed, numVram;
        NumericUpDown numCfg, numCrf;
        ComboBox cboLora, cboCkpt, cboSampler, cboQuality, cboRefCache, cboAspect;
        NumericUpDown numMP, numKeyUntil, numRamLimit;
        // 百万像素：生视频 / 生图两组各自记住一个值（默认 1 / 16）
        decimal mpVideo = (decimal)Core.DefaultMpVideo, mpImage = (decimal)Core.DefaultMpImage;
        string mpGroup = "video";
        // 多 LoRA：主下拉是第 1 个（强度 1.0），这里存第 2~5 个
        Button btnMoreLoras;
        List<LoraPick> extraLoras = new List<LoraPick>();
        Label lblFps, lblLoraHint, lblSec, lblSize, lblAspect, lblMP, lblDenoiseHint;
        CheckBox chkAspectRef, chkAspectFL, chkWide;
        CheckBox chkAspectImgEdit, chkAspectVig;
        NumericUpDown numWinFrames, numWinOverlap;
        ComboBox cboWinBlend;

        // 输出与日志
        RichTextBox txtLog;
        PictureBox picQr1, picQr2;
        bool showingAd = true;
        StringBuilder runLogBuf = new StringBuilder();
        Font logFont = new Font("Consolas", 9f);

        // 底部
        Button btnStart, btnCancel;
        DarkBar bar;
        Label lblTimer;

        ServeHost serve = new ServeHost();
        Thread worker;
        volatile bool cancelRequested;
        DateTime runStart;
        System.Windows.Forms.Timer tick;

        /// <summary>无人值守参数（--auto-run 时由 Program 填）。</summary>
        public string AutoMode = "";
        public string AutoPrompt = "";
        public string[] AutoRefs, AutoRefVideos, AutoRefAudios;
        public string AutoFirst = "";
        public string AutoLast = "";
        public int AutoW, AutoH, AutoSecMilli, AutoSteps;
        public string AutoLora = "";
        public string AutoSampler = "";
        public double AutoCfg;
        public int AutoCrf;
        public string AutoOut = "";
        public bool AutoRun;

        // v0.3.0：局部重绘 / RefMod / 分镜
        public string AutoCanvas = "";
        public string AutoMask = "";
        public double AutoDenoise = 0.6;
        public bool AutoFaceFix, AutoDiffDiff;
        public string AutoRefMod = "";
        public string AutoShotsFile = "";
        // 宽高比 + 百万像素（更直观的分辨率写法）
        public string AutoAspect = "";
        public double AutoMP = 0;
        // Viggle 视频编辑
        public string AutoVigSrc = "";
        public string[] AutoVigRefs;
        public string AutoVigPins = "";
        public bool AutoVigEdit;

        public MainForm()
        {
            Text = AppInfo.Title + " " + AppInfo.Version;
            AutoScaleMode = AutoScaleMode.None;   // 绝对坐标布局，禁止二次缩放
            Font = new Font("Microsoft YaHei UI", 9f);    // 基础字号保持紧凑（参数区格子多），
                                                          // 标题/导航/推荐位单独放大，见 BuildHeader / BuildNav
            ClientSize = new Size(1340, 940);    // 设计尺寸：所有控件坐标都按它写
            MinimumSize = new Size(1180, 780);
            StartPosition = FormStartPosition.CenterScreen;
            BackColor = Color.FromArgb(245, 247, 247);
            try { Icon = Icon.ExtractAssociatedIcon(System.Reflection.Assembly.GetExecutingAssembly().Location); } catch { }

            BuildHeader();
            BuildTabs();
            BuildExtraTabs();
            BuildParams();
            BuildLog();
            BuildFooter();
            BuildNav();
            BuildAds();
            HighlightNav();
            Theme.Apply(this);
            HookGlassButtons(this);
            FormBorderStyle = FormBorderStyle.Sizable;   // 可以拖四边/四角缩放
            MaximizeBox = true;
            InitResponsive();          // 先记录设计坐标（必须在改窗口大小之前）
            SmokeFx.Attach(this);
            HookDarkScroll(this);
            ApplyWindowSize();         // 默认 1920×1080（屏幕放不下就贴满工作区）
            Load += delegate { EnsureTabCover(); PlaceTabCover(); ApplyDarkTitle(); };

            Load += delegate
            {
                LoadSettingsOnStartup();   // v0.7.2：先把上次的模型目录 / tela 路径读回来，再刷资源
                CheckTela();
                RefreshResources();
                ApplySavedSettings();      // v0.7.2：下拉列表建好之后，再回填高级选项和常用生成参数
                SyncMode();
                StartEnvCheckInBackground();
                ShowAdCard();
                tick = new System.Windows.Forms.Timer();
                tick.Interval = 1000;
                tick.Tick += delegate { UpdateTimer(); };
                tick.Start();
                if (AutoRun)
                {
                    System.Windows.Forms.Timer t2 = new System.Windows.Forms.Timer();
                    t2.Interval = 900;
                    t2.Tick += delegate { t2.Stop(); StartAutoRun(); };
                    t2.Start();
                }
            };
            FormClosing += delegate
            {
                SaveSettingsNow();     // v0.7.2：退出前再存一次，别让最后一步改动丢在心跳后面
                if (worker != null && worker.IsAlive)
                {
                    if (MessageBox.Show(this, "正在生成，确定退出？", "确认", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes)
                        return;
                    cancelRequested = true;
                }
                try { serve.Stop(); } catch { }
            };
        }

        // ---------------- 头部 ----------------

        void BuildHeader()
        {
            Panel head = new Panel();
            headBar = head;   // 顶栏保持纯色（加烟会和内部标签的背景重绘打架，出现色块）
            head.SetBounds(0, 0, 1020, 66);
            head.BackColor = Color.FromArgb(12, 74, 78);
            Controls.Add(head);
            head.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            head.Width = ClientSize.Width;

            Label title = new Label();
            title.Text = "大圣Ai · tela-Studio";
            title.ForeColor = Color.White;
            title.Font = new Font("SimHei", 17f, FontStyle.Bold);
            title.SetBounds(14, 2, 340, 28);
            head.Controls.Add(title);

            Label sub = new Label();
            sub.Text = "sfumato tela · MiniMax-H3 本地推理　·　tela-Studio v" + AppInfo.Version;
            sub.ForeColor = Color.FromArgb(178, 226, 226);
            sub.SetBounds(14, 30, 400, 18);
            head.Controls.Add(sub);

            // 版本口径统一放在左侧导航底部（见 BuildNav），顶栏只留标题与程序路径

            Label l1 = new Label();
            l1.Text = "tela 程序";
            l1.ForeColor = Color.FromArgb(200, 235, 235);
            l1.SetBounds(588, 8, 70, 20);
            head.Controls.Add(l1);

            txtTela = new TextBox();
            txtTela.SetBounds(660, 5, 430, 24);
            txtTela.Text = AppInfo.DefaultTelaExe;
            txtTela.TextChanged += delegate { CheckTela(); };
            txtTela.Enter += delegate { txtTela.SelectAll(); };
            txtTela.LostFocus += delegate { AcceptTelaPath(txtTela.Text); };
            txtTela.AllowDrop = true;
            txtTela.DragEnter += delegate(object s, DragEventArgs e)
            { e.Effect = e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None; };
            txtTela.DragDrop += delegate(object s, DragEventArgs e)
            {
                string[] fs = e.Data.GetData(DataFormats.FileDrop) as string[];
                if (fs != null && fs.Length > 0) AcceptTelaPath(fs[0]);
            };
            head.Controls.Add(txtTela);

            btnPickTela = new Button();
            btnPickTela.Text = "选择";
            btnPickTela.SetBounds(1098, 4, 56, 25);
            btnPickTela.Click += delegate { PickTela(); };
            head.Controls.Add(btnPickTela);

            lblExeState = new Label();
            lblExeState.SetBounds(588, 34, 720, 20);
            lblExeState.Text = "检查中…";
            lblExeState.ForeColor = Color.FromArgb(255, 226, 150);
            head.Controls.Add(lblExeState);

            AddStretch(head, StretchMode.W);
            AddStretch(txtTela, StretchMode.W);
            AddStretch(btnPickTela, StretchMode.MoveX);
            AddStretch(lblExeState, StretchMode.W);
        }

        void AcceptTelaPath(string raw)
        {
            string p = (raw ?? "").Trim().Trim('"');
            if (p.Length == 0) return;
            if (Directory.Exists(p))
            {
                string cand = Path.Combine(p, "tela.exe");
                if (!File.Exists(cand)) cand = Path.Combine(p, "bin", "tela.exe");
                if (File.Exists(cand)) { txtTela.Text = cand; return; }
            }
            if (p != txtTela.Text) txtTela.Text = p;
            CheckTela();
        }

        void PickTela()
        {
            ContextMenuStrip m = new ContextMenuStrip();
            m.ShowImageMargin = false;
            ToolStripMenuItem a = new ToolStripMenuItem("选择 tela.exe 文件…");
            a.Click += delegate
            {
                OpenFileDialog d = new OpenFileDialog();
                d.Filter = "tela 程序|tela.exe|可执行文件|*.exe";
                d.Title = "选择 tela.exe";
                try { d.InitialDirectory = Path.GetDirectoryName(txtTela.Text); } catch { }
                if (d.ShowDialog(this) == DialogResult.OK) txtTela.Text = d.FileName;
            };
            ToolStripMenuItem b = new ToolStripMenuItem("选择 tela 所在的文件夹…");
            b.Click += delegate
            {
                FolderBrowserDialog d = new FolderBrowserDialog();
                d.Description = "选择包含 tela.exe 的文件夹（或解压目录，会自动找 bin\\tela.exe）";
                try { d.SelectedPath = Path.GetDirectoryName(txtTela.Text); } catch { }
                if (d.ShowDialog(this) == DialogResult.OK) AcceptTelaPath(d.SelectedPath);
            };
            m.Items.Add(a);
            m.Items.Add(b);
            m.Show(btnPickTela, new Point(0, btnPickTela.Height));
        }

        void CheckTela()
        {
            if (lblExeState == null) return;
            string p = (txtTela.Text ?? "").Trim().Trim('"');
            if (Directory.Exists(p))
            {
                lblExeState.Text = "这是文件夹，要指到里面的 tela.exe；点「选择」→「选择 tela 所在的文件夹」也行";
                lblExeState.ForeColor = Color.FromArgb(255, 210, 120);
                return;
            }
            if (!File.Exists(p))
            {
                lblExeState.Text = "程序不存在，请重新选择（可粘贴路径或把 tela.exe 拖进来）";
                lblExeState.ForeColor = Color.FromArgb(255, 190, 190);
                return;
            }
            string ver = Core.TelaVersion(p);
            lblExeState.Text = "程序就绪" + (ver.Length > 0 ? "　tela " + ver : "")
                + "　模型目录 " + (Directory.Exists(txtModels.Text) ? "存在" : "未找到") + EnvTail();
            lblExeState.ForeColor = (envReport != null && envReport.HasFatal)
                ? Color.FromArgb(255, 190, 190)
                : Color.FromArgb(170, 255, 210);
            UpdateNavVersionText();
            RefreshAdvancedInfo();
        }

        /// <summary>头部第三行只加一小段环境结论，不抢位置。</summary>
        string EnvTail()
        {
            if (envReport == null) return "";
            if (envReport.HasFatal) return "　环境：× " + envReport.Summary + "（点「环境检测」）";
            if (envReport.WarnCount > 0) return "　环境：! " + envReport.Summary;
            return "　环境：√ " + envReport.Summary;
        }

        void OpenEnvForm()
        {
            using (EnvForm dlg = new EnvForm(txtTela.Text.Trim(), txtModels.Text.Trim()))
            {
                dlg.ShowDialog(this);
                envReport = dlg.Report;
                if (dlg.Changed)
                {
                    try { serve.Stop(); } catch { }
                    Log("环境有更新，已关掉 tela serve（下次生成会重新加载）");
                }
            }
            CheckTela();
            RefreshResources();
        }

        void StartEnvCheckInBackground()
        {
            string exe = txtTela.Text.Trim();
            string md = txtModels.Text.Trim();
            System.Threading.Thread t = new System.Threading.Thread(delegate ()
            {
                try
                {
                    EnvReport r = EnvCheck.Run(exe, md);
                    envReport = r;
                    try { BeginInvoke((Action)delegate { CheckTela(); }); } catch { }
                }
                catch { }
            });
            t.IsBackground = true;
            t.Start();
        }

        // ---------------- 页签 ----------------

        void BuildTabs()
        {
            tabs = new TabControl();
            tabs.SetBounds(186, 74, 1018, 356);
            // 页签目录改到左侧（自己画导航），TabControl 只当内容容器用
            tabs.Appearance = TabAppearance.FlatButtons;
            tabs.SizeMode = TabSizeMode.Fixed;
            tabs.ItemSize = new Size(0, 1);
            tabs.Anchor = AnchorStyles.Top | AnchorStyles.Left;
            tabs.SelectedIndexChanged += delegate { SyncMode(); HighlightNav(); };
            Controls.Add(tabs);
            NativeCtl.RemoveBorder(tabs);   // 去掉 TabControl 自带的白边

            tabRef = new SmokeTabPage("多模态参考 Ref2VA");
            tabRef.BackColor = Color.White;
            tabs.TabPages.Add(tabRef);

            Label r1 = new Label();
            r1.Text = "提示词（中文可用；图→<Picture N>，视频→<Video N>，音频→<Audio N>）";
            r1.SetBounds(12, 6, 900, 20);
            tabRef.Controls.Add(r1);
            txtPromptRef = MakePrompt();
            txtPromptRef.SetBounds(12, 26, 996, 92);
            tabRef.Controls.Add(txtPromptRef);

            // ---- 三个列表：图 / 视频 / 音频 ----
            string[] heads = new string[] { "参考图（最多 9 张）", "参考视频（最多 16 段，含音频轨）", "参考音频（最多 16 段）" };
            int[] xs = new int[] { 12, 336, 660 };
            for (int i = 0; i < 3; i++)
            {
                Label h = new Label();
                h.Text = heads[i];
                h.SetBounds(xs[i], 124, 300, 20);
                tabRef.Controls.Add(h);
            }

            lstRefs = MakeRefList(xs[0], 142, "图");
            lstRefVideos = MakeRefList(xs[1], 142, "视频");
            lstRefAudios = MakeRefList(xs[2], 142, "音频");

            btnAddRef = MakeRefBtn("添加…", xs[0], 222, delegate
            {
                OpenFileDialog d = new OpenFileDialog();
                d.Filter = "图片|*.png;*.jpg;*.jpeg;*.webp;*.bmp";
                d.Multiselect = true;
                d.Title = "选择参考图（第一张是 <Picture 1>）";
                if (d.ShowDialog(this) == DialogResult.OK) foreach (string f in d.FileNames) AddRef(f);
            });
            btnClearRef = MakeRefBtn("清空", xs[0] + 84, 222, delegate { lstRefs.Items.Clear(); RefreshRefHint(); });

            btnAddVideo = MakeRefBtn("添加…", xs[1], 222, delegate
            {
                OpenFileDialog d = new OpenFileDialog();
                d.Filter = "视频|*.mp4;*.webm;*.mov;*.mkv|所有文件|*.*";
                d.Multiselect = true;
                d.Title = "选择参考视频（第一段是 <Video 1>）";
                if (d.ShowDialog(this) == DialogResult.OK) foreach (string f in d.FileNames) AddRefVideo(f);
            });
            btnClearVideo = MakeRefBtn("清空", xs[1] + 84, 222, delegate { lstRefVideos.Items.Clear(); RefreshRefHint(); });

            btnAddAudio = MakeRefBtn("添加…", xs[2], 222, delegate
            {
                OpenFileDialog d = new OpenFileDialog();
                d.Filter = "音频|*.wav;*.mp3;*.m4a;*.flac;*.ogg|所有文件|*.*";
                d.Multiselect = true;
                d.Title = "选择参考音频（第一段是 <Audio 1>）";
                if (d.ShowDialog(this) == DialogResult.OK) foreach (string f in d.FileNames) AddRefAudio(f);
            });
            btnClearAudio = MakeRefBtn("清空", xs[2] + 84, 222, delegate { lstRefAudios.Items.Clear(); RefreshRefHint(); });

            lblRefHint = new Label();
            lblRefHint.Text = "中文路径会自动转存副本，原图/原视频不动";
            lblRefHint.ForeColor = Color.Gray;
            lblRefHint.SetBounds(12, 254, 996, 20);
            tabRef.Controls.Add(lblRefHint);
            RefreshRefHint();   // 启动时就要显示「没选参考＝文生视频」

            chkAspectRef = new CheckBox();
            chkAspectRef.Text = "按首图宽高比（总像素不变，自动对齐 32）";
            chkAspectRef.SetBounds(12, 276, 660, 24);
            tabRef.Controls.Add(chkAspectRef);

            // RefMod：把参考图固化成"角色调制"，比每次丢图更稳
            Label rm1 = new Label();
            rm1.Text = "RefMod（可选，固化角色）";
            rm1.SetBounds(12, 304, 180, 20);
            tabRef.Controls.Add(rm1);

            cboRefMod = new ComboBox();
            cboRefMod.SetBounds(196, 302, 300, 24);
            cboRefMod.DropDownStyle = ComboBoxStyle.DropDownList;
            tabRef.Controls.Add(cboRefMod);

            Label rm2 = new Label();
            rm2.Text = "强度";
            rm2.SetBounds(506, 305, 40, 20);
            tabRef.Controls.Add(rm2);

            numRefModStrength = new NumericUpDown();
            numRefModStrength.SetBounds(548, 302, 64, 24);
            numRefModStrength.DecimalPlaces = 2;
            numRefModStrength.Increment = 0.1m;
            numRefModStrength.Minimum = 0.1m;
            numRefModStrength.Maximum = 2m;
            numRefModStrength.Value = 1m;
            tabRef.Controls.Add(numRefModStrength);

            Button rmBtn = new Button();
            rmBtn.Text = "生成 RefMod…";
            rmBtn.SetBounds(622, 301, 120, 26);
            rmBtn.Click += delegate { OpenRefModDialog(); };
            tabRef.Controls.Add(rmBtn);

            Label rm3 = new Label();
            rm3.Text = "先点「生成 RefMod…」用几张图做一个";
            rm3.ForeColor = Color.Gray;
            rm3.SetBounds(752, 305, 250, 20);
            tabRef.Controls.Add(rm3);
            // 页签只有 356 高，RefMod 行放在 302，别再加东西

            // FL2VA
            tabFL = new SmokeTabPage("首尾帧 FL2VA");
            tabFL.BackColor = Color.White;
            tabs.TabPages.Add(tabFL);

            Label f1 = new Label(); f1.Text = "提示词"; f1.SetBounds(12, 8, 300, 20);
            tabFL.Controls.Add(f1);
            txtPromptFL = MakePrompt();
            txtPromptFL.SetBounds(12, 30, 660, 100);
            tabFL.Controls.Add(txtPromptFL);

            Label f2 = new Label(); f2.Text = "首帧（必填）"; f2.SetBounds(12, 140, 200, 20);
            tabFL.Controls.Add(f2);
            txtFirst = new TextBox(); txtFirst.SetBounds(12, 162, 560, 24);
            tabFL.Controls.Add(txtFirst);
            btnPickFirst = new Button(); btnPickFirst.Text = "选择…"; btnPickFirst.SetBounds(580, 161, 80, 26);
            btnPickFirst.Click += delegate
            {
                OpenFileDialog d = new OpenFileDialog();
                d.Filter = "图片|*.png;*.jpg;*.jpeg;*.webp;*.bmp";
                if (d.ShowDialog(this) == DialogResult.OK) txtFirst.Text = d.FileName;
            };
            tabFL.Controls.Add(btnPickFirst);

            Label f3 = new Label(); f3.Text = "尾帧（可空，空了让它自由收尾）"; f3.SetBounds(12, 192, 400, 20);
            tabFL.Controls.Add(f3);
            txtLast = new TextBox(); txtLast.SetBounds(12, 214, 560, 24);
            tabFL.Controls.Add(txtLast);
            btnPickLast = new Button(); btnPickLast.Text = "选择…"; btnPickLast.SetBounds(580, 213, 80, 26);
            btnPickLast.Click += delegate
            {
                OpenFileDialog d = new OpenFileDialog();
                d.Filter = "图片|*.png;*.jpg;*.jpeg;*.webp;*.bmp";
                if (d.ShowDialog(this) == DialogResult.OK) txtLast.Text = d.FileName;
            };
            tabFL.Controls.Add(btnPickLast);

            Label f4 = new Label();
            f4.Text = "首帧必填；只放首帧也可以跑（尾帧自由生成）";
            f4.ForeColor = Color.Gray; f4.SetBounds(12, 246, 660, 20);
            tabFL.Controls.Add(f4);

            chkAspectFL = new CheckBox();
            chkAspectFL.Text = "按首帧宽高比（总像素不变，自动对齐 32）";
            chkAspectFL.SetBounds(12, 268, 660, 24);
            tabFL.Controls.Add(chkAspectFL);

            // AI 生图（文生图 / 图像编辑）
            tabImg = new SmokeTabPage("AI 生图");
            tabImg.BackColor = Color.White;
            tabs.TabPages.Add(tabImg);

            Label i1 = new Label();
            i1.Text = "提示词（中文可用）";
            i1.SetBounds(12, 6, 600, 20);
            tabImg.Controls.Add(i1);
            txtPromptImg = MakePrompt();
            txtPromptImg.SetBounds(12, 26, 996, 108);
            tabImg.Controls.Add(txtPromptImg);

            rbT2I = new RadioButton();
            rbT2I.Text = "文生图（只给提示词）";
            rbT2I.SetBounds(12, 142, 260, 24);
            rbT2I.Checked = true;
            rbT2I.CheckedChanged += delegate { SyncImgMode(); };
            tabImg.Controls.Add(rbT2I);

            rbImgEdit = new RadioButton();
            rbImgEdit.Text = "图像编辑（给参考图，按提示词改）";
            rbImgEdit.SetBounds(290, 142, 360, 24);
            rbImgEdit.CheckedChanged += delegate { SyncImgMode(); };
            tabImg.Controls.Add(rbImgEdit);

            // 图像编辑：按参考图（第一张）的宽高比出图，总像素量不变
            chkAspectImgEdit = new CheckBox();
            chkAspectImgEdit.Text = "保持参考图宽高比（总像素不变，对齐 32）";
            chkAspectImgEdit.SetBounds(660, 142, 340, 24);
            chkAspectImgEdit.Checked = true;
            // 只在图像编辑下有意义
            chkAspectImgEdit.Enabled = false;
            tabImg.Controls.Add(chkAspectImgEdit);

            Label i2 = new Label();
            i2.Text = "参考图（图像编辑用，最多 4 张；第一张是 <Picture 1>）";
            i2.SetBounds(12, 172, 600, 20);
            tabImg.Controls.Add(i2);
            lstImgRefs = new ListBox();
            lstImgRefs.SetBounds(12, 194, 500, 96);
            lstImgRefs.HorizontalScrollbar = true;
            lstImgRefs.AllowDrop = true;
            lstImgRefs.DragEnter += delegate(object s, DragEventArgs e)
            { e.Effect = e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None; };
            lstImgRefs.DragDrop += delegate(object s, DragEventArgs e)
            {
                string[] fs = e.Data.GetData(DataFormats.FileDrop) as string[];
                if (fs != null) foreach (string f in fs) AddImgRef(f);
            };
            tabImg.Controls.Add(lstImgRefs);

            btnAddImgRef = new Button();
            btnAddImgRef.Text = "添加…";
            btnAddImgRef.SetBounds(12, 296, 80, 26);
            btnAddImgRef.Click += delegate
            {
                OpenFileDialog d = new OpenFileDialog();
                d.Filter = "图片|*.png;*.jpg;*.jpeg;*.webp;*.bmp";
                d.Multiselect = true;
                d.Title = "选择参考图";
                if (d.ShowDialog(this) == DialogResult.OK) foreach (string f in d.FileNames) AddImgRef(f);
            };
            tabImg.Controls.Add(btnAddImgRef);

            btnClearImgRef = new Button();
            btnClearImgRef.Text = "清空";
            btnClearImgRef.SetBounds(96, 296, 70, 26);
            btnClearImgRef.Click += delegate { lstImgRefs.Items.Clear(); };
            tabImg.Controls.Add(btnClearImgRef);

            Label i3 = new Label();
            i3.Text = "文生图建议用 image checkpoint（minimax-h3-image-int4）；图像编辑用 ref2va 也出图。";
            i3.ForeColor = Color.Gray;
            i3.SetBounds(520, 200, 480, 40);
            tabImg.Controls.Add(i3);

            SyncImgMode();

            // ---------------- Viggle 视频编辑 ----------------
            tabViggle = new SmokeTabPage("Viggle 视频编辑");
            tabViggle.BackColor = Color.White;
            tabs.TabPages.Add(tabViggle);

            rbVigSwap = new RadioButton();
            rbVigSwap.Text = "角色互换（把视频里的人换成参考图的人）";
            rbVigSwap.SetBounds(12, 6, 380, 22);
            rbVigSwap.Checked = true;
            tabViggle.Controls.Add(rbVigSwap);

            rbVigEdit = new RadioButton();
            rbVigEdit.Text = "视频剪辑（按提示词改视频内容）";
            rbVigEdit.SetBounds(400, 6, 340, 22);
            tabViggle.Controls.Add(rbVigEdit);

            // 两个都建好之后再挂事件（顺序错了会空引用，进程直接崩）
            rbVigSwap.CheckedChanged += delegate { if (rbVigSwap.Checked) SyncCheckpointToMode(); };
            rbVigEdit.CheckedChanged += delegate { if (rbVigEdit.Checked) SyncCheckpointToMode(); };

            Label v2 = new Label();
            v2.Text = "源视频（必填，带动作/表情的那段）";
            v2.SetBounds(12, 34, 400, 20);
            tabViggle.Controls.Add(v2);
            txtVigSrc = new TextBox();
            txtVigSrc.SetBounds(12, 56, 700, 24);
            tabViggle.Controls.Add(txtVigSrc);
            btnVigSrc = new Button();
            btnVigSrc.Text = "选择…";
            btnVigSrc.SetBounds(720, 55, 80, 26);
            btnVigSrc.Click += delegate
            {
                OpenFileDialog d = new OpenFileDialog();
                d.Filter = "视频|*.mp4;*.webm;*.mov;*.mkv";
                d.Title = "选择源视频";
                if (d.ShowDialog(this) == DialogResult.OK) txtVigSrc.Text = d.FileName;
            };
            tabViggle.Controls.Add(btnVigSrc);

            lblVigSrcInfo = new Label();
            lblVigSrcInfo.SetBounds(808, 58, 180, 20);
            lblVigSrcInfo.ForeColor = Color.Gray;
            tabViggle.Controls.Add(lblVigSrcInfo);
            txtVigSrc.TextChanged += delegate { RefreshVigSrcInfo(true); };

            Label v3 = new Label();
            v3.Text = "参考图（1~2 张：人物 / 造型）";
            v3.SetBounds(12, 86, 400, 20);
            tabViggle.Controls.Add(v3);
            lstVigRefs = new ListBox();
            lstVigRefs.SetBounds(12, 108, 480, 86);
            lstVigRefs.HorizontalScrollbar = true;
            tabViggle.Controls.Add(lstVigRefs);
            btnVigRefAdd = new Button();
            btnVigRefAdd.Text = "添加…";
            btnVigRefAdd.SetBounds(12, 198, 80, 26);
            btnVigRefAdd.Click += delegate
            {
                OpenFileDialog d = new OpenFileDialog();
                d.Filter = "图片|*.png;*.jpg;*.jpeg;*.webp;*.bmp";
                d.Multiselect = true;
                if (d.ShowDialog(this) == DialogResult.OK)
                    foreach (string f in d.FileNames)
                    {
                        if (lstVigRefs.Items.Count >= 2) { Log("Viggle 参考图最多 2 张"); break; }
                        lstVigRefs.Items.Add(f);
                    }
            };
            tabViggle.Controls.Add(btnVigRefAdd);
            btnVigRefClear = new Button();
            btnVigRefClear.Text = "清空";
            btnVigRefClear.SetBounds(100, 198, 70, 26);
            btnVigRefClear.Click += delegate { lstVigRefs.Items.Clear(); };
            tabViggle.Controls.Add(btnVigRefClear);

            Label v4 = new Label();
            v4.Text = "锁定帧 pins（可选，逗号分隔，如 12,184；留空自动）";
            v4.SetBounds(520, 86, 480, 20);
            tabViggle.Controls.Add(v4);
            txtVigPins = new TextBox();
            txtVigPins.SetBounds(520, 108, 200, 24);
            tabViggle.Controls.Add(txtVigPins);

            Label v5 = new Label();
            v5.Text = "需要 Viggle 模型：viggle_remake_swap / viggle_remake_edit（INT8），用「下载…」补。";
            v5.ForeColor = Color.Gray;
            v5.SetBounds(520, 140, 480, 40);
            tabViggle.Controls.Add(v5);

            // 按源视频宽高比出片：默认勾上，竖屏视频不会被拉成横屏
            chkAspectVig = new CheckBox();
            chkAspectVig.Text = "保持源视频宽高比（总像素不变，对齐 32）";
            chkAspectVig.SetBounds(520, 186, 470, 24);
            chkAspectVig.Checked = true;
            tabViggle.Controls.Add(chkAspectVig);

            Label v7 = new Label();
            v7.Text = "锁定帧保持到进度";
            v7.SetBounds(740, 86, 140, 20);
            tabViggle.Controls.Add(v7);
            numKeyUntil = new NumericUpDown();
            numKeyUntil.SetBounds(740, 108, 70, 24);
            numKeyUntil.DecimalPlaces = 2;
            numKeyUntil.Increment = 0.1m;
            numKeyUntil.Minimum = 0m;
            numKeyUntil.Maximum = 1m;
            numKeyUntil.Value = 0.9m;
            tabViggle.Controls.Add(numKeyUntil);
            Label v8 = new Label();
            v8.Text = "0.9 = 前 4 步锁着，后面放开";
            v8.ForeColor = Color.Gray;
            v8.SetBounds(816, 111, 220, 20);
            tabViggle.Controls.Add(v8);

            Label v6 = new Label();
            v6.Text = "提示词（中文可用）";
            v6.SetBounds(12, 230, 400, 20);
            tabViggle.Controls.Add(v6);
            txtPromptVig = MakePrompt();
            txtPromptVig.SetBounds(12, 252, 996, 60);
            tabViggle.Controls.Add(txtPromptVig);

            BuildInpaintTab();
            BuildBoardTab();
        }

        // ---------------- 第 5 页签：局部重绘 / 人脸修复 ----------------

        /// <summary>局部重绘页签是否显示。用户反馈「功能不好用，先隐藏」（v0.4.2 起为 false）。
        /// 代码和页面都留着，改回 true 就重新出现，不用恢复别的。</summary>
        public static readonly bool InpaintTabVisible = false;

        void BuildInpaintTab()
        {
            tabInpaint = new SmokeTabPage("局部重绘");
            tabInpaint.BackColor = Color.White;
            if (InpaintTabVisible) tabs.TabPages.Add(tabInpaint);

            Label c1 = new Label();
            c1.Text = "底图（要改的图，必填；拖进来也行）";
            c1.SetBounds(12, 8, 400, 20);
            tabInpaint.Controls.Add(c1);

            txtCanvas = new TextBox();
            txtCanvas.SetBounds(12, 30, 700, 24);
            txtCanvas.AllowDrop = true;
            txtCanvas.DragEnter += delegate(object s, DragEventArgs e)
            { e.Effect = e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None; };
            txtCanvas.DragDrop += delegate(object s, DragEventArgs e)
            {
                string[] fs = e.Data.GetData(DataFormats.FileDrop) as string[];
                if (fs != null && fs.Length > 0) txtCanvas.Text = fs[0];
            };
            txtCanvas.TextChanged += delegate { UpdateSizeLabel(); };
            tabInpaint.Controls.Add(txtCanvas);

            btnPickCanvas = new Button();
            btnPickCanvas.Text = "选择…";
            btnPickCanvas.SetBounds(720, 29, 80, 26);
            btnPickCanvas.Click += delegate
            {
                OpenFileDialog d = new OpenFileDialog();
                d.Filter = "图片|*.png;*.jpg;*.jpeg;*.webp;*.bmp";
                if (d.ShowDialog(this) == DialogResult.OK) txtCanvas.Text = d.FileName;
            };
            tabInpaint.Controls.Add(btnPickCanvas);

            Label c2 = new Label();
            c2.Text = "蒙版（白色 = 要重绘的区域，必填）";
            c2.SetBounds(12, 62, 500, 20);
            tabInpaint.Controls.Add(c2);

            txtMask = new TextBox();
            txtMask.SetBounds(12, 84, 560, 24);
            tabInpaint.Controls.Add(txtMask);

            btnMakeMask = new Button();
            btnMakeMask.Text = "框选生成…";
            btnMakeMask.SetBounds(580, 83, 100, 26);
            btnMakeMask.Font = new Font("Microsoft YaHei UI", 9f, FontStyle.Bold);
            btnMakeMask.Click += delegate { MakeMask(); };
            tabInpaint.Controls.Add(btnMakeMask);

            btnPickMask = new Button();
            btnPickMask.Text = "已有蒙版…";
            btnPickMask.SetBounds(688, 83, 100, 26);
            btnPickMask.Click += delegate
            {
                OpenFileDialog d = new OpenFileDialog();
                d.Filter = "图片|*.png;*.jpg;*.jpeg;*.bmp";
                if (d.ShowDialog(this) == DialogResult.OK) txtMask.Text = d.FileName;
            };
            tabInpaint.Controls.Add(btnPickMask);

            Label c3 = new Label();
            c3.Text = "重绘强度";
            c3.SetBounds(12, 118, 70, 20);
            tabInpaint.Controls.Add(c3);

            numDenoise = new NumericUpDown();
            numDenoise.SetBounds(84, 116, 70, 24);
            numDenoise.DecimalPlaces = 2;
            numDenoise.Increment = 0.05m;
            numDenoise.Minimum = 0m;
            numDenoise.Maximum = 1m;
            numDenoise.Value = 0.60m;
            tabInpaint.Controls.Add(numDenoise);

            lblDenoiseHint = new Label();
            lblDenoiseHint.ForeColor = Color.Gray;
            lblDenoiseHint.SetBounds(160, 120, 260, 20);
            tabInpaint.Controls.Add(lblDenoiseHint);
            numDenoise.ValueChanged += delegate { RefreshDenoiseHint(); };
            RefreshDenoiseHint();

            chkFaceFix = new CheckBox();
            chkFaceFix.Text = "人脸修复（FaceFix：把蒙版区域裁出来放大重绘再贴回，人脸更清楚）";
            chkFaceFix.SetBounds(390, 117, 600, 24);
            tabInpaint.Controls.Add(chkFaceFix);

            chkDiffDiff = new CheckBox();
            chkDiffDiff.Text = "差分扩散（DiffDiffusion，边缘更稳，慢一点）";
            chkDiffDiff.SetBounds(12, 146, 400, 24);
            tabInpaint.Controls.Add(chkDiffDiff);

            Label c4 = new Label();
            c4.Text = "提示词（描述重绘后应该长什么样）";
            c4.SetBounds(12, 174, 400, 20);
            tabInpaint.Controls.Add(c4);

            txtPromptInp = MakePrompt();
            txtPromptInp.SetBounds(12, 196, 996, 120);
            tabInpaint.Controls.Add(txtPromptInp);

            Label c5 = new Label();
            c5.Text = "说明：尺寸按底图（宽高对齐 32）。默认参数已按「加物体」调好（强度 0.85 / 高质量 / 差分扩散）；框要往头顶上方多留空间。";
            c5.ForeColor = Color.Gray;
            c5.SetBounds(12, 322, 996, 20);
            tabInpaint.Controls.Add(c5);
        }

        void MakeMask()
        {
            string canvas = txtCanvas.Text.Trim();
            if (canvas.Length == 0 || !File.Exists(canvas)) { MessageBox.Show(this, "先选一张底图", "提示"); return; }
            using (MaskDialog d = new MaskDialog(canvas))
            {
                if (d.ShowDialog(this) != DialogResult.OK) return;
                txtMask.Text = d.MaskPath + d.MaskSuffix;   // 后缀是 :invert / :feather=N，直接给 tela
                Log("已生成蒙版：" + d.MaskPath + d.MaskSuffix);
            }
        }

        // ---------------- 第 6 页签：分镜 ----------------

        void BuildBoardTab()
        {
            tabBoard = new SmokeTabPage("分镜");
            tabBoard.BackColor = Color.White;
            tabs.TabPages.Add(tabBoard);

            Label b0 = new Label();
            b0.Text = "镜头列表（按顺序生成，最后拼成一个 mp4）";
            b0.SetBounds(12, 6, 400, 20);
            tabBoard.Controls.Add(b0);

            lstShots = new ListBox();
            lstShots.SetBounds(12, 26, 450, 196);
            lstShots.HorizontalScrollbar = true;
            lstShots.SelectedIndexChanged += delegate { SelectShot(); };
            tabBoard.Controls.Add(lstShots);

            btnShotAdd = new Button(); btnShotAdd.Text = "新镜头";
            btnShotAdd.SetBounds(12, 228, 80, 26);
            btnShotAdd.Click += delegate { AddShot(); };
            tabBoard.Controls.Add(btnShotAdd);

            btnShotDup = new Button(); btnShotDup.Text = "复制";
            btnShotDup.SetBounds(98, 228, 60, 26);
            btnShotDup.Click += delegate { DuplicateShot(); };
            tabBoard.Controls.Add(btnShotDup);

            btnShotDel = new Button(); btnShotDel.Text = "删除";
            btnShotDel.SetBounds(164, 228, 60, 26);
            btnShotDel.Click += delegate { DeleteShot(); };
            tabBoard.Controls.Add(btnShotDel);

            btnShotUp = new Button(); btnShotUp.Text = "上移";
            btnShotUp.SetBounds(230, 228, 60, 26);
            btnShotUp.Click += delegate { MoveShot(-1); };
            tabBoard.Controls.Add(btnShotUp);

            btnShotDown = new Button(); btnShotDown.Text = "下移";
            btnShotDown.SetBounds(296, 228, 60, 26);
            btnShotDown.Click += delegate { MoveShot(1); };
            tabBoard.Controls.Add(btnShotDown);

            btnShotExport = new Button(); btnShotExport.Text = "导出 storyboard.json";
            btnShotExport.SetBounds(362, 228, 100, 26);
            btnShotExport.Click += delegate { ExportStoryboard(); };
            tabBoard.Controls.Add(btnShotExport);

            Label b1 = new Label();
            b1.Text = "当前镜头：提示词";
            b1.SetBounds(478, 6, 300, 20);
            tabBoard.Controls.Add(b1);

            TextBox tb = MakePrompt();
            txtBoardPrompt = tb;
            tb.SetBounds(478, 28, 510, 108);
            tabBoard.Controls.Add(tb);

            Label b2 = new Label(); b2.Text = "时长(秒)";
            b2.SetBounds(478, 144, 70, 20);
            tabBoard.Controls.Add(b2);

            numShotSec = new NumericUpDown();
            numShotSec.SetBounds(546, 142, 70, 24);
            numShotSec.DecimalPlaces = 2;
            numShotSec.Increment = 0.25m;
            numShotSec.Minimum = 0.5m;
            numShotSec.Maximum = 30m;
            numShotSec.Value = 2m;
            tabBoard.Controls.Add(numShotSec);

            chkShotChain = new CheckBox();
            chkShotChain.Text = "接上一镜（用上一镜最后一帧当首帧）";
            chkShotChain.SetBounds(626, 143, 300, 24);
            chkShotChain.Checked = true;
            tabBoard.Controls.Add(chkShotChain);

            Label b3 = new Label(); b3.Text = "首帧(可选)";
            b3.SetBounds(478, 174, 80, 20);
            tabBoard.Controls.Add(b3);

            txtBoardFirst = new TextBox();
            txtBoardFirst.SetBounds(556, 172, 350, 24);
            tabBoard.Controls.Add(txtBoardFirst);

            Button bf = new Button();
            bf.Text = "选择…";
            bf.SetBounds(912, 171, 76, 26);
            bf.Click += delegate
            {
                OpenFileDialog d = new OpenFileDialog();
                d.Filter = "图片|*.png;*.jpg;*.jpeg;*.webp;*.bmp";
                if (d.ShowDialog(this) == DialogResult.OK) txtBoardFirst.Text = d.FileName;
            };
            tabBoard.Controls.Add(bf);

            Label b4 = new Label(); b4.Text = "参考图(可选)";
            b4.SetBounds(478, 204, 90, 20);
            tabBoard.Controls.Add(b4);

            lstShotRefs = new ListBox();
            lstShotRefs.SetBounds(478, 224, 400, 66);
            lstShotRefs.HorizontalScrollbar = true;
            tabBoard.Controls.Add(lstShotRefs);

            btnShotRefAdd = new Button();
            btnShotRefAdd.Text = "添加…";
            btnShotRefAdd.SetBounds(886, 224, 102, 26);
            btnShotRefAdd.Click += delegate
            {
                OpenFileDialog d = new OpenFileDialog();
                d.Filter = "图片|*.png;*.jpg;*.jpeg;*.webp;*.bmp";
                d.Multiselect = true;
                if (d.ShowDialog(this) == DialogResult.OK)
                    foreach (string f in d.FileNames)
                        if (lstShotRefs.Items.Count < 9) lstShotRefs.Items.Add(f);
            };
            tabBoard.Controls.Add(btnShotRefAdd);

            btnShotRefClear = new Button();
            btnShotRefClear.Text = "清空";
            btnShotRefClear.SetBounds(886, 254, 102, 26);
            btnShotRefClear.Click += delegate { lstShotRefs.Items.Clear(); };
            tabBoard.Controls.Add(btnShotRefClear);

            Label b5 = new Label(); b5.Text = "RefMod(可选)";
            b5.SetBounds(478, 296, 90, 20);
            tabBoard.Controls.Add(b5);

            cboShotRefMod = new ComboBox();
            cboShotRefMod.SetBounds(570, 294, 260, 24);
            cboShotRefMod.DropDownStyle = ComboBoxStyle.DropDownList;
            tabBoard.Controls.Add(cboShotRefMod);

            btnShotApply = new Button();
            btnShotApply.Text = "存回当前镜头";
            btnShotApply.SetBounds(840, 293, 148, 26);
            btnShotApply.Font = new Font("Microsoft YaHei UI", 9f, FontStyle.Bold);
            btnShotApply.Click += delegate { ApplyShot(); };
            tabBoard.Controls.Add(btnShotApply);

            Label b6 = new Label();
            b6.Text = "提示：每镜提示词独立；勾「接上一镜」会把上一镜最后一帧当首帧，故事才连得上。";
            b6.ForeColor = Color.Gray;
            b6.SetBounds(12, 262, 460, 40);
            tabBoard.Controls.Add(b6);
        }

        // ---- 分镜数据操作 ----

        string CurrentMode()
        {
            // 按页签对象认，不按序号：局部重绘页签隐藏后序号会整体前移
            TabPage t = tabs.SelectedTab;
            if (t == tabFL) return "fl2va";
            if (t == tabImg) return "image";
            if (t == tabViggle) return "viggle";
            if (t == tabInpaint) return "inpaint";
            if (t == tabBoard) return "board";
            if (t == tabUpscale) return "upscale";
            if (t == tabControl) return "control";
            if (t == tabAdv) return "adv";
            return "ref2va";
        }

        /// <summary>按名字切页签；页签没显示（如局部重绘）就返回 false，不做任何事。</summary>
        bool SelectTab(string name)
        {
            TabPage tp = null;
            switch ((name ?? "").ToLowerInvariant())
            {
                case "ref2va": tp = tabRef; break;
                case "fl2va": tp = tabFL; break;
                case "image": tp = tabImg; break;
                case "viggle": tp = tabViggle; break;
                case "inpaint": tp = tabInpaint; break;
                case "board": tp = tabBoard; break;
                case "upscale": tp = tabUpscale; break;
                case "control": tp = tabControl; break;
                case "adv": tp = tabAdv; break;
            }
            if (tp == null || !tabs.TabPages.Contains(tp)) return false;
            tabs.SelectedTab = tp;
            return true;
        }

        void RefreshShotList()
        {
            if (lstShots == null) return;
            int keep = lstShots.SelectedIndex;
            lstShots.BeginUpdate();
            lstShots.Items.Clear();
            for (int i = 0; i < shots.Count; i++) lstShots.Items.Add(shots[i].Label(i));
            lstShots.EndUpdate();
            if (shots.Count > 0)
            {
                if (keep < 0 || keep >= shots.Count) keep = 0;
                lstShots.SelectedIndex = keep;
            }
        }

        void AddShot()
        {
            ApplyShot();
            Shot s = new Shot();
            s.Prompt = "";
            s.Frames = Core.SnapFrames((int)Math.Round((double)numShotSec.Value * 24));
            s.Chain = chkShotChain.Checked;
            shots.Add(s);
            RefreshShotList();
            lstShots.SelectedIndex = shots.Count - 1;
        }

        void DuplicateShot()
        {
            if (shotIndex < 0 || shotIndex >= shots.Count) return;
            ApplyShot();
            Shot src = shots[shotIndex];
            Shot s = new Shot();
            s.Prompt = src.Prompt; s.Frames = src.Frames; s.FirstFrame = src.FirstFrame;
            s.RefMod = src.RefMod; s.RefModStrength = src.RefModStrength; s.Chain = src.Chain;
            s.Refs = new List<string>(src.Refs);
            shots.Insert(shotIndex + 1, s);
            RefreshShotList();
            lstShots.SelectedIndex = shotIndex + 1;
        }

        void DeleteShot()
        {
            if (shotIndex < 0 || shotIndex >= shots.Count) return;
            shots.RemoveAt(shotIndex);
            shotIndex = -1;
            RefreshShotList();
        }

        void MoveShot(int delta)
        {
            if (shotIndex < 0) return;
            int j = shotIndex + delta;
            if (j < 0 || j >= shots.Count) return;
            Shot a = shots[shotIndex];
            shots[shotIndex] = shots[j];
            shots[j] = a;
            RefreshShotList();
            lstShots.SelectedIndex = j;
        }

        void SelectShot()
        {
            int i = lstShots.SelectedIndex;
            shotIndex = i;
            if (i < 0 || i >= shots.Count) return;
            Shot s = shots[i];
            txtBoardPrompt.Text = s.Prompt;
            numShotSec.Value = (decimal)Math.Max(0.5, Math.Min(30.0, Core.FramesToSeconds(s.Frames)));
            chkShotChain.Checked = s.Chain;
            txtBoardFirst.Text = s.FirstFrame;
            lstShotRefs.Items.Clear();
            foreach (string r in s.Refs) lstShotRefs.Items.Add(r);
            SelectComboItem(cboShotRefMod, s.RefMod);
        }

        void ApplyShot()
        {
            if (shotIndex < 0 || shotIndex >= shots.Count) return;
            Shot s = shots[shotIndex];
            s.Prompt = txtBoardPrompt.Text.Trim();
            s.Frames = Core.SnapFrames((int)Math.Round((double)numShotSec.Value * 24));
            s.Chain = chkShotChain.Checked;
            s.FirstFrame = txtBoardFirst.Text.Trim();
            s.Refs.Clear();
            foreach (object o in lstShotRefs.Items) s.Refs.Add(o.ToString());
            s.RefMod = ComboValue(cboShotRefMod);
            s.RefModStrength = 1.0;
            int i = shotIndex;
            lstShots.BeginUpdate();
            lstShots.Items[i] = s.Label(i);
            lstShots.EndUpdate();
        }

        static void SelectComboItem(ComboBox c, string value)
        {
            if (c == null) return;
            if (string.IsNullOrEmpty(value)) { c.SelectedIndex = 0; return; }
            for (int i = 0; i < c.Items.Count; i++)
                if (c.Items[i].ToString() == value) { c.SelectedIndex = i; return; }
            c.SelectedIndex = 0;
        }

        static string ComboValue(ComboBox c)
        {
            if (c == null || c.SelectedIndex <= 0) return "";
            return c.SelectedItem.ToString();
        }

        void ExportStoryboard()
        {
            if (shots.Count == 0) { MessageBox.Show(this, "还没有镜头", "提示"); return; }
            ApplyShot();
            try
            {
                List<object> arr = new List<object>();
                foreach (Shot s in shots)
                {
                    Dictionary<string, object> o = new Dictionary<string, object>();
                    o["prompt"] = s.Prompt;
                    o["frames"] = s.Frames;
                    if (s.Refs.Count > 0) o["ref"] = s.Refs.ToArray();
                    if (!string.IsNullOrEmpty(s.FirstFrame)) o["first_frame"] = s.FirstFrame;
                    if (!string.IsNullOrEmpty(s.RefMod)) o["refmod"] = s.RefMod;
                    o["chain"] = s.Chain;
                    arr.Add(o);
                }
                string path = Core.UniquePath(Path.Combine(AppInfo.DataDir, "storyboard.json"));
                File.WriteAllText(path, Core.ToJson(arr), new UTF8Encoding(false));
                Log("已导出：" + path + "（可直接给命令行 tela render --shots @" + path + "）");
                MessageBox.Show(this, "已导出：\r\n" + path, "完成");
            }
            catch (Exception ex) { MessageBox.Show(this, "导出失败：" + ex.Message, "提示"); }
        }


        void SyncImgMode()
        {
            if (lstImgRefs == null) return;
            bool edit = rbImgEdit != null && rbImgEdit.Checked;
            lstImgRefs.Enabled = edit;
            btnAddImgRef.Enabled = edit;
            btnClearImgRef.Enabled = edit;
            if (chkAspectImgEdit != null) chkAspectImgEdit.Enabled = edit;
        }

        void AddImgRef(string f)
        {
            if (lstImgRefs.Items.Count >= 4) { Log("图像编辑参考图最多 4 张"); return; }
            lstImgRefs.Items.Add(f);
        }

        TextBox MakePrompt()
        {
            TextBox t = new TextBox();
            t.Multiline = true;
            t.ScrollBars = ScrollBars.Vertical;
            t.Font = new Font("Microsoft YaHei UI", 9.5f);
            DarkScroll.Attach(t);
            return t;
        }

        void AddRef(string f)
        {
            if (lstRefs.Items.Count >= 9) { Log("参考图最多 9 张"); return; }
            lstRefs.Items.Add(f);
            RefreshRefHint();
        }

        void AddRefVideo(string f)
        {
            // tela 0.5.20 起单次 Ref2VA 最多 16 段参考视频
            if (lstRefVideos.Items.Count >= 16) { Log("参考视频最多 16 段（tela 0.5.20 上限）"); return; }
            lstRefVideos.Items.Add(f);
            RefreshRefHint();
        }

        void AddRefAudio(string f)
        {
            if (lstRefAudios.Items.Count >= 16) { Log("参考音频最多 16 段（tela 0.5.20 上限）"); return; }
            lstRefAudios.Items.Add(f);
            RefreshRefHint();
        }

        ListBox MakeRefList(int x, int y, string kind)
        {
            ListBox lb = new ListBox();
            lb.SetBounds(x, y, 300, 86);
            lb.HorizontalScrollbar = true;
            lb.AllowDrop = true;
            lb.DragEnter += delegate(object s, DragEventArgs e)
            { e.Effect = e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None; };
            lb.DragDrop += delegate(object s, DragEventArgs e)
            {
                string[] fs = e.Data.GetData(DataFormats.FileDrop) as string[];
                if (fs != null) foreach (string f in fs) AddByKind(f, kind);
            };
            tabRef.Controls.Add(lb);
            DarkScroll.Attach(lb);
            return lb;
        }

        void AddByKind(string f, string kind)
        {
            string ext = Path.GetExtension(f).ToLowerInvariant();
            if (ext == ".mp4" || ext == ".webm" || ext == ".mov" || ext == ".mkv") AddRefVideo(f);
            else if (ext == ".wav" || ext == ".mp3" || ext == ".m4a" || ext == ".flac" || ext == ".ogg") AddRefAudio(f);
            else AddRef(f);
        }

        Button MakeRefBtn(string text, int x, int y, EventHandler click)
        {
            Button b = new Button();
            b.Text = text;
            b.SetBounds(x, y, 80, 26);
            b.Click += click;
            tabRef.Controls.Add(b);
            return b;
        }

        void RefreshRefHint()
        {
            if (lblRefHint == null) return;
            int ni = lstRefs.Items.Count, nv = lstRefVideos.Items.Count, na = lstRefAudios.Items.Count;
            if (ni + nv + na == 0)
            {
                // 一张参考都不给 = 文生视频（T2VA），不需要参考图
                lblRefHint.Text = "图 0 / 9　视频 0 / 16　音频 0 / 16　→ 不选参考就是文生视频（T2VA），只写提示词就行";
            }
            else
            {
                lblRefHint.Text = "图 " + ni + " / 9　视频 " + nv + " / 16　音频 " + na + " / 16"
                    + "　（中文路径自动转存副本，原文件不动）";
            }
        }

        /// <summary>
        /// 读源视频帧数：Viggle 重制的输出帧数不能超过源视频（tela 会报
        /// 「remake guide has 73 frames, 124 needed」）。
        /// autoFit = true 时顺手把「时长」压到源视频长度以内。
        /// </summary>
        void RefreshVigSrcInfo(bool autoFit)
        {
            if (lblVigSrcInfo == null) return;
            string v = txtVigSrc.Text.Trim();
            if (v.Length == 0)
            {
                vigSrcFrames = 0; lastVigProbe = "";
                lblVigSrcInfo.Text = "";
                return;
            }
            if (!autoFit && v == lastVigProbe) return;
            lastVigProbe = v;
            if (!File.Exists(v))
            {
                vigSrcFrames = 0;
                lblVigSrcInfo.Text = "文件不存在";
                lblVigSrcInfo.ForeColor = Color.Firebrick;
                return;
            }
            double sec;
            int n = EnvFixer.VideoFrameCount(v, out sec);
            vigSrcFrames = n;
            if (n <= 0)
            {
                lblVigSrcInfo.Text = "读不出帧数";
                lblVigSrcInfo.ForeColor = Color.Gray;
                return;
            }
            lblVigSrcInfo.Text = n + " 帧 · " + sec.ToString("0.00") + " 秒";
            lblVigSrcInfo.ForeColor = Color.FromArgb(20, 110, 60);
            if (autoFit && numSec != null)
            {
                int fit = Core.SnapFramesAtMost(n);
                if (fit > 0 && (int)Math.Round((double)numSec.Value * 24) > fit)
                {
                    numSec.Value = (decimal)Core.FramesToSeconds(fit);
                    Log("时长按源视频改成 " + fit + " 帧（" + Core.FramesToSeconds(fit).ToString("0.00")
                        + " 秒）：源视频只有 " + n + " 帧");
                }
            }
        }

        // ---------------- 参数 ----------------

        void BuildParams()
        {
            SmokeSurface p = new SmokeSurface();
            paramPanel = p;
            p.SetBounds(186, 436, 1018, 226);
            p.BackColor = Color.White;
            p.Anchor = AnchorStyles.Top | AnchorStyles.Left;
            Controls.Add(p);
            p.BorderStyle = BorderStyle.None;   // 白边就是它画的，去掉

            int y = 10;
            // 分辨率 = 宽高比 + 百万像素（对齐 32）。numW/numH 内部照旧，算出来的值写进去。
            lblAspect = MkLabel(p, "宽高比", 10, y);
            cboAspect = new ComboBox();
            cboAspect.SetBounds(64, y - 3, 132, 24);
            cboAspect.DropDownStyle = ComboBoxStyle.DropDownList;
            cboAspect.Items.AddRange(new object[]
            {
                "1:1 方形",
                "16:9 横屏宽", "9:16 竖屏手机",
                "4:3 横屏标准", "3:4 竖屏标准",
                "3:2 横屏照片", "2:3 竖屏照片",
                "21:9 超宽", "9:21 超竖",
                "5:4 横屏", "4:5 竖屏",
            });
            cboAspect.SelectedIndex = 1;                 // 16:9
            cboAspect.SelectedIndexChanged += delegate { ApplyAspectChoice(); };
            p.Controls.Add(cboAspect);

            lblMP = MkLabel(p, "百万像素", 202, y);
            // 生视频默认 1 MP；切到「AI 生图」页默认 16 MP（两套各自记，见 SyncMode）
            numMP = MkNum(p, 268, y - 3, 64, 0.01m, 64m, 0.05m, (decimal)Core.DefaultMpVideo);
            numMP.DecimalPlaces = 2;
            numMP.ValueChanged += delegate { ApplyAspectChoice(); };
            ToolTip tipMP = new ToolTip();
            tipMP.SetToolTip(numMP, "总像素量，可以直接填。生视频默认 1 MP（16:9 ≈ 1344×736）；生图默认 16 MP（越大多占显存）");

            numW = MkNum(p, 1000, y - 3, 70, 64, 8192, 32, 832);   // 隐藏，只做内部值
            numW.Visible = false;
            numH = MkNum(p, 1080, y - 3, 70, 64, 8192, 32, 480);
            numH.Visible = false;

            lblSize = new Label();
            // 关掉自动宽度：否则文字一长，SetBounds 的宽度无效，
            // 标签会一路盖住右边的「步数」控件（v0.4.1 修）
            lblSize.AutoSize = false;
            lblSize.AutoEllipsis = true;   // 万一放不下就显示"…"，不会硬裁一半
            lblSize.SetBounds(336, y, 136, 20);
            lblSize.ForeColor = Color.FromArgb(120, 225, 160);
            p.Controls.Add(lblSize);
            ToolTip tipSize = new ToolTip();
            tipSize.SetToolTip(lblSize, "局部重绘：输出尺寸＝底图尺寸，宽高各自向下对齐 32");

            lblSec = MkLabel(p, "时长(秒)", 476, y);
            numSec = MkNum(p, 538, y - 3, 64, 0.25m, 40m, 0.25m, 2m);
            numSec.DecimalPlaces = 2;
            lblFps = new Label();
            lblFps.SetBounds(608, y, 116, 20);
            lblFps.ForeColor = Color.Gray;
            p.Controls.Add(lblFps);
            ToolTip tipFps = new ToolTip();
            tipFps.SetToolTip(lblFps, "tela 只支持 17k+5 帧（22/39/56/73/124/141…），你填的秒数会自动对齐到最近的标准帧数");
            tipFps.SetToolTip(numSec, "填秒数；实际帧数看右边（tela 只认 17k+5 帧）");
            numSec.ValueChanged += delegate { RefreshFps(); };
            RefreshFps();

            MkLabel(p, "步数", 730, y);
            numSteps = MkNum(p, 772, y - 3, 58, 1, 50, 1, 5);

            MkLabel(p, "种子", 838, y);
            numSeed = MkNum(p, 880, y - 3, 68, -1, 2147483647, 1, -1);
            ApplyAspectChoice();

            y = 44;
            MkLabel(p, "模型", 10, y);
            cboCkpt = new ComboBox();
            cboCkpt.SetBounds(70, y - 3, 340, 24);
            cboCkpt.DropDownStyle = ComboBoxStyle.DropDownList;
            p.Controls.Add(cboCkpt);

            MkLabel(p, "LoRA", 430, y);
            cboLora = new ComboBox();
            cboLora.SetBounds(478, y - 3, 380, 24);
            cboLora.DropDownStyle = ComboBoxStyle.DropDownList;
            cboLora.SelectedIndexChanged += delegate { RefreshLoraHint(); };
            p.Controls.Add(cboLora);

            btnMoreLoras = new Button();
            btnMoreLoras.Text = "多 LoRA…";
            btnMoreLoras.SetBounds(866, y - 4, 110, 26);
            btnMoreLoras.Click += delegate { EditMoreLoras(); };
            p.Controls.Add(btnMoreLoras);

            MkLabel(p, "模型目录", 10, y + 34);
            txtModels = new TextBox();
            txtModels.SetBounds(86, y + 31, 500, 24);
            txtModels.Text = AppInfo.DefaultModels;
            txtModels.LostFocus += delegate { RefreshResources(); CheckTela(); };
            p.Controls.Add(txtModels);
            btnPickModels = new Button(); btnPickModels.Text = "选择…";
            btnPickModels.SetBounds(594, y + 30, 70, 26);
            btnPickModels.Click += delegate
            {
                FolderBrowserDialog d = new FolderBrowserDialog();
                d.Description = "选择模型根目录（含 diffusion_models / text_encoders / vae / loras）";
                try { d.SelectedPath = txtModels.Text; } catch { }
                if (d.ShowDialog(this) == DialogResult.OK) { txtModels.Text = d.SelectedPath; RefreshResources(); CheckTela(); }
            };
            p.Controls.Add(btnPickModels);

            lblLoraHint = new Label();
            lblLoraHint.Text = "";
            lblLoraHint.ForeColor = Color.Gray;
            lblLoraHint.SetBounds(674, y + 34, 320, 20);
            p.Controls.Add(lblLoraHint);

            // ---- 第 4 行：画质相关 ----
            y = 112;
            MkLabel(p, "采样器", 10, y);
            cboSampler = new ComboBox();
            cboSampler.SetBounds(68, y - 3, 104, 24);
            cboSampler.DropDownStyle = ComboBoxStyle.DropDownList;
            cboSampler.Items.AddRange(new object[] { "lcm 快速", "euler 质量", "piflow" });
            cboSampler.SelectedIndex = 0;
            p.Controls.Add(cboSampler);

            MkLabel(p, "CFG", 180, y);
            numCfg = MkNum(p, 216, y - 3, 52, 1m, 20m, 0.5m, 1m);
            numCfg.DecimalPlaces = 1;

            MkLabel(p, "CRF", 278, y);
            numCrf = MkNum(p, 312, y - 3, 50, 0, 51, 1, 16);

            MkLabel(p, "质量档", 372, y);
            cboQuality = new ComboBox();
            cboQuality.SetBounds(424, y - 3, 230, 24);
            cboQuality.DropDownStyle = ComboBoxStyle.DropDownList;
            cboQuality.Items.AddRange(new object[] {
                "自定义",
                "快速（lcm 5 步，约 10 秒）",
                "标准（euler 12 步 + CFG 3，约 40 秒）",
                "高质量（euler 20 步 + CFG 3，约 75 秒）"
            });
            cboQuality.SelectedIndex = 0;
            cboQuality.SelectedIndexChanged += delegate { ApplyQualityPreset(); };
            p.Controls.Add(cboQuality);

            Label qh = new Label();
            qh.Text = "有重影 → 用「质量档」";
            qh.ForeColor = Color.Gray;
            qh.SetBounds(662, y, 200, 20);
            p.Controls.Add(qh);

            // ---- 第 5 行：参考缓存 + 显存/内存预算 ----
            MkLabel(p, "参考缓存", 10, 154);
            cboRefCache = new ComboBox();
            cboRefCache.SetBounds(76, 151, 120, 24);
            cboRefCache.DropDownStyle = ComboBoxStyle.DropDownList;
            cboRefCache.Items.AddRange(new object[] { "关闭", "auto", "dna", "dna:0,3" });
            cboRefCache.SelectedIndex = 0;
            p.Controls.Add(cboRefCache);

            Label rcHint = new Label();
            rcHint.Text = "DnA：同批图复用编码，更快";
            rcHint.ForeColor = Color.Gray;
            rcHint.SetBounds(202, 154, 270, 20);
            p.Controls.Add(rcHint);

            MkLabel(p, "显存预算", 478, 154);
            numVram = MkNum(p, 544, 151, 64, 0, 96000, 512, 0);
            Label vh = new Label();
            vh.Text = "MB · 0=自动";
            vh.ForeColor = Color.Gray;
            vh.SetBounds(612, 154, 90, 20);
            p.Controls.Add(vh);

            MkLabel(p, "内存上限", 706, 154);
            numRamLimit = MkNum(p, 772, 151, 64, 0, 256000, 1024, 0);
            Label rh = new Label();
            rh.Text = "MB · 0=自动";
            rh.ForeColor = Color.Gray;
            rh.SetBounds(840, 154, 90, 20);
            p.Controls.Add(rh);

            ToolTip tipMem = new ToolTip();
            tipMem.SetToolTip(numVram, "tela 能用多少显存。0=自动（按当前空闲显存算，并留 1 GB 给桌面）");
            tipMem.SetToolTip(numRamLimit, "tela 最多常驻多少内存（H3_HOST_PIN_LIMIT_MB）。0=自动（总内存 − 4 GB，按可用内存动态算）");

            // ---- 第 6 行：长视频窗口化 ----
            chkWide = new CheckBox();
            chkWide.Text = "长视频窗口化（6 秒以上必开）";
            chkWide.SetBounds(10, 190, 260, 24);
            p.Controls.Add(chkWide);

            MkLabel(p, "窗口帧数", 280, 194);
            numWinFrames = MkNum(p, 350, 188, 60, 17, 400, 1, 141);

            MkLabel(p, "重叠", 420, 194);
            numWinOverlap = MkNum(p, 462, 188, 55, 0, 200, 1, 39);

            MkLabel(p, "混合", 528, 194);
            cboWinBlend = new ComboBox();
            cboWinBlend.SetBounds(568, 188, 100, 24);
            cboWinBlend.DropDownStyle = ComboBoxStyle.DropDownList;
            cboWinBlend.Items.AddRange(new object[] { "auto", "average", "pin" });
            cboWinBlend.SelectedIndex = 0;
            p.Controls.Add(cboWinBlend);

            Label wh = new Label();
            wh.Text = "长视频提示词里用 || 分隔每段节拍";
            wh.ForeColor = Color.Gray;
            wh.SetBounds(680, 192, 300, 20);
            p.Controls.Add(wh);

            AddStretch(p, StretchMode.W);
            AddStretch(btnMoreLoras, StretchMode.MoveX);
            AddStretch(txtModels, StretchMode.W);
            AddStretch(btnPickModels, StretchMode.MoveX);
            AddStretch(lblLoraHint, StretchMode.MoveX);
            AddStretch(cboQuality, StretchMode.W);
        }

        /// <summary>选「质量档」自动套采样器/步数/CFG。</summary>
        void ApplyQualityPreset()
        {
            int i = cboQuality.SelectedIndex;
            if (i <= 0) return;
            if (i == 1) { cboSampler.SelectedIndex = 0; numSteps.Value = 5; numCfg.Value = 1.0m; numCrf.Value = 18; }
            else if (i == 2) { cboSampler.SelectedIndex = 1; numSteps.Value = 12; numCfg.Value = 3.0m; numCrf.Value = 14; }
            else { cboSampler.SelectedIndex = 1; numSteps.Value = 20; numCfg.Value = 3.0m; numCrf.Value = 12; }
            RefreshLoraHint();
        }

        string SamplerName()
        {
            if (cboSampler.SelectedIndex == 1) return "euler";
            if (cboSampler.SelectedIndex == 2) return "piflow";
            return "lcm";
        }

        Label MkLabel(Control parent, string text, int x, int y)
        {
            Label l = new Label();
            l.Text = text;
            l.AutoSize = true;
            l.SetBounds(x, y, 60, 20);
            parent.Controls.Add(l);
            return l;
        }

        NumericUpDown MkNum(Control parent, int x, int y, int w, decimal min, decimal max, decimal step, decimal val)
        {
            NumericUpDown n = new NumericUpDown();
            n.SetBounds(x, y, w, 24);
            n.Minimum = min; n.Maximum = max; n.Increment = step; n.Value = val;
            parent.Controls.Add(n);
            DarkScroll.Attach(n);     // 创建时就挂自绘箭头，别指望后面的遍历
            return n;
        }

        /// <summary>宽高比 + 百万像素 → 宽高（对齐 32），和 ComfyUI 的分辨率选择器一个思路。</summary>
        /// <summary>
        /// 显存预算：填 0 = 自动。自动 = 总显存 − 1 GB（留给桌面），最低 6 GB。
        /// 这样不会一上来就把显存占满，桌面还能动。
        /// </summary>
        string AutoVramBudget()
        {
            long freeMb, totalMb;
            Core.GpuMemory(out freeMb, out totalMb);
            if (totalMb <= 0) return "auto";           // 读不到就让 tela 自己规划
            long budget = totalMb - 1024;
            if (budget < 6144) budget = 6144;
            if (budget > totalMb) budget = totalMb;
            return budget + "mb";
        }

        void ApplyAspectChoice()
        {
            if (cboAspect == null || numMP == null || numW == null || numH == null) return;
            int[][] ratios = new int[][]
            {
                new int[]{1,1},
                new int[]{16,9}, new int[]{9,16},
                new int[]{4,3},  new int[]{3,4},
                new int[]{3,2},  new int[]{2,3},
                new int[]{21,9}, new int[]{9,21},
                new int[]{5,4},  new int[]{4,5},
            };
            int idx = cboAspect.SelectedIndex;
            if (idx < 0 || idx >= ratios.Length) idx = 1;
            int w, h;
            Core.ResolutionFor(ratios[idx][0], ratios[idx][1], (double)numMP.Value, 32, out w, out h);
            numW.Value = w;
            numH.Value = h;
            UpdateSizeLabel();
        }

        /// <summary>文字宽度放得下才用完整版，放不下就退回短版（避免标签被裁或盖住邻居）。</summary>
        bool SizeTextFits(string s, int px)
        {
            return TextRenderer.MeasureText(s, lblSize.Font).Width <= px;
        }

        void UpdateSizeLabel()
        {
            if (lblSize == null || numW == null || numH == null) return;

            // 局部重绘不选宽高比：永远按底图尺寸走（宽高各自对齐 32），
            // 所以这里显示底图的真实尺寸，不再显示"宽高比/百万像素"算出来的值。
            if (CurrentMode() == "inpaint")
            {
                // 注意：这里千万不能再 SetBounds 回设计坐标 —— 布局是按窗口缩放排好位置的，
                // 一设回 336/64 就会跑到数字框上面（0.6.0 的"百万像素"错位就是这么来的）。
                int avail = lblSize.Width > 20 ? lblSize.Width : 620;
                string c = txtCanvas == null ? "" : txtCanvas.Text.Trim();
                int w0, h0;
                if (Core.InpaintSize(c, out w0, out h0))
                {
                    double mp = w0 * (double)h0 / 1000000.0;
                    string full = "= 按底图 " + w0 + " × " + h0 + "（" + mp.ToString("0.00") + " MP）"
                        + (mp > 2.0 ? "　底图偏大，会更慢" : "");
                    lblSize.Text = SizeTextFits(full, avail) ? full : "= 按底图 " + w0 + " × " + h0;
                    lblSize.ForeColor = mp > 2.0 ? Color.FromArgb(255, 200, 90) : Color.FromArgb(120, 225, 160);
                    if (paramPanel != null) FlowRows(paramPanel);
                    return;
                }
                lblSize.Text = "= 按底图尺寸（选底图后自动）";
                lblSize.ForeColor = Color.Gray;
                if (paramPanel != null) FlowRows(paramPanel);
                return;
            }

            // 宽度用布局算好的实际宽度（缩放过的），文字放不下就退成短文本，绝不回写坐标
            int avail2 = lblSize.Width > 20 ? lblSize.Width : 136;
            int w2 = (int)numW.Value, h2 = (int)numH.Value;
            lblSize.ForeColor = Color.FromArgb(120, 225, 160);
            string a = "= " + w2 + "×" + h2 + " · " + ((w2 * h2) / 1000000.0).ToString("0.00") + "MP";
            lblSize.Text = SizeTextFits(a, avail2) ? a : "= " + w2 + "×" + h2;
            // 文字变了让参数区按内容重新排一行（该宽的宽、后面的往后让）
            if (paramPanel != null) FlowRows(paramPanel);
        }

        /// <summary>重绘强度的实时解释——不同用法要的值差很多，写在框旁边比藏在文档里有用。</summary>
        void RefreshDenoiseHint()
        {
            if (lblDenoiseHint == null || numDenoise == null) return;
            double v = (double)numDenoise.Value;
            if (v < 0.5)
            {
                lblDenoiseHint.Text = "微调（去水印/改字）";
                lblDenoiseHint.ForeColor = Color.Gray;
            }
            else if (v < 0.8)
            {
                lblDenoiseHint.Text = "常规（换颜色/换装）";
                lblDenoiseHint.ForeColor = Color.Gray;
            }
            else
            {
                lblDenoiseHint.Text = "大改（加帽子/换发型）";
                lblDenoiseHint.ForeColor = Color.FromArgb(20, 110, 60);
            }
        }

        void RefreshFps()
        {
            if (lblFps == null) return;
            int want = (int)Math.Round((double)numSec.Value * 24);
            if (want < 1) want = 1;
            int frames = Core.SnapFrames(want);
            lblFps.Text = "= " + frames + " 帧 · " + Core.FramesToSeconds(frames).ToString("0.00") + " 秒";
            lblFps.ForeColor = frames != want ? Color.FromArgb(190, 120, 0) : Color.Gray;
        }

        /// <summary>多 LoRA：编辑第 2~5 个槽（第 1 个还是主界面的下拉）。</summary>
        void EditMoreLoras()
        {
            List<string> files = new List<string>();
            for (int i = 1; i < cboLora.Items.Count; i++) files.Add(cboLora.Items[i].ToString());
            string first = cboLora.SelectedIndex > 0 ? cboLora.SelectedItem.ToString() : "";
            using (LoraDialog d = new LoraDialog(files, extraLoras, first))
            {
                if (d.ShowDialog(this) != DialogResult.OK) return;
                extraLoras = d.Result;
            }
            RefreshLoraHint();
        }

        void RefreshLoraHint()
        {
            if (lblLoraHint == null) return;
            string s = cboLora.SelectedIndex <= 0 ? "" : cboLora.SelectedItem.ToString();
            string extra = extraLoras.Count == 0 ? "" : " · 另挂 " + extraLoras.Count + " 个";
            if (s.Length == 0)
            {
                lblLoraHint.Text = extra.Length == 0 ? "" : "多 LoRA：另挂 " + extraLoras.Count + " 个";
                lblLoraHint.ForeColor = extra.Length == 0 ? Color.Gray : Color.FromArgb(0, 110, 180);
                return;
            }
            if (Core.IsDwdAdapter(s))
            {
                int steps = Core.DwdSteps(s);
                lblLoraHint.Text = extraLoras.Count > 0
                    ? "DWD 适配器不能和别的 LoRA 混用（已在多 LoRA 里选的会报错）"
                    : "DWD 适配器：走 --dwd-adapter，采样器 piflow / " + steps + " 步（已自动改好）";
                lblLoraHint.ForeColor = Color.FromArgb(190, 120, 0);
                // 界面上的采样器/步数也跟着改，别让人看到「5 步」却按 2 步跑
                if (cboSampler != null) cboSampler.SelectedIndex = 2;   // piflow
                if (numSteps != null) numSteps.Value = steps;
                return;
            }
            lblLoraHint.Text = ":branch 挂载（自动）" + extra;
            lblLoraHint.ForeColor = extra.Length == 0 ? Color.Gray : Color.FromArgb(0, 110, 180);
        }

        // ---------------- 日志 ----------------

        void BuildLog()
        {
            txtLog = new RichTextBox();
            txtLog.SetBounds(186, 670, 1018, 168);
            txtLog.Anchor = AnchorStyles.Top | AnchorStyles.Left;
            txtLog.ReadOnly = true;
            txtLog.BackColor = Color.FromArgb(14, 20, 27);
            txtLog.ForeColor = Color.FromArgb(210, 235, 235);
            txtLog.Font = logFont;
            txtLog.BorderStyle = BorderStyle.None;
            txtLog.DoubleClick += delegate { try { if (showingAd) ShowRunLog(); else ShowAdCard(); } catch { } };
            Controls.Add(txtLog);

            // 两张二维码压在日志框右侧（不单独加框）
            picQr1 = MakeQrPicture("qr_group.png", "qr_group.png", 986, 676, 98, 98);
            picQr2 = MakeQrPicture("qr_comfy.png", "qr_comfy.png", 1092, 676, 96, 96);
        }

        PictureBox MakeQrPicture(string resName, string fileName, int x, int y, int w, int h)
        {
            PictureBox p = new PictureBox();
            p.SetBounds(x, y, w, h);
            p.BackColor = Color.White;
            p.SizeMode = PictureBoxSizeMode.Zoom;
            p.BorderStyle = BorderStyle.None;
            p.Anchor = AnchorStyles.Top | AnchorStyles.Left;
            Bitmap bm = LoadResImage(resName, fileName);            if (bm != null) p.Image = bm;
            Controls.Add(p);
            p.BringToFront();
            return p;
        }

        // 资源里取图，取不到再找程序目录同名文件
        static Bitmap LoadResImage(string resName, string fileName)
        {
            try
            {
                System.Reflection.Assembly asm = System.Reflection.Assembly.GetExecutingAssembly();
                using (Stream s = asm.GetManifestResourceStream(resName))
                    if (s != null) return new Bitmap(s);
            }
            catch { }
            try
            {
                string fp = Path.Combine(AppInfo.AppDir, fileName);
                if (File.Exists(fp)) return new Bitmap(fp);
            }
            catch { }
            return null;
        }

        static string RtfText(string s)
        {
            if (s == null) return "";
            return s.Replace("\\", "\\\\").Replace("{", "\\{").Replace("}", "\\}")
                    .Replace("\r", "").Replace("\n", " ");
        }

        static void AddAdLinkLine(StringBuilder sb, string label, string url, int fs, string sls)
        {
            sb.Append(@"\pard\f0\fs" + fs + sls + @"\cf1 ");
            sb.Append(RtfText(label));
            sb.Append(@"{\cf2\ul ").Append(RtfText(url)).Append(@"}\ul0\cf0\par ");
        }

        /// <summary>日志框里那张品牌名片（白字、可复制、链接可点、右侧两张二维码）。</summary>
        string BuildAdRtf()
        {
            StringBuilder sb = new StringBuilder();
            int fs = 16, fsT = 18, fsB = 22, sl = 215;
            string sls = @"\sl-" + sl + @"\slmult0";
            sb.Append(@"{\rtf1\ansi\ansicpg936\deff0");
            sb.Append(@"{\fonttbl{\f0\fnil\fcharset134 Microsoft YaHei UI;}}");
            // 1=白（正文） 2=亮蓝（链接） 3=浅青（末行） 4=灰
            sb.Append(@"{\colortbl;\red240\green248\blue248;\red90\green180\blue255;\red150\green220\blue220;\red170\green200\blue200;}");
            sb.Append(@"\viewkind4\uc1\pard\f0\fs" + fsT + " ");
            sb.Append(@"\b\fs" + fsB + @"\cf1 大圣Ai学习基地\b0\fs" + fsT + @"\cf3  · 大圣Ai自习室\cf0\par ");
            AddAdLinkLine(sb, "大圣Ai-BLOG：", "https://dashengai.net/", fs, sls);
            AddAdLinkLine(sb, "油管频道：", "https://youtu.be/p0uEXwDDAeI", fs, sls);
            AddAdLinkLine(sb, "UP主B站：", "https://space.bilibili.com/2083795366", fs, sls);
            AddAdLinkLine(sb, "电报Telegram：", "https://t.me/xiaozcomfyui", fs, sls);
            AddAdLinkLine(sb, "X推特：", "https://x.com/dashengai_comfy", fs, sls);
            sb.Append(@"\pard\f0\fs" + fs + sls + @"\cf1 公众号：大时代Ai　QQ学习群：1051067251\cf0\par ");
            AddAdLinkLine(sb, "更多工作流：", "https://docs.qq.com/doc/p/425ff71f35534e92d83b857d6a2b576f147a3215", fs, sls);
            sb.Append(@"\pard\f0\fs" + fs + sls + @"\cf3 商务微信：qrock168　（右侧扫码：QQ群 / ComfyUI 招生）\cf0\par }");
            return sb.ToString();
        }

        void ShowAdCard()
        {
            showingAd = true;
            try
            {
                txtLog.Rtf = BuildAdRtf();
                txtLog.Select(0, 0);
                txtLog.ScrollToCaret();
                if (picQr1 != null) picQr1.Visible = picQr1.Image != null;
                if (picQr2 != null) picQr2.Visible = picQr2.Image != null;
            }
            catch
            {
                try { txtLog.Text = "大圣Ai自习室　https://dashengai.net/"; } catch { }
            }
        }

        void ShowRunLog()
        {
            showingAd = false;
            try
            {
                if (picQr1 != null) picQr1.Visible = false;
                if (picQr2 != null) picQr2.Visible = false;
                txtLog.Clear();
                txtLog.Font = logFont;
                txtLog.Text = runLogBuf.ToString();
                txtLog.Select(Math.Max(0, txtLog.TextLength - 1), 0);
                txtLog.ScrollToCaret();
            }
            catch { }
        }

        /// <summary>开始生成：隐藏名片，日志占满整个框。</summary>
        void BeginRunLog()
        {
            showingAd = false;
            runLogBuf.Length = 0;
            try
            {
                if (picQr1 != null) picQr1.Visible = false;
                if (picQr2 != null) picQr2.Visible = false;
                txtLog.Clear();
                txtLog.Font = logFont;
            }
            catch { }
        }

        public void Log(string s)
        {
            try
            {
                if (InvokeRequired) { BeginInvoke((Action)delegate { Log(s); }); return; }
                string line = "[" + DateTime.Now.ToString("HH:mm:ss") + "] " + s + Environment.NewLine;
                runLogBuf.Append(line);
                if (runLogBuf.Length > 40000) runLogBuf.Remove(0, runLogBuf.Length - 30000);
                if (showingAd) return;   // 空闲时日志框是品牌名片，不往里写
                txtLog.AppendText(line);
                txtLog.SelectionStart = txtLog.TextLength;
                txtLog.ScrollToCaret();
            }
            catch { }
        }

        // ---------------- 底部 ----------------

        void BuildFooter()
        {
            SmokeSurface f = new SmokeSurface();
            footPanel = f;
            f.SetBounds(0, 862, ClientSize.Width, 70);
            f.BackColor = Color.FromArgb(235, 240, 240);
            f.Anchor = AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;
            Controls.Add(f);

            btnStart = new Button();
            btnStart.Text = "开始生成";
            btnStart.SetBounds(12, 10, 120, 34);
            btnStart.Font = new Font("Microsoft YaHei UI", 10f, FontStyle.Bold);
            btnStart.BackColor = Color.FromArgb(22, 130, 110);
            btnStart.ForeColor = Color.White;
            btnStart.Click += delegate { StartJob(); };
            f.Controls.Add(btnStart);

            btnCancel = new Button();
            btnCancel.Text = "取消";
            btnCancel.SetBounds(140, 10, 80, 34);
            btnCancel.Enabled = false;
            btnCancel.Click += delegate
            {
                if (worker == null || !worker.IsAlive) { Log("当前没有任务"); return; }
                cancelRequested = true;
                Log("已中断：正在关闭 tela serve（当前请求会被打断）");
                try { if (upscaleProc != null) upscaleProc.Kill(); } catch { }
                try { serve.Stop(); } catch { }
            };
            f.Controls.Add(btnCancel);

            Button btnEnv = new Button();
            btnEnv.Text = "环境检测";
            btnEnv.SetBounds(228, 10, 92, 34);
            btnEnv.Click += delegate { OpenEnvForm(); };
            f.Controls.Add(btnEnv);

            Button btnDl = new Button();
            btnDl.Text = "下载…";
            btnDl.SetBounds(326, 10, 76, 34);
            btnDl.Click += delegate
            {
                using (ModelDownloadForm dlg = new ModelDownloadForm(txtModels == null ? "" : txtModels.Text.Trim())) dlg.ShowDialog(this);
                RefreshResources();
                CheckTela();
            };
            f.Controls.Add(btnDl);

            btnFree = new Button();
            btnFree.Text = "释放显存";
            btnFree.SetBounds(410, 10, 90, 34);
            btnFree.Click += delegate
            {
                if (serve.Free()) Log("已请求 tela 释放显存");
                else Log("释放失败：tela serve 没在运行");
            };
            f.Controls.Add(btnFree);

            bar = new DarkBar();
            bar.SetBounds(510, 16, 140, 22);
            bar.Style = ProgressBarStyle.Marquee;
            bar.MarqueeAnimationSpeed = 0;
            f.Controls.Add(bar);

            lblTimer = new Label();
            lblTimer.SetBounds(660, 16, 100, 22);
            lblTimer.Text = "00:00";
            f.Controls.Add(lblTimer);

            lblStatus = new Label();
            lblStatus.SetBounds(12, 48, 700, 20);
            lblStatus.ForeColor = Color.FromArgb(60, 80, 80);
            lblStatus.Text = "就绪";
            f.Controls.Add(lblStatus);

            lblMem = new Label();
            lblMem.SetBounds(760, 48, 250, 20);
            lblMem.ForeColor = Color.FromArgb(60, 80, 80);
            lblMem.Text = "内存 —";
            f.Controls.Add(lblMem);

            AddStretch(f, StretchMode.W);
            AddStretch(bar, StretchMode.W);
            AddStretch(lblTimer, StretchMode.MoveX);
            AddStretch(lblStatus, StretchMode.W);
            AddStretch(lblMem, StretchMode.MoveX);
        }

        // 资源采样：放到后台线程读（nvidia-smi 在满载时可能要几百毫秒，不能卡界面）
        long memAvailMb = -1, memTotalMb = -1, vramFreeMb = -1, vramTotalMb = -1;
        DateTime lastSample = DateTime.MinValue;
        volatile bool sampling;
        bool warnedLowMem;

        void SampleResourcesAsync()
        {
            if (sampling) return;
            sampling = true;
            System.Threading.ThreadPool.QueueUserWorkItem(delegate
            {
                try
                {
                    long a = Core.AvailPhysMB();
                    long t = Core.TotalPhysMB();
                    long f, tt;
                    Core.GpuMemory(out f, out tt);
                    memAvailMb = a; memTotalMb = t; vramFreeMb = f; vramTotalMb = tt;
                    lastSample = DateTime.Now;
                }
                catch { }
                sampling = false;
            });
        }

        void UpdateTimer()
        {
            // 每 2 秒采一次，界面只读缓存值
            if ((DateTime.Now - lastSample).TotalMilliseconds > 1800) SampleResourcesAsync();

            string mem = "内存 " + (memAvailMb < 0 ? "—"
                : (memAvailMb / 1024.0).ToString("0.0") + "/" + (memTotalMb / 1024.0).ToString("0.0") + " GB");
            if (vramTotalMb > 0)
                mem += " · 显存 " + (vramTotalMb <= 0 ? "—"
                    : (vramFreeMb / 1024.0).ToString("0.0") + "/" + (vramTotalMb / 1024.0).ToString("0.0") + " GB");
            lblMem.Text = mem;

            // 运行中内存吃紧只提醒一次，绝不自动杀任务
            if (worker != null && worker.IsAlive && !warnedLowMem && memAvailMb > 0 && memAvailMb < 1024)
            {
                warnedLowMem = true;
                Log("警告：可用内存只剩 " + memAvailMb + " MB。工具不会自动停你的任务，"
                    + "但整机会变卡——要不要停由你决定（建议先别再开浏览器/别的程序）。");
            }

            if (worker != null && worker.IsAlive)
                lblTimer.Text = ((DateTime.Now - runStart).ToString(@"mm\:ss"));

            SaveSettingsIfChanged();   // v0.7.2：界面改了自动落盘（没变就不写盘）
        }

        // ---------------- 资源刷新 ----------------

        void RefreshResources()
        {
            if (cboCkpt == null) return;
            string md = txtModels.Text.Trim();
            string dm = Path.Combine(md, "diffusion_models");
            cboCkpt.Items.Clear();
            try
            {
                if (Directory.Exists(dm))
                    foreach (string f in Directory.GetFiles(dm, "*.safetensors"))
                        cboCkpt.Items.Add(Path.GetFileName(f));
            }
            catch { }
            int pick = 0;
            for (int i = 0; i < cboCkpt.Items.Count; i++)
                if (cboCkpt.Items[i].ToString().IndexOf("ref2va", StringComparison.OrdinalIgnoreCase) >= 0) { pick = i; break; }
            if (cboCkpt.Items.Count > 0) cboCkpt.SelectedIndex = pick;
            else { cboCkpt.Items.Add("（没找到 checkpoint）"); cboCkpt.SelectedIndex = 0; }

            string ld = Path.Combine(md, "loras");
            cboLora.Items.Clear();
            cboLora.Items.Add("（不挂 LoRA）");
            try
            {
                if (Directory.Exists(ld))
                    foreach (string f in Directory.GetFiles(ld, "*.safetensors"))
                        cboLora.Items.Add(Path.GetFileName(f));
            }
            catch { }
            cboLora.SelectedIndex = 0;
            RefreshLoraHint();
            RefreshRefModLists();
            RefreshControlModels();
            RefreshEncoders();
            RefreshAdvancedInfo();
            UpdateNavVersionText();
            SyncCheckpointToMode();   // 换模型目录后，下拉仍显示当前页真正会用的权重
        }

        void SyncMode()
        {
            if (lblSec == null) return;
            // 静帧/局部重绘/分镜没有统一的"时长"概念：
            //  image = 静帧；inpaint = 单张；board = 每镜自己有时长
            string m = CurrentMode();
            bool video = m == "ref2va" || m == "fl2va" || m == "viggle";
            lblSec.Visible = video;
            numSec.Visible = video;
            lblFps.Visible = video;

            // 局部重绘没有"选尺寸"这回事：出来就是底图的尺寸（宽高对齐 32）。
            // 以前把宽高比/百万像素留在界面上，会让人以为要另选一个。
            bool inpaint = m == "inpaint";
            if (lblAspect != null) lblAspect.Visible = !inpaint;
            if (cboAspect != null) cboAspect.Visible = !inpaint;
            if (lblMP != null) lblMP.Visible = !inpaint;
            if (numMP != null) numMP.Visible = !inpaint;

            // 百万像素默认值按「生视频 / 生图」两套各记各的：视频默认 1 MP，生图默认 16 MP；
            // 同组里改过的值会记住，切页不会互相覆盖。
            if (numMP != null && cboAspect != null && !inpaint)
            {
                string g = m == "image" ? "image" : "video";
                if (g != mpGroup)
                {
                    if (mpGroup == "image") mpImage = numMP.Value; else mpVideo = numMP.Value;
                    mpGroup = g;
                    decimal want = g == "image" ? mpImage : mpVideo;
                    if (want < numMP.Minimum) want = numMP.Minimum;
                    if (want > numMP.Maximum) want = numMP.Maximum;
                    if (numMP.Value != want) numMP.Value = want;
                    ApplyAspectChoice();
                }
            }
            UpdateSizeLabel();

            // 局部重绘有自己的一套默认参数（实测出来的：0.85 + 高质量 + 差分扩散）。
            // 切进这一页套用，切走时把别的页原来的参数还原——所以不会污染视频页。
            if (cboQuality != null && numSteps != null && numCfg != null)
            {
                if (inpaint) EnterInpaintPreset();
                else LeaveInpaintPreset();
            }

            SyncCheckpointToMode();
            HighlightNav();
            RefreshAdvancedInfo();
        }

        // 局部重绘页自己的参数（进来套用、出去还原；用户在页内改过也会记住）
        bool inpaintApplied;
        int extQuality, extSampler, extSteps, extCrf;
        decimal extCfg = 3.0m;
        int inpQuality = 3, inpSampler = 1, inpSteps = 20, inpCrf = 12;
        decimal inpCfg = 3.0m, inpDenoise = 0.85m;
        bool inpDiff = true;

        void EnterInpaintPreset()
        {
            if (inpaintApplied) return;
            // 先把别的页签当前的参数存起来
            extQuality = cboQuality.SelectedIndex;
            extSampler = cboSampler.SelectedIndex;
            extSteps = (int)numSteps.Value;
            extCfg = numCfg.Value;
            extCrf = (int)numCrf.Value;
            inpaintApplied = true;

            // 套用局部重绘的一套：高质量档会顺带把采样器/步数/CFG/CRF 设好
            cboQuality.SelectedIndex = Math.Max(0, Math.Min(3, inpQuality));
            cboSampler.SelectedIndex = Math.Max(0, Math.Min(2, inpSampler));
            numSteps.Value = Math.Max(numSteps.Minimum, Math.Min(numSteps.Maximum, inpSteps));
            numCfg.Value = Math.Max(numCfg.Minimum, Math.Min(numCfg.Maximum, inpCfg));
            numCrf.Value = Math.Max(numCrf.Minimum, Math.Min(numCrf.Maximum, inpCrf));
            numDenoise.Value = Math.Max(numDenoise.Minimum, Math.Min(numDenoise.Maximum, inpDenoise));
            chkDiffDiff.Checked = inpDiff;
        }

        void LeaveInpaintPreset()
        {
            if (!inpaintApplied) return;
            // 记住用户在这一页调过的值，下次进来还用他的
            inpQuality = cboQuality.SelectedIndex;
            inpSampler = cboSampler.SelectedIndex;
            inpSteps = (int)numSteps.Value;
            inpCfg = numCfg.Value;
            inpCrf = (int)numCrf.Value;
            inpDenoise = numDenoise.Value;
            inpDiff = chkDiffDiff.Checked;
            inpaintApplied = false;

            // 还原别的页签本来的参数
            cboQuality.SelectedIndex = Math.Max(0, Math.Min(cboQuality.Items.Count - 1, extQuality));
            cboSampler.SelectedIndex = Math.Max(0, Math.Min(2, extSampler));
            numSteps.Value = Math.Max(numSteps.Minimum, Math.Min(numSteps.Maximum, extSteps));
            numCfg.Value = Math.Max(numCfg.Minimum, Math.Min(numCfg.Maximum, extCfg));
            numCrf.Value = Math.Max(numCrf.Minimum, Math.Min(numCrf.Maximum, extCrf));
        }

        /// <summary>
        /// 让「模型」下拉显示真正会被用的那个权重。
        /// 权重其实是按页签自动选的（Viggle 用 viggle_remake_*，局部重绘用 image），
        /// 以前下拉不跟着变，会让人以为「模型没换」。
        /// </summary>
        void SyncCheckpointToMode()
        {
            if (cboCkpt == null || cboCkpt.Items.Count == 0) return;
            string ck = CurrentCheckpointForMode();
            if (ck.Length == 0) return;
            for (int i = 0; i < cboCkpt.Items.Count; i++)
            {
                if (cboCkpt.Items[i].ToString() == ck) { cboCkpt.SelectedIndex = i; return; }
            }
        }

        // ---------------- 生成 ----------------

        /// <summary>给 --tab 用：启动时停在指定页签（不做别的）。</summary>
        public void ShowTab(string name)
        {
            SelectTab(name);
            SyncMode();
        }

        /// <summary>给 --shot 用：当前页提示词框填字（验证聚焦描边不遮字）。</summary>
        public void SetPromptForTest(string text)
        {
            TextBox tb = PromptBoxForMode(CurrentMode());
            if (tb != null) tb.Text = text == null ? "" : text;
        }

        /// <summary>给 --shot 用：把焦点放到当前页的提示词框里。</summary>
        public void FocusPromptForTest()
        {
            TextBox tb = PromptBoxForMode(CurrentMode());
            if (tb != null) { tb.Focus(); tb.Select(tb.TextLength, 0); }
        }

        TextBox PromptBoxForMode(string mode)
        {
            switch (mode)
            {
                case "fl2va": return txtPromptFL;
                case "image": return txtPromptImg;
                case "viggle": return txtPromptVig;
                case "inpaint": return txtPromptInp;
                case "ref2va": return txtPromptRef;
                default: return null;
            }
        }

        /// <summary>给 --vig-src 用：设好源视频（会读帧数、必要时压时长）。</summary>
        public void SetVigSrc(string path)
        {
            if (txtVigSrc == null) return;
            if (txtVigSrc.Text == path) RefreshVigSrcInfo(true);
            else txtVigSrc.Text = path;   // TextChanged 会读帧数并压时长
        }

        /// <summary>给验证用：当前读到的源视频帧数（0 = 没读到）。</summary>
        public int VigSrcFrames { get { return vigSrcFrames; } }

        /// <summary>给 --print-preset 用：把当前这几项参数打成一行，方便回归验证。</summary>
        public string DiagPreset()
        {
            return string.Format("mode={0} quality={1} sampler={2} steps={3} cfg={4} crf={5} denoise={6} diff={7} sec={8}",
                CurrentMode(), cboQuality.SelectedIndex, cboSampler.SelectedIndex, (int)numSteps.Value,
                numCfg.Value.ToString("0.0"), (int)numCrf.Value,
                numDenoise.Value.ToString("0.00"), chkDiffDiff.Checked,
                ((double)numSec.Value).ToString("0.00"));
        }

        /// <summary>给 --auto-run 用：直接设程序路径。</summary>
        public void SetTelaPath(string p) { txtTela.Text = p; }

        /// <summary>给 --auto-run 用：直接设模型目录。</summary>
        public void SetModelsPath(string p) { txtModels.Text = p; RefreshResources(); }

        /// <summary>--auto-run：填好参数直接开跑，不点界面。</summary>
        void StartAutoRun()
        {
            try
            {
                if (AutoMode == "fl2va") SelectTab("fl2va");
                else if (AutoMode == "image") SelectTab("image");
                else if (AutoMode == "viggle") SelectTab("viggle");
                else if (AutoMode == "inpaint") SelectTab("inpaint");
                else if (AutoMode == "board") SelectTab("board");
                else SelectTab("ref2va");

                if (AutoMode == "inpaint")
                {
                    if (AutoPrompt.Length > 0) txtPromptInp.Text = AutoPrompt;
                    if (AutoCanvas.Length > 0) txtCanvas.Text = AutoCanvas;
                    if (AutoMask.Length > 0) txtMask.Text = AutoMask;
                    numDenoise.Value = (decimal)Math.Max(0.0, Math.Min(1.0, AutoDenoise));
                    chkFaceFix.Checked = AutoFaceFix;
                    chkDiffDiff.Checked = AutoDiffDiff;
                }
                else if (AutoMode == "board")
                {
                    LoadShotsFromFile(AutoShotsFile);
                }
                else if (AutoMode == "viggle")
                {
                    if (AutoPrompt.Length > 0) txtPromptVig.Text = AutoPrompt;
                    if (AutoVigSrc.Length > 0) txtVigSrc.Text = AutoVigSrc;
                    if (AutoVigPins.Length > 0) txtVigPins.Text = AutoVigPins;
                    rbVigEdit.Checked = AutoVigEdit;
                    rbVigSwap.Checked = !AutoVigEdit;
                    if (AutoVigRefs != null)
                        foreach (string r in AutoVigRefs)
                            if (r.Length > 0 && lstVigRefs.Items.Count < 2) lstVigRefs.Items.Add(r);
                }

                if (AutoMode == "fl2va")
                {
                    if (AutoPrompt.Length > 0) txtPromptFL.Text = AutoPrompt;
                    if (AutoFirst.Length > 0) txtFirst.Text = AutoFirst;
                    if (AutoLast.Length > 0) txtLast.Text = AutoLast;
                }
                else if (AutoMode == "image")
                {
                    if (AutoPrompt.Length > 0) txtPromptImg.Text = AutoPrompt;
                    // 给了参考图就走图像编辑
                    if (AutoRefs != null && AutoRefs.Length > 0)
                    {
                        rbImgEdit.Checked = true;
                        foreach (string r in AutoRefs) if (r.Length > 0) lstImgRefs.Items.Add(r);
                        SyncImgMode();
                    }
                }
                else
                {
                    if (AutoPrompt.Length > 0) txtPromptRef.Text = AutoPrompt;
                    if (AutoRefs != null) foreach (string r in AutoRefs) if (r.Length > 0) lstRefs.Items.Add(r);
                    if (AutoRefVideos != null) foreach (string rv in AutoRefVideos) if (rv.Length > 0) lstRefVideos.Items.Add(rv);
                    if (AutoRefAudios != null) foreach (string ra in AutoRefAudios) if (ra.Length > 0) lstRefAudios.Items.Add(ra);
                }

                if (AutoW > 0) numW.Value = AutoW;
                if (AutoH > 0) numH.Value = AutoH;
                // --aspect / --mp 走新的分辨率选择器（比 --w/--h 直观）
                if (AutoAspect.Length > 0)
                {
                    for (int i = 0; i < cboAspect.Items.Count; i++)
                        if (cboAspect.Items[i].ToString().StartsWith(AutoAspect))
                        { cboAspect.SelectedIndex = i; break; }
                }
                if (AutoMP > 0) numMP.Value = (decimal)Math.Max(0.01, Math.Min(64.0, AutoMP));
                if (AutoAspect.Length > 0 || AutoMP > 0) ApplyAspectChoice();
                else UpdateSizeLabel();
                if (AutoSecMilli > 0) numSec.Value = AutoSecMilli / 1000m;
                if (AutoSteps > 0) numSteps.Value = AutoSteps;
                if (AutoSampler == "euler") cboSampler.SelectedIndex = 1;
                else if (AutoSampler == "piflow") cboSampler.SelectedIndex = 2;
                else if (AutoSampler == "lcm") cboSampler.SelectedIndex = 0;
                if (AutoCfg > 0) numCfg.Value = (decimal)AutoCfg;
                if (AutoCrf > 0) numCrf.Value = AutoCrf;
                if (AutoLora.Length > 0)
                {
                    // 支持多 LoRA：--lora "a.safetensors:1.0;b.safetensors:0.7"
                    string[] parts = AutoLora.Split(';');
                    extraLoras.Clear();
                    bool firstDone = false;
                    foreach (string raw in parts)
                    {
                        string item = (raw ?? "").Trim();
                        if (item.Length == 0) continue;
                        double strength = 1.0;
                        int colon = item.LastIndexOf(':');
                        if (colon > 0 && colon < item.Length - 1)
                        {
                            double parsed;
                            if (double.TryParse(item.Substring(colon + 1), System.Globalization.NumberStyles.Float,
                                                System.Globalization.CultureInfo.InvariantCulture, out parsed))
                            {
                                strength = parsed;
                                item = item.Substring(0, colon);
                            }
                        }
                        if (!firstDone)
                        {
                            firstDone = true;
                            for (int i = 0; i < cboLora.Items.Count; i++)
                                if (cboLora.Items[i].ToString().IndexOf(item, StringComparison.OrdinalIgnoreCase) >= 0)
                                { cboLora.SelectedIndex = i; break; }
                            continue;
                        }
                        extraLoras.Add(new LoraPick(item, strength));
                    }
                    RefreshLoraHint();
                }
                if (AutoRefMod.Length > 0)
                {
                    string nm = AutoRefMod;
                    double strength = 1.0;
                    int ci = nm.LastIndexOf(':');
                    if (ci > 0) { double.TryParse(nm.Substring(ci + 1), out strength); nm = nm.Substring(0, ci); }
                    if (!cboRefMod.Items.Contains(nm)) cboRefMod.Items.Add(nm);
                    SelectComboItem(cboRefMod, nm);
                    numRefModStrength.Value = (decimal)Math.Max(0.1, Math.Min(2.0, strength));
                    Log("RefMod：" + nm + "　强度 " + strength.ToString("0.00"));
                }
                RefreshFps();
                Log("无人值守模式：开始执行");
                StartJob();
            }
            catch (Exception ex)
            {
                Log("自动执行失败：" + ex.Message);
            }
        }

        string CurrentCheckpointForMode()
        {
            string mode = CurrentMode();
            if (mode == "inpaint") mode = "image";        // 局部重绘用 image 内核
            if (mode == "board") mode = "ref2va";         // 分镜按 ref2va 内核跑（每镜可带参考图）
            if (cboCkpt.SelectedItem == null) return "";
            string sel = cboCkpt.SelectedItem.ToString();
            if (sel.IndexOf("ref2va", StringComparison.OrdinalIgnoreCase) >= 0 && mode == "ref2va") return sel;
            if (sel.IndexOf("fl2va", StringComparison.OrdinalIgnoreCase) >= 0 && mode == "fl2va") return sel;
            if (sel.IndexOf("image", StringComparison.OrdinalIgnoreCase) >= 0 && mode == "image") return sel;
            if (mode == "viggle")
            {
                string want = rbVigEdit.Checked ? "viggle_remake_edit" : "viggle_remake_swap";
                foreach (object o in cboCkpt.Items)
                {
                    string s = o.ToString();
                    if (s.IndexOf("viggle", StringComparison.OrdinalIgnoreCase) >= 0 && s.IndexOf(rbVigEdit.Checked ? "edit" : "swap", StringComparison.OrdinalIgnoreCase) >= 0) return s;
                }
                return sel;
            }
            // 没匹配就从列表里按模式找
            foreach (object o in cboCkpt.Items)
            {
                string s = o.ToString();
                if (mode == "ref2va" && s.IndexOf("ref2va", StringComparison.OrdinalIgnoreCase) >= 0) return s;
                if (mode == "fl2va" && s.IndexOf("fl2va", StringComparison.OrdinalIgnoreCase) >= 0) return s;
                if (mode == "image" && s.IndexOf("image", StringComparison.OrdinalIgnoreCase) >= 0) return s;
            }
            return sel;
        }

        /// <summary>
        /// 按参考图宽高比算目标尺寸：保持 baseW×baseH 的总像素量，比例跟图走，宽高对齐 32。
        /// </summary>
        bool ApplyAspect(string imagePath, int baseW, int baseH, out int w, out int h)
        {
            w = baseW; h = baseH;
            try
            {
                using (Image img = Image.FromFile(imagePath))
                {
                    double ar = (double)img.Width / img.Height;
                    int area = baseW * baseH;
                    int nw = (int)Math.Round(Math.Sqrt(area * ar));
                    int nh = (int)Math.Round(area / (double)nw);
                    w = Snap32(nw);
                    h = Snap32(nh);
                    if (w < 64) w = 64;
                    if (h < 64) h = 64;
                }
                return true;
            }
            catch { return false; }
        }

        static int Snap32(int v)
        {
            int r = (int)Math.Round(v / 32.0) * 32;
            return r < 32 ? 32 : r;
        }

        void StartJob()
        {
            if (worker != null && worker.IsAlive) { Log("已有任务在跑"); return; }
            // 「放大」页自己跑引擎，「控制/高级」是参数页：都要先说清楚，别拿空提示词去跑
            string m0 = CurrentMode();
            if (m0 == "upscale") { StartUpscale(); return; }
            if (m0 == "control")
            {
                MessageBox.Show(this, "这一页只放 ControlNet 参数。\r\n\r\n选好模型和控制图后，去左侧「多模态参考 / 首尾帧 / AI 生图」填提示词，再点「开始生成」，参数会自动带上。", "提示");
                return;
            }
            if (m0 == "adv")
            {
                MessageBox.Show(this, "这一页只放高级参数（省内存/提速/参考策略）。\r\n\r\n设置好以后去左侧生成页点「开始生成」即可。", "提示");
                return;
            }
            string exe = txtTela.Text.Trim();
            if (!File.Exists(exe)) { Log("找不到 tela.exe，请先选程序"); MessageBox.Show(this, "找不到 tela.exe", "提示"); return; }
            string md = txtModels.Text.Trim();
            if (!Directory.Exists(Path.Combine(md, "diffusion_models"))) { Log("模型目录不对：缺 diffusion_models"); return; }

            // 资源预检：只在开跑前提醒一次，绝不中途杀任务（用不用由你决定）
            if (!ResourcePreflight()) return;

            // 环境预检：缺关键项先说清楚，别让它跑到一半崩掉（可以坚持跑）
            if (!EnvPreflight(md)) return;

            RenderJob job = BuildJob();
            if (job == null) return;

            warnedLowMem = false;   // 每次开跑重置「内存吃紧只提醒一次」

            cancelRequested = false;
            runStart = DateTime.Now;
            BeginRunLog();
            btnStart.Enabled = false;
            btnCancel.Enabled = true;
            bar.Style = ProgressBarStyle.Marquee;
            bar.Value = 0;
            bar.MarqueeAnimationSpeed = 30;
            lblStatus.Text = "准备中…";

            string ckpt = CurrentCheckpointForMode();
            worker = new Thread(delegate () { RunWorker(exe, md, ckpt, job); });
            worker.IsBackground = true;
            worker.Start();
        }

        /// <summary>生成前的环境预检。返回 false = 先别跑。</summary>
        bool EnvPreflight(string modelsDir)
        {
            bool imageMode = CurrentMode() == "image";
            if (imageMode && !HasImageVae(modelsDir))
                Log("提示：没找到 2D 图片 VAE（vae\\minimax_h3_image_vae_fp16.safetensors）。" +
                    "AI 生图会掉回 3D 视频 VAE，很可能报 400；用「环境检测」→「一键安装缺失项」补。");

            if (envReport == null || !envReport.HasFatal) return true;

            StringBuilder sb = new StringBuilder();
            int n = 0;
            foreach (EnvItem it in envReport.Items)
            {
                if (it.State != EnvState.Fail) continue;
                sb.AppendLine("· " + it.Name + "：" + it.Detail);
                n++;
            }

            // 无人值守（--auto-run）不能弹窗，否则脚本就卡死了：只写日志
            if (AutoRun)
            {
                Log("环境检测有 " + n + " 项缺失，继续跑（无人值守模式不弹窗）：" + Environment.NewLine + sb.ToString());
                return true;
            }

            string msg = "环境检测有 " + n + " 项缺失，很可能跑不出结果：\r\n\r\n" + sb.ToString()
                + "\r\n现在去「环境检测」里装？\r\n（选「否」= 不管它照样试跑）";
            DialogResult dr = MessageBox.Show(this, msg, "环境不完整",
                MessageBoxButtons.YesNoCancel, MessageBoxIcon.Warning);
            if (dr == DialogResult.Yes) { OpenEnvForm(); return false; }
            if (dr == DialogResult.Cancel) { Log("已取消：环境缺项没处理"); return false; }
            Log("环境缺项没处理，按你的选择照样试跑");
            return true;
        }

        /// <summary>models\vae 里有没有 2D 图片 VAE（静帧必需）。</summary>
        static bool HasImageVae(string modelsDir)
        {
            try
            {
                string vd = Path.Combine(modelsDir, "vae");
                if (!Directory.Exists(vd)) return false;
                foreach (string f in Directory.GetFiles(vd, "*.safetensors"))
                    if (Path.GetFileName(f).IndexOf("image_vae", StringComparison.OrdinalIgnoreCase) >= 0) return true;
            }
            catch { }
            return false;
        }

        string PromptFor(string mode)
        {
            switch (mode)
            {
                case "ref2va": return txtPromptRef.Text.Trim();
                case "fl2va": return txtPromptFL.Text.Trim();
                case "image": return txtPromptImg.Text.Trim();
                case "viggle": return txtPromptVig.Text.Trim();
                case "inpaint": return txtPromptInp.Text.Trim();
                default: return "";     // board 每镜各自有提示词
            }
        }

        RenderJob BuildJob()
        {
            RenderJob j = new RenderJob();
            j.Mode = CurrentMode();
            j.Prompt = PromptFor(j.Mode);
            if (j.Mode != "board" && j.Prompt.Length == 0) { MessageBox.Show(this, "请先填提示词", "提示"); return null; }
            if (j.Mode == "ref2va")
            {
                foreach (object o in lstRefs.Items) j.Refs.Add(o.ToString());
                foreach (object o in lstRefVideos.Items) j.RefVideos.Add(o.ToString());
                foreach (object o in lstRefAudios.Items) j.RefAudios.Add(o.ToString());
                // 一张参考都没有 = 文生视频（T2VA），不再拦着不让跑
                if (j.Refs.Count + j.RefVideos.Count + j.RefAudios.Count == 0) j.TextOnly = true;
            }
            else if (j.Mode == "fl2va")
            {
                j.FirstFrame = txtFirst.Text.Trim();
                if (j.FirstFrame.Length == 0) { MessageBox.Show(this, "首帧必填（只放首帧也可以）", "提示"); return null; }
                if (!File.Exists(j.FirstFrame)) { MessageBox.Show(this, "首帧文件不存在", "提示"); return null; }
                j.LastFrame = txtLast.Text.Trim();
                if (j.LastFrame.Length > 0 && !File.Exists(j.LastFrame)) { MessageBox.Show(this, "尾帧文件不存在", "提示"); return null; }
            }
            else if (j.Mode == "image")
            {
                // AI 生图：图像编辑时带参考图，文生图就空着
                bool edit = rbImgEdit != null && rbImgEdit.Checked;
                if (edit)
                {
                    foreach (object o in lstImgRefs.Items) j.Refs.Add(o.ToString());
                    if (j.Refs.Count == 0)
                    { MessageBox.Show(this, "图像编辑至少要给一张参考图", "提示"); return null; }
                }
            }
            else if (j.Mode == "viggle")
            {
                j.VigSrc = txtVigSrc.Text.Trim();
                if (j.VigSrc.Length == 0 || !File.Exists(j.VigSrc))
                { MessageBox.Show(this, "Viggle 要选一个源视频", "提示"); return null; }
                j.VigEdit = rbVigEdit.Checked;
                j.VigPins = txtVigPins.Text.Trim();
                foreach (object o in lstVigRefs.Items) j.VigRefs.Add(o.ToString());
                // 0.5.20 的 remake 模式必须至少一张参考图（只给源视频会报
                // "remake mode requires at least one reference image"），先拦住并说清楚
                if (j.VigRefs.Count == 0)
                {
                    MessageBox.Show(this,
                        "Viggle 要至少一张参考图（角色/服装图）。\n\n"
                        + "tela 0.5.20 的 remake 模式只给源视频会直接报：\n"
                        + "remake mode requires at least one reference image\n\n"
                        + "在下面「参考图」里加一张再跑。", "提示");
                    return null;
                }
                // 角色互换 / 视频剪辑用的是两个不同的权重，缺哪个必须先说清楚，
                // 否则会拿另一个（或当前页签的普通模型）去跑出错误结果
                string vigWant = rbVigEdit.Checked ? "edit" : "swap";
                bool vigFound = false;
                foreach (object o in cboCkpt.Items)
                {
                    string nm = o.ToString();
                    if (nm.IndexOf("viggle", StringComparison.OrdinalIgnoreCase) >= 0
                        && nm.IndexOf(vigWant, StringComparison.OrdinalIgnoreCase) >= 0)
                    { vigFound = true; break; }
                }
                if (!vigFound)
                {
                    string label = rbVigEdit.Checked
                        ? "视频剪辑（viggle_remake_edit）"
                        : "角色互换（viggle_remake_swap）";
                    MessageBox.Show(this,
                        "Viggle " + label + " 的权重没找到：models\\diffusion_models 里没有对应的 viggle_remake_*.safetensors。\r\n\r\n"
                        + "用底部「下载…」→ ③ 下载扩展模型补上，下完确认模型下拉选到了它。",
                        "缺 Viggle 模型", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return null;
                }
            }
            else if (j.Mode == "inpaint")
            {
                string canvas = txtCanvas.Text.Trim();
                if (canvas.Length == 0 || !File.Exists(canvas))
                { MessageBox.Show(this, "局部重绘要先选一张底图", "提示"); return null; }
                if (txtMask.Text.Trim().Length == 0)
                { MessageBox.Show(this, "先框选一块要重绘的区域（点「框选生成…」）：局部重绘必须有蒙版，人脸修复也要", "提示"); return null; }
                string mask = txtMask.Text.Trim();
                if (mask.Length > 0)
                {
                    // 允许带 :invert / :feather=N 后缀（盘符的冒号不算后缀）
                    string suffix;
                    string pathOnly = Core.SplitMaskSpec(mask, out suffix);
                    if (!File.Exists(pathOnly))
                    { MessageBox.Show(this, "蒙版文件不存在：" + pathOnly, "提示"); return null; }
                }
                j.CanvasPath = canvas;
                j.MaskSpec = mask;
                j.Denoise = (double)numDenoise.Value;
                j.FaceFix = chkFaceFix.Checked;
                j.DiffDiffusion = chkDiffDiff.Checked;
            }
            else if (j.Mode == "board")
            {
                ApplyShot();
                if (shots.Count == 0) { MessageBox.Show(this, "分镜里还没有镜头，先点「新镜头」", "提示"); return null; }
                for (int i = 0; i < shots.Count; i++)
                {
                    if (shots[i].Prompt.Trim().Length == 0)
                    { MessageBox.Show(this, "第 " + (i + 1) + " 个镜头没写提示词", "提示"); return null; }
                    j.Shots.Add(shots[i]);
                }
                j.Prompt = shots[0].Prompt;
            }
            j.Width = (int)numW.Value;
            j.Height = (int)numH.Value;
            if (j.Mode == "inpaint")
            {
                // 局部重绘按底图尺寸走，避免被裁
                int iw, ih;
                if (Core.InpaintSize(j.CanvasPath, out iw, out ih)) { j.Width = iw; j.Height = ih; }
            }

            // 按首图比例：保持总像素量，宽高各对齐 32
            if (j.Mode == "ref2va" && chkAspectRef.Checked && j.Refs.Count > 0)
            {
                int w, h;
                if (ApplyAspect(j.Refs[0], j.Width, j.Height, out w, out h))
                { j.Width = w; j.Height = h; numW.Value = w; numH.Value = h; }
            }
            else if (j.Mode == "fl2va" && chkAspectFL.Checked && j.FirstFrame.Length > 0)
            {
                int w, h;
                if (ApplyAspect(j.FirstFrame, j.Width, j.Height, out w, out h))
                { j.Width = w; j.Height = h; numW.Value = w; numH.Value = h; }
            }
            // AI 生图-图像编辑：按第一张参考图的宽高比，总像素（百万像素）不变
            else if (j.Mode == "image" && chkAspectImgEdit != null && chkAspectImgEdit.Checked && j.Refs.Count > 0)
            {
                int iw, ih;
                if (Core.ImageSize(j.Refs[0], out iw, out ih))
                {
                    int w, h;
                    Core.FitAspect(iw, ih, (double)numMP.Value, out w, out h);
                    j.Width = w; j.Height = h; numW.Value = w; numH.Value = h;
                    Log("按参考图宽高比：" + iw + "×" + ih + " → 输出 " + w + "×" + h
                        + "（" + ((w * (double)h) / 1000000.0).ToString("0.00") + "MP）");
                }
            }
            // Viggle：按源视频宽高比，总像素（百万像素）不变
            else if (j.Mode == "viggle" && chkAspectVig != null && chkAspectVig.Checked && j.VigSrc.Length > 0)
            {
                int vw, vh;
                if (EnvFixer.VideoSize(j.VigSrc, out vw, out vh))
                {
                    int w, h;
                    Core.FitAspect(vw, vh, (double)numMP.Value, out w, out h);
                    j.Width = w; j.Height = h; numW.Value = w; numH.Value = h;
                    Log("按源视频宽高比：" + vw + "×" + vh + " → 输出 " + w + "×" + h
                        + "（" + ((w * (double)h) / 1000000.0).ToString("0.00") + "MP）");
                }
                else Log("读不到源视频分辨率，按当前宽高比出片");
            }
            if (j.Mode == "image" || j.Mode == "inpaint") j.Frames = 1;
            else if (j.Mode == "board")
            {
                int total = 0;
                foreach (Shot s in j.Shots) total += s.Frames;
                j.Frames = total;
            }
            else j.Frames = Core.SnapFrames((int)Math.Round((double)numSec.Value * 24));

            // Viggle 重制：输出帧数不能超过源视频帧数（tela: remake guide has N frames, M needed）
            if (j.Mode == "viggle")
            {
                if (vigSrcFrames <= 0)
                {
                    double vs;
                    vigSrcFrames = EnvFixer.VideoFrameCount(j.VigSrc, out vs);
                }
                int want = j.Frames;
                int fitFrames = Core.FitViggleFrames(want, vigSrcFrames);
                if (vigSrcFrames > 0 && fitFrames <= 0)
                {
                    MessageBox.Show(this, "源视频只有 " + vigSrcFrames + " 帧，太短了（tela 最少 22 帧）；换一段长一点的视频", "提示");
                    return null;
                }
                if (fitFrames > 0 && fitFrames != want)
                {
                    Log("源视频只有 " + vigSrcFrames + " 帧 → 时长自动改成 " + fitFrames + " 帧（"
                        + Core.FramesToSeconds(fitFrames).ToString("0.00") + " 秒）");
                    j.Frames = fitFrames;
                    numSec.Value = (decimal)Core.FramesToSeconds(fitFrames);
                }
            }
            // 原始秒数在 UI 线程取好放进 job，worker 不再跨线程读 numSec
            j.SecondsChosen = (double)numSec.Value;
            j.Steps = (int)numSteps.Value;
            j.Sampler = SamplerName();
            j.Cfg = (double)numCfg.Value;
            j.Crf = (int)numCrf.Value;
            j.Seed = (int)numSeed.Value;
            // 0=自动：不要算成固定数字再下发，否则空闲显存一变 serve 就会重启（丢 KV 缓存、重载权重）
            j.VramBudget = numVram.Value > 0 ? ((int)numVram.Value).ToString() + "mb" : "";
            j.RamLimitMb = numRamLimit != null && numRamLimit.Value > 0
                ? (int)numRamLimit.Value
                : Core.AutoRamLimitMb();
            j.RefCache = cboRefCache.SelectedIndex <= 0 ? ""
                : (cboRefCache.SelectedIndex == 1 ? "auto" : (cboRefCache.SelectedIndex == 2 ? "dna" : "dna:0,3"));
            j.KeyUntil = j.Mode == "viggle" && numKeyUntil != null ? (double)numKeyUntil.Value : -1;

            // 局部重绘 → 引擎级 options
            if (j.Mode == "inpaint")
            {
                j.Options.Add("canvas=" + j.CanvasPath);
                if (!string.IsNullOrEmpty(j.MaskSpec)) j.Options.Add("mask=" + j.MaskSpec);
                j.Options.Add("denoise=" + j.Denoise.ToString("0.00"));
                if (j.FaceFix) j.Options.Add("facefix=on");
                if (j.DiffDiffusion) j.Options.Add("diff-diffusion=on");
            }
            // Ref2VA 页选了 RefMod 就带上（可和参考图一起用）
            if (j.Mode == "ref2va" && cboRefMod != null && cboRefMod.SelectedIndex > 0)
            {
                string nm = cboRefMod.SelectedItem.ToString();
                j.Options.Add("refmod=" + nm + ":" + ((double)numRefModStrength.Value).ToString("0.00"));
            }

            // ---- 高级页：省内存 / 提速 / 参考策略 ----
            if (numGpuLimit != null && numGpuLimit.Value > 0) j.GpuLimit = (int)numGpuLimit.Value;
            if (chkSwigluOff != null) j.SwigluOff = chkSwigluOff.Checked;
            if (cboSparkReblock != null && cboSparkReblock.SelectedIndex > 0)
                j.SparkReblock = cboSparkReblock.SelectedItem.ToString();
            if (cboStepCache != null && cboStepCache.SelectedIndex > 0)
                j.StepCache = cboStepCache.SelectedItem.ToString();
            if (numStepThresh != null) j.StepCacheThresh = (double)numStepThresh.Value;
            if (cboRefScale != null && cboRefScale.SelectedIndex > 0)
                j.RefScale = cboRefScale.SelectedIndex == 1 ? "match" : "max";
            if (chkPromptOnly != null) j.PromptOnlyRefs = chkPromptOnly.Checked;
            if (txtPins != null) j.Pins = txtPins.Text.Trim();
            // Viggle 页自己的锁定帧优先（两处都填时不要互相覆盖）
            if (j.Mode == "viggle" && j.VigPins.Length > 0) j.Pins = j.VigPins;
            // 0.5.20 的 --pins 要求「每张参考图一个」（视频不算）：数量不对引擎会直接拒
            {
                int imgRefs = j.Mode == "viggle" ? j.VigRefs.Count : (j.Mode == "ref2va" ? j.Refs.Count : 0);
                string pinErr = Core.PinsProblem(j.Pins, imgRefs);
                if (pinErr.Length > 0) { MessageBox.Show(this, pinErr, "提示"); return null; }
            }
            if (txtAudioWin != null) j.AudioWindow = txtAudioWin.Text.Trim();
            if (cboPixFmt != null && cboPixFmt.SelectedIndex == 1) j.PixFmt = "yuv444p";
            if (txtNameTemplate != null) j.NameTemplate = txtNameTemplate.Text.Trim();
            if (cboTextEnc != null && cboTextEnc.SelectedIndex > 0) j.TextEncoder = cboTextEnc.SelectedItem.ToString();
            if (cboPlatoKey != null && cboPlatoKey.SelectedIndex > 0) j.PlatoKey = cboPlatoKey.SelectedItem.ToString();
            if (j.TextEncoder.Length > 0)
            {
                // tela 只收 embed_tokens 为浮点的编码器；ComfyUI 那份 int8_convrot 会在 serve 启动时被拒
                string embedErr = PlatoKey.EmbedProblem(j.TextEncoder);
                if (embedErr.Length > 0) { MessageBox.Show(this, embedErr, "这个编码器 tela 不收"); return null; }
            }
            // 视觉输入的数量：参考图/视频/音频、首尾帧、Viggle 源视频、局部重绘底图都算
            // （以前漏了首尾帧、Viggle 源视频和底图：选纯文本编码器时会等引擎报 vision tower）
            int visionInputs = j.Refs.Count + j.RefVideos.Count
                + (j.VigRefs == null ? 0 : j.VigRefs.Count)
                + ((j.FirstFrame.Length > 0 || j.LastFrame.Length > 0) ? 1 : 0)
                + (j.VigSrc.Length > 0 ? 1 : 0)
                + (j.CanvasPath.Length > 0 ? 1 : 0);
            foreach (Shot vs in j.Shots) visionInputs += vs.Refs.Count + (vs.FirstFrame.Length > 0 ? 1 : 0);
            if (j.PlatoKey.Length > 0)
            {
                // 引擎在 plato_key.cpp 里硬校验：来源维度 == 编码器隐藏维度、目标维度 == 32B 隐藏维度。
                // 这两条在这边先查，别让用户白等 20 秒 serve 起来再被拒。
                string md = txtModels == null ? "" : txtModels.Text.Trim();
                string pkProblem = PlatoKey.CheckPair(md, j.TextEncoder, j.PlatoKey);
                if (pkProblem.Length > 0) { MessageBox.Show(this, pkProblem, "Plato Key 检查没过"); return null; }
                PlatoKeyProbe probe = PlatoKey.Probe(j.PlatoKey);
                if (visionInputs > 0)
                {
                    // 带参考素材时还要求编码器有视觉塔：纯文本 qwen_3_4b 配 4B 的 key 维度也能对上，
                    // 但一跑就报 vision inputs provided but vision tower is not loaded。
                    string vp = PlatoKey.VisionProblem(j.TextEncoder, j.PlatoKey);
                    if (vp.Length > 0) { MessageBox.Show(this, vp, "这个组合带不了参考素材"); return null; }
                }
                if (!probe.HasVision)
                    Log("提醒：这个 Plato Key 没有 vision 张量，参考图/视频的视觉特征投影不了；纯文本提示词不受影响。");
            }
            else if (j.TextEncoder.Length > 0)
            {
                if (visionInputs > 0
                    && !PlatoKey.HasVisionTower(j.TextEncoder))
                {
                    MessageBox.Show(this,
                        "编码器 " + Path.GetFileName(j.TextEncoder) + " 没有视觉塔（不是 Qwen3-VL 系），这次又带了参考素材。\r\n\r\n"
                        + "引擎会报 vision inputs provided but vision tower is not loaded。\r\n\r\n"
                        + "换成带视觉塔且 embed 为浮点的编码器（qwen3vl_4b_bf16 / 8B BF16 / 默认 32B），或者这次不带参考图/视频。",
                        "这个编码器带不了参考素材");
                    return null;
                }
                Log("提醒：选了小编码器但没配 Plato Key。引擎要把小编码器的隐藏态投影到 32B 空间才用得上 key，"
                    + "去「高级选项 → Plato Key → 管理…」选一个配套的。");
            }

            // ---- 控制页：ControlNet ----
            if (chkCtrlOn != null && chkCtrlOn.Checked)
            {
                string cm = cboControlModel == null || cboControlModel.SelectedItem == null ? "" : cboControlModel.SelectedItem.ToString();
                string cp = txtControlPath == null ? "" : txtControlPath.Text.Trim();
                if (cm.Length == 0) { MessageBox.Show(this, "控制页：先选 ControlNet 模型（模型目录 model_patches 里）", "提示"); return null; }
                if (cp.Length == 0 || !File.Exists(cp)) { MessageBox.Show(this, "控制页：控制图/视频不存在", "提示"); return null; }
                j.ControlNet = cm;
                j.Control = cp;
                j.ControlStrength = (double)numCtrlStrength.Value;
                j.ControlStart = (double)numCtrlStart.Value;
                j.ControlEnd = (double)numCtrlEnd.Value;
            }

            // 长视频窗口化：在 UI 线程把值取进 job，worker 线程不碰控件
            if (chkWide.Checked && (j.Mode == "ref2va" || j.Mode == "fl2va" || j.Mode == "viggle"))
            {
                j.Wide = true;
                j.WinFrames = (int)numWinFrames.Value;
                j.WinOverlap = (int)numWinOverlap.Value;
                j.WinBlend = cboWinBlend.SelectedItem == null ? "auto" : cboWinBlend.SelectedItem.ToString();
            }

            string ext = (j.Mode == "image" || j.Mode == "inpaint") ? ".png" : ".mp4";
            j.OutputPath = AutoOut.Length > 0
                ? Core.UniquePath(AutoOut)
                : Core.UniquePath(Core.MakeDefaultOutput(j.Mode, ext));
            // 自定义命名模板（本地生效，不动引擎）
            if (j.NameTemplate.Length > 0 && AutoOut.Length == 0)
            {
                string dir = Path.GetDirectoryName(j.OutputPath);
                string nm = ApplyNameTemplate(j.NameTemplate, j);
                if (nm.Length > 0) j.OutputPath = Core.UniquePath(Path.Combine(dir, nm + ext));
            }
            j.Loras.Clear();
            if (cboLora.SelectedIndex > 0) j.Loras.Add(new LoraPick(cboLora.SelectedItem.ToString(), 1.0));
            foreach (LoraPick p in extraLoras)
                if (p != null && !p.IsEmpty && p.Strength > 0) j.Loras.Add(p);
            List<LoraPick> activeLoras = Core.ActiveLoras(j.Loras);
            if (activeLoras.Count > 0) j.Lora = activeLoras[0].Name;
            // pi-H3 DWD 适配器：自带权重覆盖，必须用 --dwd-adapter，采样器/步数跟着走
            foreach (LoraPick p in activeLoras)
            {
                if (!Core.IsDwdAdapter(p.Name)) continue;
                j.Sampler = "piflow";
                j.Steps = Core.DwdSteps(p.Name);
                Log("选了 DWD 适配器 " + p.Name + "：采样器自动用 piflow，" + j.Steps + " 步");
                break;
            }
            return j;
        }

        void RunWorker(string exe, string modelsDir, string checkpoint, RenderJob job)
        {
            List<string> tempRefs = new List<string>();
            try
            {
                // pi-H3 的 DWD 适配器不是 LoRA：走 --dwd-adapter，不能拼 :branch；也不能和别的 LoRA 混用
                List<LoraPick> activeLoras = Core.ActiveLoras(job.Loras);
                List<string> loraSpecs = new List<string>();
                string dwd = "";
                foreach (LoraPick pick in activeLoras)
                {
                    if (Core.IsDwdAdapter(pick.Name))
                    {
                        if (activeLoras.Count > 1)
                        {
                            Finish(false, "DWD 适配器（" + pick.Name + "）不能和别的 LoRA 一起挂："
                                + "它自带整套权重覆盖，只能单独用。把多 LoRA 里的其他槽清空再跑。");
                            return;
                        }
                        dwd = Path.Combine(modelsDir, "loras", pick.Name);
                        Log("DWD 适配器：" + pick.Name + "（走 --dwd-adapter，不是 LoRA）");
                        // 实测：INT4 预量化基底上，tela 无论 :branch 还是 --dwd-adapter 都会拒
                        // （DWD 要 fold 进权重，INT4 已经量化死了）
                        if (checkpoint.IndexOf("int4", StringComparison.OrdinalIgnoreCase) >= 0)
                        {
                            Log("当前权重：" + checkpoint + "（INT4 预量化）");
                            Log("tela 原文：requires ':fold' on an INT8/BF16 base checkpoint"
                                + "；而 --dwd-adapter 自己也要 fold → INT4 权重上两边都走不通。");
                            Finish(false, "pi-H3 DWD 适配器不能配 INT4 权重（当前：" + checkpoint + "）："
                                + "要用它得换 INT8/BF16 基底（Viggle 视频编辑页用的就是 INT8，切过去再选它就行），"
                                + "或者把 LoRA 选回「（不挂 LoRA）」");
                            return;
                        }
                        continue;
                    }
                    loraSpecs.Add(Core.LoraSpec(pick.Name, pick.Strength));
                }
                if (loraSpecs.Count > 0)
                {
                    List<string> shown = new List<string>();
                    foreach (LoraPick pick in activeLoras)
                        if (!Core.IsDwdAdapter(pick.Name))
                            shown.Add(pick.Name + " ×" + pick.Strength.ToString("0.0#") + "（branch）");
                    Log("LoRA 共 " + shown.Count + " 个：" + string.Join("、", shown.ToArray()));
                }
                string loraSignature = Core.LoraSignature(activeLoras);
                // 小编码器/Plato Key 是 serve 启动参数：变了必须重启
                string encSignature = (job.TextEncoder ?? "") + "|" + (job.PlatoKey ?? "");
                if (job.TextEncoder.Length > 0 && !Core.EngineHasFlag(exe, "--text-encoder"))
                {
                    Finish(false, "这个 tela 引擎不支持 --text-encoder（要 0.5.20+）。把高级页的文本编码器改回「默认 32B」。");
                    return;
                }
                if (job.PlatoKey.Length > 0 && !Core.EngineHasFlag(exe, "--plato-key"))
                {
                    Finish(false, "这个 tela 引擎不支持 --plato-key（要 0.5.20+）。把高级页的 Plato Key 改回「不用」。");
                    return;
                }
                if (job.ControlNet.Length > 0)
                {
                    if (!Core.EngineHasFlag(exe, "--controlnet"))
                    {
                        Finish(false, "这个 tela 引擎不支持 --controlnet（要 0.5.20+）。升级引擎，或在控制页取消勾选。");
                        return;
                    }
                    if (job.Wide)
                    {
                        Finish(false, "ControlNet 不能和「长视频窗口化」同时用（tela 会直接拒）。取消窗口化或取消 ControlNet。");
                        return;
                    }
                    if (job.StepCache.Length > 0 || job.RefCache.Length > 0)
                    {
                        Finish(false, "ControlNet 不能和步进缓存 / DnA 参考缓存同时用（tela 会直接拒）。把这两个关掉再跑。");
                        return;
                    }
                    // tela 0.5.20 的 ControlNet 只支持 INT8/BF16 的 DiT：INT4（w4a8）权重会被引擎拒
                    // "controlnet: --controlnet needs --quant dit=int8 or dit=bf16"
                    if (checkpoint.IndexOf("int4", StringComparison.OrdinalIgnoreCase) >= 0
                        || checkpoint.IndexOf("nvfp4", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        Finish(false, "ControlNet 需要 INT8 / BF16 的 DiT 权重，当前用的是 INT4（" + checkpoint + "）。\r\n\r\n"
                            + "两个办法：\r\n"
                            + "① 换 INT8 的 checkpoint（例如 ref2va / FL2VA 的 pruned_int8_convrot 版本，约 21 GB）；\r\n"
                            + "② 或在「控制 ControlNet」页取消勾选，不用控制网。\r\n\r\n"
                            + "（ControlNet-Union v2 的 pruned adaln_basis 只对 INT8/BF16 生效，INT4 已经量化死，转不回来。）");
                        return;
                    }
                }
                // 模型 / LoRA / DWD / 编码器 / GPU 上限 / 显存预算 变了要重启 serve
                // 显存预算和 GPU 节流在 0.5.20 里是服务级参数，老引擎（<0.5.20）只认请求体，所以按版本分开
                bool capsAtServe = Core.VersionAtLeast(Core.TelaVersion(exe), "0.5.20");
                int gpuWanted = capsAtServe ? job.GpuLimit : 0;
                string vramWanted = (capsAtServe && job.VramBudget != null && job.VramBudget != "auto") ? job.VramBudget : "";
                if (!serve.IsRunning || serve.CurrentCheckpoint != checkpoint
                    || serve.CurrentLora != loraSignature || serve.CurrentDwd != dwd
                    || serve.CurrentEncoder != encSignature || serve.CurrentGpuLimit != gpuWanted
                    || serve.CurrentVramBudget != vramWanted)
                {
                    // 残留的 tela.exe 会白占显存，先提醒（不擅自杀，可能是你另一个任务）
                    try
                    {
                        System.Diagnostics.Process[] others = System.Diagnostics.Process.GetProcessesByName("tela");
                        if (others.Length > 0 && !serve.IsRunning)
                            Log("提醒：系统里还有 " + others.Length + " 个 tela.exe（可能是上次没退干净的），它们在占显存/内存；"
                                + "要清的话在任务管理器结束 tela.exe。");
                    }
                    catch { }
                    long vf, vt;
                    Core.GpuMemory(out vf, out vt);
                    if (vt > 0 && vf >= 0 && vf < vt * 0.6)
                        Log("提醒：显存只剩 " + vf + " / " + vt + " MB，别的东西占了 "
                            + ((vt - vf) / 1024.0).ToString("0.0") + " GB；显存不富裕时删掉参考视频或缩短时长更稳。");
                    SetStatus("启动 tela serve（首次要加载 11 GB 权重，约 6~10 秒）…");
                    serve.RamLimitMb = job.RamLimitMb;
                    serve.TextEncoder = job.TextEncoder;
                    serve.PlatoKey = job.PlatoKey;
                    serve.GpuLimit = gpuWanted;
                    serve.VramBudget = vramWanted;
                    serve.Start(exe, modelsDir, checkpoint, loraSpecs, dwd, AppInfo.DefaultPort, Log);
                    if (!serve.WaitReady(120, Log))
                    {
                        // 把 tela 自己的报错原文贴出来，别让用户只看到「没起来，看日志」
                        string tail = serve.TailLog(6).Trim();
                        if (tail.Length > 0) Log("—— tela 说 ——" + Environment.NewLine + tail);
                        Finish(false, "tela serve 没起来（原因见上面 tela 原文）");
                        return;
                    }
                }
                else
                {
                    SetStatus("复用已就绪的 tela serve（KV 缓存生效）…");
                }

                // 分镜：每镜单独渲染再拼接（tela 的 --shots 只在命令行侧，HTTP 接口没有）
                if (job.Mode == "board") { RunStoryboard(job); return; }

                // 参考图转 ASCII（转存出来的副本任务结束会删掉，原图不动）
                List<string> refs = new List<string>();
                List<string> allRefs = new List<string>();
                allRefs.AddRange(job.Refs);
                allRefs.AddRange(job.RefVideos);
                allRefs.AddRange(job.RefAudios);
                if (job.Mode == "viggle")
                {
                    allRefs.Clear();
                    if (job.VigSrc.Length > 0) allRefs.Add(job.VigSrc);
                    allRefs.AddRange(job.VigRefs);
                }
                foreach (string refPath in allRefs)
                {
                    string note;
                    string safe = Core.SafePath(refPath, out note);
                    if (note.Length > 0) Log(note);
                    if (safe != refPath) tempRefs.Add(safe);
                    // 参考图策略：:match / :max 跟 ComfyUI 对齐（引擎说明里是 image-only）；
                    // :prompt 只进提示词编码器（图片/视频），音频不能带这些后缀
                    string spec = safe;
                    if (job.Mode == "ref2va" || job.Mode == "image")
                    {
                        string ext = Path.GetExtension(safe).ToLowerInvariant();
                        bool isImage = ext == ".png" || ext == ".jpg" || ext == ".jpeg" || ext == ".webp" || ext == ".bmp";
                        bool isVideo = ext == ".mp4" || ext == ".webm" || ext == ".mov" || ext == ".mkv";
                        if (job.PromptOnlyRefs && (isImage || isVideo)) spec += ":prompt";
                        if (job.RefScale.Length > 0 && isImage) spec += ":" + job.RefScale;
                    }
                    refs.Add(spec);
                }
                string first = job.FirstFrame, last = job.LastFrame;
                if (first.Length > 0) { string n1; string s1 = Core.SafePath(first, out n1); if (n1.Length > 0) Log(n1); if (s1 != first) tempRefs.Add(s1); first = s1; }
                if (last.Length > 0) { string n2; string s2 = Core.SafePath(last, out n2); if (n2.Length > 0) Log(n2); if (s2 != last) tempRefs.Add(s2); last = s2; }

                // 局部重绘：底图/蒙版也要转 ASCII（tela 按 ANSI 读路径，中文会炸）
                if (job.Mode == "inpaint")
                {
                    string n1;
                    string safeCanvas = Core.SafePath(job.CanvasPath, out n1);
                    if (n1.Length > 0) Log(n1);
                    if (safeCanvas != job.CanvasPath) tempRefs.Add(safeCanvas);
                    job.Options.RemoveAll(delegate(string s) { return s.StartsWith("canvas="); });
                    job.Options.Insert(0, "canvas=" + safeCanvas);

                    if (!string.IsNullOrEmpty(job.MaskSpec))
                    {
                        string suffix;
                        string mp = Core.SplitMaskSpec(job.MaskSpec, out suffix);
                        string n2;
                        string safeMask = Core.SafePath(mp, out n2);
                        if (n2.Length > 0) Log(n2);
                        if (safeMask != mp) tempRefs.Add(safeMask);
                        job.Options.RemoveAll(delegate(string s) { return s.StartsWith("mask="); });
                        job.Options.Add("mask=" + safeMask + suffix);
                    }
                }

                Dictionary<string, object> body = new Dictionary<string, object>();
                body["prompt"] = job.Prompt;
                if (job.TextOnly) Log("没选参考 → 按文生视频（T2VA）提交：只发提示词，不带 refs");
                body["size"] = job.Width + "x" + job.Height;
                if (job.Mode == "viggle")
                {
                    body["refs"] = refs.ToArray();
                    if (job.VigPins.Length > 0) body["pins"] = job.VigPins;
                    if (job.KeyUntil >= 0) body["keyframe_until"] = job.KeyUntil;
                    body["remake"] = true;
                    body["frames"] = job.Frames;
                    body["steps"] = job.Steps;
                }
                else if (job.Mode == "image" || job.Mode == "inpaint")
                {
                    if (refs.Count > 0) body["refs"] = refs.ToArray();
                    body["frames"] = 1;
                }
                else
                {
                    // 空 refs 不要发：不发 refs 就是文生视频（T2VA），发了空数组反而可能被引擎当非法参数
                    if (job.Mode == "ref2va" && refs.Count > 0) body["refs"] = refs.ToArray();
                    if (job.Mode == "fl2va") { body["first_frame"] = first; if (last.Length > 0) body["last_frame"] = last; }
                    body["frames"] = job.Frames;
                    body["steps"] = job.Steps;
                }
                body["sampler"] = job.Sampler;
                body["cfg"] = job.Cfg;
                body["crf"] = job.Crf;
                // 显存预算：0.5.20 起 HTTP 不收（会 400），只能 serve 启动时给；老引擎仍走请求体
                if (!capsAtServe && !string.IsNullOrEmpty(job.VramBudget) && job.VramBudget != "auto")
                    body["vram_budget"] = job.VramBudget;
                if (job.RefCache.Length > 0) body["ref_cache"] = job.RefCache;
                if (job.Wide)
                {
                    body["window_frames"] = job.WinFrames;
                    body["window_overlap"] = job.WinOverlap;
                    body["window_blend"] = string.IsNullOrEmpty(job.WinBlend) ? "auto" : job.WinBlend;
                }
                if (job.Seed >= 0) body["seed"] = job.Seed;
                // 锁定帧 / 音频窗口 / 像素格式
                bool pinsOk = job.Mode == "ref2va" || job.Mode == "fl2va" || job.Mode == "viggle";
                if (pinsOk && job.Pins.Length > 0) body["pins"] = job.Pins;
                if (job.AudioWindow.Length > 0 && job.Mode != "image" && job.Mode != "inpaint")
                    body["audio"] = "forced:" + job.AudioWindow;
                if (job.PixFmt.Length > 0) body["pix_fmt"] = job.PixFmt;
                // 引擎级参数（局部重绘的 canvas/mask/denoise/facefix、RefMod、省内存/提速/控制）
                // GPU 节流同理：0.5.20 起只能走 serve 启动参数，老引擎还能在 options 里传
                if (!capsAtServe && job.GpuLimit > 0) job.Options.Add("gpu_limit=" + job.GpuLimit);
                if (job.SwigluOff) job.Options.Add("swiglu_quant=off");
                if (job.SparkReblock.Length > 0) job.Options.Add("spark_reblock_reuse=" + job.SparkReblock);
                if (job.StepCache.Length > 0)
                {
                    job.Options.Add("step_cache=" + job.StepCache);
                    job.Options.Add("step_cache_thresh=" + job.StepCacheThresh.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture));
                }
                if (job.ControlNet.Length > 0)
                {
                    string n3;
                    string ctrlModel = job.ControlNet;
                    if (!File.Exists(ctrlModel)) ctrlModel = Path.Combine(modelsDir, "model_patches", job.ControlNet);
                    // 0.5.20 的 HTTP options 只认「裸文件名」，带盘符/分隔符会被 400 拒：
                    // 'options' must be a bare model identifier without path separators
                    string note;
                    string ctrlBare = Core.LinkIntoModelPatches(ctrlModel, modelsDir, out note);
                    if (note.Length > 0) Log(note);
                    if (ctrlBare.Length == 0)
                    {
                        Finish(false, "ControlNet 模型找不到，或放不进 models\\model_patches：\r\n" + ctrlModel
                            + "\r\n\r\n0.5.20 的接口只认 model_patches 里的裸文件名（不能带盘符路径）。"
                            + "把 .safetensors 放进 models\\model_patches 再选一次。");
                        return;
                    }
                    string safeControl = Core.SafePath(job.Control, out n3);
                    if (n3.Length > 0) Log(n3);
                    if (safeControl != job.Control) tempRefs.Add(safeControl);
                    job.Options.Add("controlnet=" + ctrlBare + ":"
                        + job.ControlStrength.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture) + ":"
                        + job.ControlStart.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture) + ":"
                        + job.ControlEnd.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture));
                    job.Options.Add("control=" + safeControl);
                    Log("ControlNet：" + ctrlBare + "（强度 " + job.ControlStrength.ToString("0.00") + "，"
                        + job.ControlStart.ToString("0.00") + "→" + job.ControlEnd.ToString("0.00") + "）");
                }
                if (job.Options.Count > 0) body["options"] = job.Options.ToArray();

                string json = Core.ToJson(body);
                if (cancelRequested) { Finish(false, "已取消（未提交）"); return; }
                if (job.Mode == "ref2va" || job.Mode == "fl2va" || job.Mode == "viggle")
                {
                    int wantFrames = (int)Math.Round(job.SecondsChosen * 24);
                    if (wantFrames != job.Frames)
                        Log("时长 " + job.SecondsChosen.ToString("0.00") + " 秒 → 对齐成 " + job.Frames
                            + " 帧（" + Core.FramesToSeconds(job.Frames).ToString("0.00") + " 秒，tela 只认 17k+5 帧）");
                }
                Log("请求：" + json.Length + " 字节　" + (serve.SupportsV1 ? "走 /v1 接口" : "走旧接口 /render"));

                string outPath = job.OutputPath;
                Dictionary<string, object> stats = ExecJob(job, json, outPath);

                long encode = Core.GetLong(stats, "encode_ms"), dit = Core.GetLong(stats, "dit_ms");
                long decode = Core.GetLong(stats, "decode_ms"), wall = Core.GetLong(stats, "wall_ms");
                bool cacheHit = stats != null && stats.ContainsKey("cache_hit") && stats["cache_hit"] is bool && (bool)stats["cache_hit"];

                Log(string.Format("完成：总 {0:0.0}s（编码 {1:0.0}s · DiT {2:0.0}s · 解码 {3:0.0}s）{4}",
                    wall / 1000.0, encode / 1000.0, dit / 1000.0, decode / 1000.0, cacheHit ? "（缓存命中）" : ""));
                Log("成片：" + outPath);
                if (File.Exists(outPath))
                {
                    try { Process.Start("explorer.exe", "/select,\"" + outPath + "\""); } catch { }
                }
                Finish(true, "完成 → " + outPath);
            }
            catch (OperationCanceledException)
            {
                Finish(false, "已取消（tela 当前任务被中断）");
            }
            catch (Exception ex)
            {
                string tail = serve.TailLog(12);
                if (tail.Length > 0) Log("—— tela 日志尾部 ——" + Environment.NewLine + tail);
                Finish(false, "失败：" + ex.Message);
            }
            finally
            {
                foreach (string t in tempRefs)
                {
                    try { if (File.Exists(t)) File.Delete(t); } catch { }
                }
            }
        }

        // ---------------- 提交任务：新接口 /v1，老内核退回 /render ----------------

        /// <summary>按内核版本选接口；/v1 撞 404 自动降级（用户装了老 tela 也不会炸）。</summary>
        Dictionary<string, object> ExecJob(RenderJob job, string json, string outPath)
        {
            if (serve.SupportsV1)
            {
                try
                {
                    return ExecV1(job, json, outPath);
                }
                catch (Exception ex)
                {
                    if (ex.Message.IndexOf("404", StringComparison.Ordinal) < 0) throw;
                    serve.DisableV1();
                    Log("tela 没有 /v1 接口（版本 " + (serve.Version.Length == 0 ? "未知" : serve.Version) + "），退回旧接口 /render");
                }
            }
            return ExecLegacy(job, json);
        }

        /// <summary>旧接口：同步等结果，tela 自己写文件。</summary>
        Dictionary<string, object> ExecLegacy(RenderJob job, string json)
        {
            SetStatus("已提交，等待 tela 返回（" + (job.Mode == "image" ? "静帧" : job.Frames + " 帧 / " + job.Steps + " 步") + "）…");
            Dictionary<string, object> body = Core.ParseJson(json);
            body["out"] = job.OutputPath;
            string resp = Core.HttpPostJson("http://127.0.0.1:" + serve.Port + "/render", Core.ToJson(body));
            Dictionary<string, object> r = Core.ParseJson(resp);
            if (r == null) throw new Exception("tela 返回无法解析：" + Cut(resp, 200));
            return r;
        }

        /// <summary>新接口：静帧走 images，视频走异步 /v1/videos（有真进度）。</summary>
        Dictionary<string, object> ExecV1(RenderJob job, string json, string outPath)
        {
            string baseUrl = "http://127.0.0.1:" + serve.Port;
            if (job.Mode == "image" || job.Mode == "inpaint") return ExecV1Image(job, json, outPath, baseUrl);

            Dictionary<string, object> body = Core.ParseJson(json);
            body.Remove("out");
            string resp = Core.HttpPostJson(baseUrl + "/v1/videos", Core.ToJson(body), 120);
            Dictionary<string, object> started = Core.ParseJson(resp);
            if (started == null) throw new Exception("tela 返回无法解析：" + Cut(resp, 200));
            string id = Core.GetStr(started, "id");
            if (id.Length == 0) throw new Exception("tela 没给任务 id：" + Cut(resp, 200));
            Log("已排队：" + id + "（" + job.Frames + " 帧 / " + job.Steps + " 步）");
            SetStatus("生成中…（tela 正在跑，进度会实时更新）");

            DateTime t0 = DateTime.Now;
            int lastPct = -1;
            int lastLoggedPct = -1;
            int failStreak = 0;
            // 轮询上限按工作量放大：60 秒长片（14 个窗口）真机可能跑 30 分钟以上，不能死卡 30 分钟放弃
            int maxSec = (int)Math.Min(86400, Math.Max(1800, job.Frames * (double)Math.Max(1, job.Steps) * 1.5));
            Dictionary<string, object> st = null;
            while (true)
            {
                if (cancelRequested)
                {
                    try { Core.HttpDelete(baseUrl + "/v1/videos/" + id, 10); } catch { }
                    try { serve.Stop(); } catch { }   // tela 不能中途取消，只能把 serve 关掉
                    throw new OperationCanceledException();
                }
                Thread.Sleep(600);
                try { st = Core.ParseJson(Core.HttpGet(baseUrl + "/v1/videos/" + id, 20)); failStreak = 0; }
                catch
                {
                    // 以前这里直接 continue：serve 崩了会 30 分钟里一直空转、不给任何提示
                    failStreak++;
                    if (!serve.IsRunning && failStreak >= 3)
                        throw new Exception("tela serve 已经退出了（崩溃或被关闭），任务没跑完；原因看上面 tela 日志尾部");
                    if (failStreak >= 30)
                        throw new Exception("连不上 tela serve（连续 " + failStreak + " 次轮询失败），任务可能已经中断");
                    continue;
                }
                if (st == null) continue;

                string status = Core.GetStr(st, "status");
                int pct = (int)Core.GetLong(st, "progress");
                string err = Core.ErrorText(st);
                if (pct != lastPct)
                {
                    lastPct = pct;
                    SetBar(pct);
                    // 日志只记每 20% 一次，别把框刷满；状态栏每次都更新
                    if (lastLoggedPct < 0 || pct - lastLoggedPct >= 20 || pct >= 100)
                    {
                        Log("生成中 " + pct + "%");
                        lastLoggedPct = pct;
                    }
                }
                SetStatusQuiet("生成中 " + pct + "%　已用 " + ((int)(DateTime.Now - t0).TotalSeconds) + " 秒");
                if (status == "completed") break;
                if (status == "failed" || err.Length > 0)
                {
                    Log("任务 " + id + " 失败（status=" + status + "）");
                    throw new Exception("tela 失败：" + (err.Length > 0 ? err : "没给原因（status=" + status + "）")
                        + (Core.LooksLikeOom(err) ? "\r\n→ 看着像显存/内存不够：把时长或分辨率调小，或勾上「长视频窗口化」把长片切块跑" : "")
                        + (err.IndexOf("needs --quant dit=int8 or dit=bf16", StringComparison.OrdinalIgnoreCase) >= 0
                            ? "\r\n→ ControlNet 只支持 INT8/BF16 的 DiT：当前是 INT4 权重，换 INT8 checkpoint 或取消 ControlNet" : "")
                        + (err.IndexOf("vision tower is not loaded", StringComparison.OrdinalIgnoreCase) >= 0
                            ? "\r\n→ 这次带了参考图/视频，但文本编码器没有视觉塔（qwen_3_4b 不是 Qwen3-VL）。"
                              + "高级选项里换成 qwen3vl_4b/8b/32b，或者这次不带参考素材" : ""));
                }
                if ((DateTime.Now - t0).TotalSeconds > maxSec)
                    throw new Exception("等了 " + (maxSec / 60) + " 分钟还没跑完，已放弃等待（tela 可能还在跑，去任务管理器看 tela.exe）");
            }
            SetBar(100);

            byte[] data = Core.HttpGetBytes(baseUrl + "/v1/videos/" + id + "/content", 300);
            if (data == null || data.Length < 1024)
                throw new Exception("拿到的视频文件不对（" + (data == null ? 0 : data.Length) + " 字节）");
            string dir = Path.GetDirectoryName(outPath);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            File.WriteAllBytes(outPath, data);
            try { Core.HttpDelete(baseUrl + "/v1/videos/" + id, 15); } catch { }
            Log("已下载成片 " + (data.Length / 1024) + " KB");

            Dictionary<string, object> tela = Core.Sub(st, "tela");
            return tela != null ? tela : new Dictionary<string, object>();
        }

        /// <summary>静帧：文生图 / 图像编辑，拿 b64 自己写 PNG。</summary>
        Dictionary<string, object> ExecV1Image(RenderJob job, string json, string outPath, string baseUrl)
        {
            bool edit = job.Refs.Count > 0;
            Dictionary<string, object> body = Core.ParseJson(json);
            body.Remove("out");
            body.Remove("crf");                     // png 用不上
            body["response_format"] = "b64_json";
            body["output_format"] = "png";
            if (!edit) body.Remove("refs");

            SetStatus("已提交（" + (edit ? "图像编辑" : (job.Mode == "inpaint" ? "局部重绘" : "文生图")) + "），等 tela 出图…");
            string resp = Core.HttpPostJson(baseUrl + (edit ? "/v1/images/edits" : "/v1/images/generations"),
                Core.ToJson(body), 1800);
            Dictionary<string, object> r = Core.ParseJson(resp);
            if (r == null) throw new Exception("tela 返回无法解析：" + Cut(resp, 200));

            string b64 = Core.FirstB64(r);
            if (b64.Length == 0) throw new Exception("tela 没返回图片（b64_json 为空）：" + Cut(resp, 200));
            byte[] png = Convert.FromBase64String(b64);
            string dir = Path.GetDirectoryName(outPath);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            File.WriteAllBytes(outPath, png);
            Log("已保存 PNG " + (png.Length / 1024) + " KB");

            Dictionary<string, object> tela = Core.Sub(r, "tela");
            return tela != null ? tela : new Dictionary<string, object>();
        }

        static string Cut(string s, int n)
        {
            if (s == null) return "";
            return s.Length <= n ? s : s.Substring(0, n) + "…";
        }

        void SetBar(int pct)
        {
            try
            {
                if (InvokeRequired) { BeginInvoke((Action)delegate { SetBar(pct); }); return; }
                if (pct < 0) pct = 0;
                if (pct > 100) pct = 100;
                if (bar.Style != ProgressBarStyle.Continuous)
                {
                    bar.MarqueeAnimationSpeed = 0;
                    bar.Style = ProgressBarStyle.Continuous;
                }
                bar.Value = pct;
            }
            catch { }
        }

        // ---------------- 分镜：逐镜渲染 + 拼接 ----------------

        void RunStoryboard(RenderJob job)
        {
            string ffmpeg = EnvFixer.FindFfmpeg();
            if (ffmpeg.Length == 0)
            {
                Finish(false, "分镜要用 ffmpeg 拼片子：先「环境检测」→「一键安装缺失项」把 ffmpeg 装上");
                return;
            }

            int n = job.Shots.Count;
            List<string> parts = new List<string>();
            List<string> tempFiles = new List<string>();
            DateTime t0 = DateTime.Now;
            try
            {
                Log("分镜：" + n + " 个镜头，合计 " + Core.FramesToSeconds(job.Frames).ToString("0.0") + " 秒　"
                    + job.Width + "×" + job.Height + " / " + job.Steps + " 步 / " + job.Sampler);
                string prevPart = "";
                for (int i = 0; i < n; i++)
                {
                    if (cancelRequested) { Finish(false, "已取消（分镜中断，已生成的片段留在 data\\parts）"); return; }
                    Shot s = job.Shots[i];
                    Log("—— 镜头 " + (i + 1) + "/" + n + "：" + s.Prompt);

                    Dictionary<string, object> body = new Dictionary<string, object>();
                    body["prompt"] = s.Prompt;
                    body["size"] = job.Width + "x" + job.Height;
                    body["frames"] = s.Frames;
                    body["steps"] = job.Steps;
                    body["sampler"] = job.Sampler;
                    body["cfg"] = job.Cfg;
                    body["crf"] = job.Crf;
                    if (!serve.CapsAtServe && !string.IsNullOrEmpty(job.VramBudget) && job.VramBudget != "auto")
                        body["vram_budget"] = job.VramBudget;
                    if (job.RefCache.Length > 0) body["ref_cache"] = job.RefCache;
                    if (job.Seed >= 0) body["seed"] = job.Seed + i;   // 每镜错开种子

                    // 参考图（每镜自己的）
                    List<string> refs = new List<string>();
                    foreach (string r in s.Refs)
                    {
                        string note;
                        string safe = Core.SafePath(r, out note);
                        if (note.Length > 0) Log(note);
                        if (safe != r) tempFiles.Add(safe);
                        string rspec = safe;
                        if (job.PromptOnlyRefs) rspec += ":prompt";
                        if (job.RefScale.Length > 0) rspec += ":" + job.RefScale;
                        refs.Add(rspec);
                    }
                    if (refs.Count > 0) body["refs"] = refs.ToArray();
                    if (job.PixFmt.Length > 0) body["pix_fmt"] = job.PixFmt;

                    // 首帧：自己指定的，或者接上一镜的最后一帧
                    string firstFrame = s.FirstFrame;
                    if (firstFrame.Length == 0 && s.Chain && i > 0 && prevPart.Length > 0)
                    {
                        string chainPng = Path.Combine(AppInfo.PartsDir, "chain_" + (i + 1) + "_" + DateTime.Now.ToString("HHmmss") + ".png");
                        if (Core.LastFrame(ffmpeg, prevPart, chainPng))
                        {
                            firstFrame = chainPng;
                            tempFiles.Add(chainPng);
                            Log("接上一镜：已抽出上一镜最后一帧当首帧");
                        }
                        else Log("注意：抽上一镜最后一帧失败，这一镜按无首帧生成");
                    }
                    if (firstFrame.Length > 0)
                    {
                        string note;
                        string safe = Core.SafePath(firstFrame, out note);
                        if (note.Length > 0) Log(note);
                        if (safe != firstFrame && !tempFiles.Contains(safe)) tempFiles.Add(safe);
                        body["first_frame"] = safe;
                    }

                    // RefMod
                    if (!string.IsNullOrEmpty(s.RefMod))
                        body["options"] = new string[] { "refmod=" + s.RefMod + ":" + s.RefModStrength.ToString("0.00") };

                    string part = Path.Combine(AppInfo.PartsDir,
                        "shot" + (i + 1).ToString("00") + "_" + t0.ToString("HHmmss") + ".mp4");
                    RenderVideoShot(body, part, i, n);
                    parts.Add(part);
                    prevPart = part;
                    Log("镜头 " + (i + 1) + " 完成：" + (new FileInfo(part).Length / 1024) + " KB");
                }

                if (parts.Count == 0) { Finish(false, "没有生成任何片段"); return; }
                SetStatus("拼接 " + parts.Count + " 段…");
                string outPath = Core.UniquePath(job.OutputPath);
                string clog;
                if (!Core.ConcatMp4(ffmpeg, parts, outPath, out clog))
                {
                    Log("拼接失败：" + (clog.Length > 800 ? clog.Substring(0, 800) : clog));
                    Finish(false, "拼接失败（片段还在 data\\parts）");
                    return;
                }
                double sec = (DateTime.Now - t0).TotalSeconds;
                Log("拼接完成：" + outPath + "（" + (new FileInfo(outPath).Length / 1024) + " KB）");
                Log("分镜总耗时 " + sec.ToString("0.0") + " 秒");
                try { Process.Start("explorer.exe", "/select,\"" + outPath + "\""); } catch { }
                Finish(true, "完成 → " + outPath);
            }
            catch (OperationCanceledException) { Finish(false, "已取消"); }
            catch (Exception ex)
            {
                string tail = serve.TailLog(10);
                if (tail.Length > 0) Log("—— tela 日志尾部 ——" + Environment.NewLine + tail);
                Finish(false, "分镜失败：" + ex.Message);
            }
            finally
            {
                foreach (string t in tempFiles) { try { if (File.Exists(t)) File.Delete(t); } catch { } }
            }
        }

        /// <summary>提交一个视频任务并轮询到完成，把 mp4 存到 outPath。进度按整部片算。</summary>
        void RenderVideoShot(Dictionary<string, object> body, string outPath, int index, int total)
        {
            string baseUrl = "http://127.0.0.1:" + serve.Port;
            string json = Core.ToJson(body);
            if (serve.SupportsV1)
            {
                Dictionary<string, object> started = Core.ParseJson(Core.HttpPostJson(baseUrl + "/v1/videos", json, 120));
                if (started == null) throw new Exception("tela 返回无法解析（镜头 " + (index + 1) + "）");
                string id = Core.GetStr(started, "id");
                if (id.Length == 0) throw new Exception("tela 没给任务 id（镜头 " + (index + 1) + "）");

                DateTime t0 = DateTime.Now;
                int lastPct = -1;
                int failStreak = 0;
                int shotFrames = 0, shotSteps = 1;
                try { shotFrames = Convert.ToInt32(body.ContainsKey("frames") ? body["frames"] : 22); } catch { }
                try { shotSteps = Convert.ToInt32(body.ContainsKey("steps") ? body["steps"] : 5); } catch { }
                int maxSec = (int)Math.Min(86400, Math.Max(1800, shotFrames * (double)Math.Max(1, shotSteps) * 1.5));
                while (true)
                {
                    if (cancelRequested)
                    {
                        try { Core.HttpDelete(baseUrl + "/v1/videos/" + id, 10); } catch { }
                        try { serve.Stop(); } catch { }
                        throw new OperationCanceledException();
                    }
                    Thread.Sleep(600);
                    Dictionary<string, object> st;
                    try { st = Core.ParseJson(Core.HttpGet(baseUrl + "/v1/videos/" + id, 20)); failStreak = 0; }
                    catch
                    {
                        failStreak++;
                        if (!serve.IsRunning && failStreak >= 3)
                            throw new Exception("镜头 " + (index + 1) + "：tela serve 已经退出了（崩溃或被关闭）");
                        if (failStreak >= 30)
                            throw new Exception("镜头 " + (index + 1) + "：连不上 tela serve（连续 " + failStreak + " 次轮询失败）");
                        continue;
                    }
                    if (st == null) continue;
                    string status = Core.GetStr(st, "status");
                    int pct = (int)Core.GetLong(st, "progress");
                    string err = Core.ErrorText(st);
                    int overall = (index * 100 + pct) / Math.Max(1, total);
                    if (pct != lastPct) { lastPct = pct; SetBar(overall); }
                    SetStatusQuiet("镜头 " + (index + 1) + "/" + total + "　" + pct + "%　整部 "
                        + overall + "%　已用 " + ((int)(DateTime.Now - t0).TotalSeconds) + " 秒");
                    if (status == "completed") break;
                    if (status == "failed" || err.Length > 0)
                        throw new Exception("镜头 " + (index + 1) + " 失败：" + (err.Length > 0 ? err : "没给原因"));
                    if ((DateTime.Now - t0).TotalSeconds > maxSec)
                        throw new Exception("镜头 " + (index + 1) + " 等了 " + (maxSec / 60) + " 分钟没跑完，已放弃等待");
                }
                byte[] data = Core.HttpGetBytes(baseUrl + "/v1/videos/" + id + "/content", 300);
                if (data == null || data.Length < 1024) throw new Exception("镜头 " + (index + 1) + " 拿到的视频不对");
                Directory.CreateDirectory(Path.GetDirectoryName(outPath));
                File.WriteAllBytes(outPath, data);
                try { Core.HttpDelete(baseUrl + "/v1/videos/" + id, 15); } catch { }
            }
            else
            {
                // 老内核：走 /render，tela 自己写文件
                Dictionary<string, object> b = new Dictionary<string, object>(body);
                b["out"] = outPath;
                string resp = Core.HttpPostJson(baseUrl + "/render", Core.ToJson(b), 1800);
                Dictionary<string, object> r = Core.ParseJson(resp);
                if (r == null) throw new Exception("tela 返回无法解析（镜头 " + (index + 1) + "）");
                string op = Core.GetStr(r, "out", outPath);
                if (op != outPath && File.Exists(op)) File.Copy(op, outPath, true);
            }
            SetBar((index + 1) * 100 / Math.Max(1, total));
        }

        void OpenRefModDialog()
        {
            // 正在生成时不能停 serve：下面会停掉常驻 serve 腾显存，等于把当前任务砍了
            if (worker != null && worker.IsAlive)
            {
                MessageBox.Show(this, "正在生成，先等当前任务跑完再生成 RefMod。", "提示", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            // RefMod 是一次性命令行（tela refmod），和常驻的 tela serve 抢显存：
            // serve 跑着时占约 12 GB，引擎预检直接 out of memory（实测 1.0/15.9 GiB free）。
            // 先把 serve 停掉（下次出片会自动重启），再带上显存预算。
            if (serve.IsRunning)
            {
                Log("生成 RefMod 前先停掉常驻 tela serve（它占着约 12 GB 显存）；下次出片会自动重启。");
                serve.Stop();
                Thread.Sleep(600);
            }
            try
            {
                System.Diagnostics.Process[] others = System.Diagnostics.Process.GetProcessesByName("tela");
                if (others.Length > 0)
                    Log("提醒：系统里还有 " + others.Length + " 个 tela.exe 在占显存，RefMod 可能还是显存不够。");
            }
            catch { }

            string vram = numVram.Value > 0 ? ((int)numVram.Value) + "mb" : AutoVramBudget();
            if (vram == "auto") vram = "";
            using (RefModDialog d = new RefModDialog(txtTela.Text.Trim(), txtModels.Text.Trim(), vram))
            {
                d.ShowDialog(this);
                if (d.BuiltName.Length > 0)
                {
                    RefreshRefModLists();
                    SelectComboItem(cboRefMod, d.BuiltName);
                    Log("已选上 RefMod：" + d.BuiltName);
                }
            }
        }

        /// <summary>把 模型目录\refmods\*.safetensors 填进两个下拉框。</summary>
        void RefreshRefModLists()
        {
            string[] names = new string[0];
            try
            {
                string dir = Path.Combine(txtModels.Text.Trim(), "refmods");
                if (Directory.Exists(dir))
                {
                    string[] fs = Directory.GetFiles(dir, "*.safetensors");
                    names = new string[fs.Length];
                    for (int i = 0; i < fs.Length; i++) names[i] = Path.GetFileNameWithoutExtension(fs[i]);
                    Array.Sort(names);
                }
            }
            catch { }

            if (cboRefMod != null)
            {
                string keep = ComboValue(cboRefMod);
                cboRefMod.Items.Clear();
                cboRefMod.Items.Add("（不用 RefMod）");
                foreach (string n in names) cboRefMod.Items.Add(n);
                cboRefMod.SelectedIndex = 0;
                SelectComboItem(cboRefMod, keep);
            }
            if (cboShotRefMod != null)
            {
                string keep2 = ComboValue(cboShotRefMod);
                cboShotRefMod.Items.Clear();
                cboShotRefMod.Items.Add("（不用 RefMod）");
                foreach (string n in names) cboShotRefMod.Items.Add(n);
                cboShotRefMod.SelectedIndex = 0;
                SelectComboItem(cboShotRefMod, keep2);
            }
        }

        /// <summary>从 storyboard.json 读镜头（格式和 tela 的 --shots 一致）。</summary>
        void LoadShotsFromFile(string path)
        {
            try
            {
                if (string.IsNullOrEmpty(path) || !File.Exists(path))
                {
                    Log("分镜文件不存在：" + path);
                    return;
                }
                string txt = File.ReadAllText(path, Encoding.UTF8).Trim();
                object parsed = Core.ParseJsonArray(txt);
                // 顶层的 object[] 和嵌在 {"shots":[...]} 里的 ArrayList 都要认（以前只认 object[]）
                List<object> arr = Core.ToObjectList(parsed);
                if (arr.Count == 0)
                {
                    // 也可能包了一层 {"shots":[...]}
                    Dictionary<string, object> o = Core.ParseJson(txt);
                    if (o != null && o.ContainsKey("shots")) arr = Core.ToObjectList(o["shots"]);
                }
                if (arr.Count == 0) { Log("分镜文件里没有镜头数组"); return; }

                shots.Clear();
                foreach (object item in arr)
                {
                    Dictionary<string, object> o = item as Dictionary<string, object>;
                    if (o == null) continue;
                    Shot s = new Shot();
                    s.Prompt = Core.GetStr(o, "prompt");
                    int fr = (int)Core.GetLong(o, "frames");
                    if (fr <= 0)
                    {
                        double sec = 0;
                        if (o.ContainsKey("seconds")) double.TryParse(Core.GetStr(o, "seconds"), out sec);
                        fr = Core.SnapFrames((int)Math.Round((sec > 0 ? sec : 2.0) * 24));
                    }
                    s.Frames = Core.SnapFrames(fr);
                    s.FirstFrame = Core.GetStr(o, "first_frame");
                    s.RefMod = Core.GetStr(o, "refmod");
                    s.Chain = !o.ContainsKey("chain") || Core.GetStr(o, "chain") != "False";
                    if (o.ContainsKey("ref"))
                    {
                        List<object> rs = Core.ToObjectList(o["ref"]);
                        if (rs.Count > 0) foreach (object r in rs) s.Refs.Add(Convert.ToString(r));
                        else { string one = Core.GetStr(o, "ref"); if (one.Length > 0) s.Refs.Add(one); }
                    }
                    shots.Add(s);
                }
                RefreshShotList();
                Log("已载入分镜：" + shots.Count + " 个镜头（" + path + "）");
            }
            catch (Exception ex) { Log("读分镜文件失败：" + ex.Message); }
        }

        /// <summary>
        /// 开跑前的资源预检（一次性，不拦死也不在中途杀）：
        /// 内存/显存太紧就说清楚，让用户决定继续还是先去腾地方。
        /// </summary>
        bool ResourcePreflight()
        {
            long availMb = Core.AvailPhysMB();
            long freeVram, totalVram;
            Core.GpuMemory(out freeVram, out totalVram);

            List<string> warn = new List<string>();
            if (availMb > 0 && availMb < 4096)
                warn.Add("可用内存只有 " + (availMb / 1024.0).ToString("0.0") + " GB（建议留 4 GB 以上），跑长视频可能卡顿");
            if (freeVram > 0 && freeVram < 2048)
                warn.Add("显存空闲只有 " + freeVram + " MB" +
                         (totalVram > 0 ? "（共 " + (totalVram / 1024.0).ToString("0.0") + " GB）" : "") +
                         "，可能爆显存；如果是别的 tela 还在跑，先点「释放显存」");

            if (warn.Count == 0) return true;
            foreach (string w in warn) Log("资源提醒：" + w);
            if (AutoRun) return true;   // 无人值守不弹窗

            string msg = string.Join("\r\n\r\n", warn.ToArray())
                + "\r\n\r\n现在的设置：显存预算 " + AutoVramBudget()
                + "，内存上限 " + Core.AutoRamLimitMb() + " MB（都会按上限自限，不硬吃资源）。\r\n\r\n要现在开跑吗？";
            // 只有明确点「是」才跑；点「否」= 先去腾地方
            return MessageBox.Show(this, msg, "资源预检", MessageBoxButtons.YesNo, MessageBoxIcon.Warning)
                == DialogResult.Yes;
        }

        void Finish(bool ok, string msg)
        {
            try
            {
                if (InvokeRequired) { BeginInvoke((Action)delegate { Finish(ok, msg); }); return; }
                btnStart.Enabled = true;
                btnCancel.Enabled = false;
                RefreshAdvancedInfo();   // 放大按钮按引擎能力重新置灰/启用，别一律打开
                bar.MarqueeAnimationSpeed = 0;
                lblStatus.Text = msg;
                lblStatus.ForeColor = ok ? Color.FromArgb(20, 110, 60) : Color.FromArgb(180, 40, 40);
                Log(msg);
                // 留档：失败时把整段日志写下来，方便用户直接发给我（界面上滚没了也能查）
                try
                {
                    File.WriteAllText(Path.Combine(AppInfo.DataDir, ok ? "last-run.log" : "last-error.log"),
                        "[" + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "] " + msg + Environment.NewLine
                        + new string('-', 40) + Environment.NewLine + runLogBuf.ToString(),
                        new UTF8Encoding(false));
                }
                catch { }
                if (ok && !AutoRun) ShowAdCard();   // 成功跑完恢复名片；失败保留诊断日志
                if (AutoRun)
                {
                    System.Windows.Forms.Timer q = new System.Windows.Forms.Timer();
                    q.Interval = 1200;
                    q.Tick += delegate
                    {
                        q.Stop();
                        try { serve.Stop(); } catch { }
                        Close();
                    };
                    q.Start();
                }
            }
            catch { }
        }

        void SetStatus(string s)
        {
            try
            {
                if (InvokeRequired) { BeginInvoke((Action)delegate { SetStatus(s); }); return; }
                lblStatus.Text = s;
                Log(s);
            }
            catch { }
        }

        /// <summary>只更新状态栏、不写日志（进度这种高频刷新用它）。</summary>
        void SetStatusQuiet(string s)
        {
            try
            {
                if (InvokeRequired) { BeginInvoke((Action)delegate { SetStatusQuiet(s); }); return; }
                lblStatus.Text = s;
            }
            catch { }
        }

        // ---------------- 拉伸 ----------------

        enum StretchMode { W, MoveX }

        class StretchInfo { public Control c; public int w, x; public StretchMode m; }
        readonly List<StretchInfo> stretches = new List<StretchInfo>();

        void AddStretch(Control c, StretchMode m)
        {
            stretches.Add(new StretchInfo { c = c, w = c.Width, x = c.Left, m = m });
        }

        // 尺寸变化统一由 StudioLayout.cs 的 ApplyLayout 处理（Resize 事件里有 30ms 去抖）
    }
}
