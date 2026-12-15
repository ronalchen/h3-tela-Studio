# 大圣Ai · tela-Studio

把 [sfumato-ai/tela](https://github.com/sfumato-ai/tela)（MiniMax-H3 的 C++20/CUDA 裸机推理引擎）封装成 Windows 桌面工具。
不用敲命令，在窗口里填提示词、丢参考图，点一下就出带声音的视频。

![主界面](screenshots/main.png)

![日志框里的品牌名片](screenshots/adcard.png)

## 版本与引擎适配

| tela-Studio | 需要的 tela 引擎 | CUDA / 驱动 | 说明 |
|---|---|---|---|
| **0.7.3（当前，本仓库分支）** | **tela ≥ 0.5.20** | 同 0.7.1 | **修掉「Plato Key 被莫名禁用/清空」**：引擎能力探测改成三态（支持 / 明确不支持 / 没探出来），探测失败不再当"不支持"，不再缓存空结果 |
| **0.7.2（本仓库分支）** | **tela ≥ 0.5.20** | 同 0.7.1 | **修掉「设置保存不住」**：模型目录、tela 路径、高级选项（文本编码器 / Plato Key / 显存上限等）改动后自动落盘，重启还在 |
| 0.7.1（上游） | tela ≥ 0.5.20 | **cu128：CUDA 12.8+/R570+**；**cu134：CUDA 13.0+/R580+** | 修复新驱动 `nvidia-smi` 的 cu128/cu134 选包问题；已有引擎时先确认再下载覆盖 |
| 0.7.0 | tela ≥ 0.5.20 | 同上 | 模型网盘/一键下载、Plato Key 管理、放大/ControlNet 修复、图像与 Viggle 保持原始比例、全代码审查与低级问题修复 |
| 0.6.0 | tela ≥ 0.5.20 | 同上 | 界面重做（1920×1080 可缩放）、0.5.20 全功能、ControlNet-Union v2、RelayVSR / SeedVR2、Plato Key |
| 0.5.x | tela 0.5.0 ~ 0.5.20 | 同上 | 界面迭代、左侧导航、右侧 UP 推荐、深色主题 |
| 0.4.x | tela 0.4.24+ | cu128 | 只有基础生成 |

界面标题下方、左侧导航底部、环境检测三处都会显示**当前引擎实际版本 + cu 分支 + 适配口径**（`适配 tela ≥ 0.5.20 · cu128（CUDA 12.8+/R570+）或 cu134（CUDA 13.0+/R580+）`），对不上时按上表换包即可。

**0.7.3 这一版做了什么（本仓库分支的改动）**

修一个 0.7.2 之后暴露出来的问题：**加了设置持久化之后，程序一启动就把「Plato Key」下拉框置灰并清空**，8B 编码器配对就没法用了。

根因不是持久化本身，是**引擎能力探测**：

- 探测方式是跑一次 `tela render --help`，看输出里有没有 `--plato-key`。
- 引擎首次启动要拉起 CUDA 运行时，冷启动可能要十几秒；旧代码等 8 秒就放弃。
- 更要命的是，**探测失败的结果会被缓存下来**——于是整个进程都判定"这个引擎不支持 Plato Key"，
  把用户已经配好的 key 直接禁掉、清空。手动配置时探测是热的（引擎已经跑过），所以看不出问题；
  改成启动自动回填后，冷启动那一次失败就把配置清掉了。
- 探测还有一个隐患：只读 stdout 不读 stderr，子进程把 stderr 管道写满就会自己卡死，连带 stdout 等不到 EOF，界面直接冻住。

这一版改成：

- **三态判断**：`1 = 支持 / 0 = 明确不支持 / -1 = 没探出来`。**"没探出来"不再当成"不支持"**——
  探测失败时保持用户已有的选择，一个字都不动。
- **失败不再缓存**：探测失败下次还能再探；成功的结果照旧缓存。
- **探测不再卡界面**：启动时后台线程预热，别的线程正在探就直接返回"未知"，界面线程不排队干等；
  stdout / stderr 同时排空，避免管道死锁。
- **延迟补回**：启动 4 秒后如果探测有结果、而下拉还停在占位项，就按保存的配置补回去。
- **版本兜底**：探不出来但引擎版本 ≥ 0.5.20（`--plato-key` 从这一版起就有）时，按"支持"处理。
- **引擎信息行加了诊断**：高级选项页顶部会显示「Plato Key：支持 / 不支持 / 未检测」。
- 回填失败会写进日志，不再悄悄丢配置。
- 内置自检新增 7 项引擎能力探测与版本比较用例（`tela-Studio.exe --selftest`，共 192 项）。

**0.7.2 这一版做了什么（本仓库分支的改动）**

上游 v0.7.1 及以前，**程序里根本没有"把界面写回磁盘"的代码**：所有控件都是构建时直接赋默认值，从来没读过任何配置文件。所以「高级选项」里配好的文本编码器、Plato Key、GPU 占用上限，退出再开全部回到默认；模型目录和 tela 路径也要重选一遍。

这一版补上了设置层：

- **新增 `data\studio-settings.json`**：模型目录、tela 路径、高级选项全部 13 项、常用生成参数（采样器 / 质量档 / 步数 / CFG / CRF / 时长 / 分辨率 / 显存与内存预算 / 参考缓存 / 多 LoRA 等）都记在这里。
- **自动保存**：界面一变，1 秒内落盘；退出时再强制存一次。不用再找"保存"按钮。
- **原子写入**：先写 `.tmp` 再替换，程序被强杀也不会把老配置写坏。
- **高级页新增状态行**：显示"设置已自动保存 HH:mm:ss"和文件路径；另有「立即保存」和「恢复默认」（只复位高级选项，不动模型目录和引擎路径）。
- **区分"用户主动改的"和"程序重置的"**：换模型目录或换引擎导致下拉被重置时，不会顺手把用户存的编码器 / key 抹掉；只有用户自己把下拉改回「默认 32B」「不用」才会真的清空。
- **容错**：设置文件损坏、只写了一半、指向的模型文件被删，都会退回默认值，程序照常启动。
- 内置自检新增 7 项设置读写往返用例（`tela-Studio.exe --selftest`）。

**0.7.1 这一版做了什么**

- 修复下载器选包：新驱动 `nvidia-smi` 输出 `CUDA UMD Version: 13.4`（旧版只认 `CUDA Version:`），以前会误选 cu128（约 600 MB），现在正确识别并选 cu134（约 476 MB）；老格式输出和读不到版本时的回退逻辑也保留。
- 安装目录里已经有 tela 引擎时，点「① 下载 tela 程序」会先提示已有版本和 cu 分支，确认后才重新下载覆盖。
- README 补充 `.part` 临时文件说明：下载中断留下的是未完成文件，不能直接解压；再点 ① 会续传。
- 内置自检 178 项全过。

**0.7.0 这一版做了什么**

- **模型下载**：下载页最上面新增黄色按钮「**网盘下载全部模型（夸克网盘，复制链接）**」；新增 ⑤ RelayVSR x2、⑥ SeedVR2 3B、⑦ H3 INT8 基底一键下载；② 基础模型改为 3 个 INT4 + 2D 图片 VAE；下载默认目录跟随主界面当前模型目录；断线续传改用 `.part` + 长度校验，修掉 416 卡死和取消后误报完成。
- **图像编辑 / Viggle**：AI 生图·图像编辑新增「保持参考图宽高比（总像素不变，对齐 32）」；Viggle 新增「保持源视频宽高比」（读取旋转元数据，手机竖拍不会变横屏）。百万像素默认值：生视频 **1 MP**、生图 **16 MP**，两套各自记住。
- **放大页**：修正 `render` 缺 `--models`、预设名错误、缺 Flash VAE 预检；运行前先停掉常驻 `tela serve`，避免显存 OOM。
- **ControlNet**：HTTP `options` 只认 `model_patches` 里的裸文件名（自动硬链接/复制进去）；ControlNet 需要 INT8/BF16 DiT，INT4 权重开跑前直接拦截并说明。
- **Plato Key**：高级选项 →「Plato Key → 管理…」可以导入/删除/查看维度，自动配对小编码器；检查 key 的 schema、维度、vision 张量，以及编码器 `embed_tokens` 是否为浮点、是否带视觉塔，开跑前先拦。
- **全代码审查与修复**：修掉多行文本框文字被自绘滚动条遮挡、多个后台线程跨线程读控件、换引擎后版本缓存不刷新、Viggle 编辑权重缺失时拿错模型、下载/RefMod 窗口关闭后后台继续跑、环境检测把其它 VAE 误当视频 VAE 等；内置自检扩展到 **175 项**。

**0.6.0 这一版做了什么**

- 引擎适配到 **tela 0.5.20（abi v5）**；cu134 包体积更小、`L2::cache_hint` 更快，程序按 `nvidia-smi` 自动选包。
- 修掉 0.5.20 的接口变化：`--gpu-limit` / `--vram-budget` 改为 serve 启动参数（HTTP 传会被 400 拒），Viggle 必须有参考图，`--pins` 按「每张参考图一个帧号」校验。
- 界面：左侧导航 + 中间工作区 + 右侧 UP 推荐，默认 1920×1080，可拖四边四角缩放；深色渐变、无白边、绿色自绘滚动条。
- 新增：分镜 Storyboard、ControlNet-Union v2、RelayVSR / SeedVR2 放大、RefMod、DWD 适配器、长视频窗口化、步进缓存、Plato Key 小编码器。

## 为什么用 tela（和 ncnn 版比）

| | h3-ncnn-Studio（ncnn 后端） | **tela-Studio（tela 后端）** |
|---|---|---|
| 权重 | 191.9 GB（BF16） | **11 GB（INT4，三个模式各一）** |
| 加载时间 | 90~125 秒 | **6~7 秒** |
| 显存 | 12~16 GB | **6 GB 起**（16 GB 卡全量常驻） |
| 文本编码 | 每次重算 | **常驻服务 + KV 前缀缓存，第二次 0 秒** |
| 推理 | Vulkan（ncnn） | CUDA/PTX 自研 kernel |

实测（RTX 5070 Ti，48 GB 内存）：

| 场景 | 耗时 |
|---|---|
| 832×480 / 48 帧 / 5 步，**首次**（含 16.9 秒文本编码） | 28 秒 |
| 同上，**第二次**（KV 缓存命中，编码 0.0 秒） | **10 秒** |
| 736×1312 / 73 帧 / 5 步 | 79 秒 |

**本工具的核心设计就是围绕这个缓存做的**：界面常驻一个 `tela serve`，同一提示词第二次生成从 28 秒压到 10 秒。

## 快速开始

1. **下载 tela**：从 [tela Releases](https://github.com/sfumato-ai/tela/releases) 拿最新版。
   **cu128 用 `tela-windows-x86_64-cu128.zip`，cu134 用 `tela-windows-x86_64-cu134.zip`**（工具里的「下载…」会自动按你的驱动选），解压到任意英文目录（例如 `E:\h3-tela\tela`）。
2. **准备模型**：推荐直接用夸克网盘下整套模型：

   **模型网盘下载链接**：<https://pan.quark.cn/s/1250cdf308df>

   （下载页最上面也有黄色按钮「网盘下载全部模型」，点一下会把链接复制到剪贴板；用夸克网盘网页版或 App 打开即可。）

   模型文件夹结构（以 `E:\h3-tela\models` 为例；标「未下」的是作者本机当时还没装的可选项，按需补）：

```
E:\h3-tela\models\
├─ diffusion_models\
│   ├─ minimax-h3-ref2va-int4.safetensors                             11.77 GB  Ref2VA（多模态参考 / 分镜）
│   ├─ minimax-h3-fl2va-int4.safetensors                              11.78 GB  FL2VA（首尾帧）
│   ├─ minimax-h3-image-int4.safetensors                              11.79 GB  静帧（AI 生图 / 局部重绘）
│   ├─ viggle_remake_swap_pruned_int8_convrot.safetensors             20.97 GB  Viggle 替换
│   ├─ viggle_remake_edit_pruned_int8_convrot.safetensors             （未下）  Viggle 编辑
│   ├─ minimax_h3_ref2va_pruned_int8_convrot.safetensors              20.97 GB  ControlNet 用 INT8 基底（Ref2VA）
│   ├─ minimax_h3_fl2va_pruned_int8_convrot.safetensors               （未下）  ControlNet 用 INT8 基底（FL2VA）
│   ├─ relayvsr_x2_lightx2v_int8_convrot.safetensors                   5.16 GB  放大 RelayVSR 2× DiT
│   └─ seedvr2_3b_int8_convrot.safetensors                            （未下）  放大 SeedVR2 3B DiT
├─ text_encoders\
│   ├─ qwen3vl_32b_minimax_h3_int8_convrot.safetensors                27.14 GB  默认 32B 文本编码器
│   ├─ qwen3vl_32b_heretic_minimax_h3_nvfp4.safetensors               15.68 GB  备选 32B（nvfp4，可选）
│   ├─ qwen3vl_8b_int8_convrot.safetensors                             9.35 GB  小编码器 8B（省内存，可选，配 Plato Key）
│   ├─ qwen3vl_8b_nvfp4_heretic.safetensors                            6.31 GB  小编码器 8B（nvfp4，可选）
│   └─ qwen3vl_4b_int8_convrot.safetensors                             4.86 GB  小编码器 4B（省内存，可选，配 Plato Key）
├─ vae\
│   ├─ minimax_h3_video_vae_fp16.safetensors                           5.21 GB  视频 VAE（编码）
│   ├─ minimax_h3_video_vae_int8_convrot.safetensors                   3.17 GB  视频 VAE（解码，int8）
│   ├─ minimax_h3_audio_vae_fp32.safetensors                           0.61 GB  音频 VAE（出声）
│   ├─ minimax_h3_image_vae_fp16.safetensors                           1.17 GB  2D 图片 VAE（静帧）
│   ├─ relayvsr_flash_vae_x2_fp32.safetensors                          0.13 GB  放大 RelayVSR x2 专用 VAE
│   └─ ema_vae_fp16.safetensors                                       （未下）  放大 SeedVR2 专用 VAE
├─ loras\                                                                       可选，页面里自己选挂哪个
│   ├─ minimax_h3_taomate_3step_lora_avg_rank_19_bf16.safetensors      0.18 GB  加速 3 步
│   ├─ minimax_h3_ref2v_turbo_8step_v1.1_768p_comfyui_bf16.safetensors 1.96 GB  加速 8 步
│   ├─ pika_h3_flex_ref2va_v1_bf16.safetensors                         1.96 GB  Ref2VA LoRA
│   ├─ KOOK-Minimax-H3-image-尘星.safetensors                          0.31 GB  生图 LoRA
│   ├─ pi_h3_1_5_2step_dwd_adapter_int8_convrot.safetensors            2.19 GB  DWD 适配器（2 步）
│   └─ pi_h3_1_5_4step_dwd_adapter_int8_convrot.safetensors            2.19 GB  DWD 适配器（4 步）
├─ model_patches\
│   └─ minimax_h3_fun_controlnet_union_pruned_int8_convrot.safetensors 2.30 GB  ControlNet-Union（需 INT8/BF16 DiT）
├─ refmods\                                                                     工具生成，非下载
│   ├─ char_12062116.safetensors                                       0.73 MB
│   ├─ char_12070930.safetensors                                       0.72 MB
│   ├─ char_12141718.safetensors                                       0.73 MB
│   └─ test_char.safetensors                                           0.18 MB
└─ plato_keys\                                                                  省内存用（目前空，管理页自动建）
```

   **至少要有**（纯出片起步，约 73 GB）：`diffusion_models` 里的 3 个 INT4、`text_encoders\qwen3vl_32b_minimax_h3_int8_convrot.safetensors`、视频编码/解码 VAE、音频 VAE、2D 图片 VAE。
   其它都是按功能加：Viggle、ControlNet、放大、Plato Key、LoRA。
   下载页 ② 只打包 3 个 INT4 + 2D 图片 VAE（约 36 GB），文本编码器和视频 VAE 可以用下载页或复用 ComfyUI。
   注意：上面的 4B/8B `qwen3vl_*_int8_convrot.safetensors` 是 ComfyUI 量化格式，tela 只收官方 BF16 / W4A8 / NVFP4 编码器（见下面 Plato Key 一节）。

   **如果你已经装了 ComfyUI，可以把这两个目录用目录联接（junction）指过去，省 30 GB 下载**：

```bat
mklink /J "E:\h3-tela\models\text_encoders" "E:\ComfyUI\...\models\text_encoders"
mklink /J "E:\h3-tela\models\vae" "E:\ComfyUI\...\models\vae"
```

3. **运行 `tela-Studio.exe`**，顶部「tela 程序」选到 `tela.exe`，参数区「模型目录」选到 `models`。
   程序启动时会按「目录里有没有真实权重」自动挑真正的模型目录，不会被下了一半的空壳目录顶掉。
4. 填提示词、丢参考图，点「开始生成」。

## 功能页

| 页签 | 做什么 | 关键说明 |
|---|---|---|
| 多模态参考 Ref2VA | 文生视频 / 图+视频+音频混合参考 | 最多 **9 张参考图** + **16 段参考视频** + **16 段参考音频**；不选参考就是 T2VA |
| 首尾帧 FL2VA | 首帧（必填）+ 尾帧（可空） | 可按首帧宽高比出片 |
| AI 生图 | 文生图 / 图像编辑 | 文生图默认 16 MP；图像编辑最多 4 张参考图，可勾「保持参考图宽高比」 |
| 视频改写 Viggle | 角色互换 / 视频剪辑 | 需要 `viggle_remake_swap_*` / `viggle_remake_edit_*` 权重；至少 1 张参考图；可保持源视频宽高比 |
| 放大 Upscale | RelayVSR 2×/4×、SeedVR2 3B/7B | 独立跑 `tela render --upscaler`；需要 DiT + 专用 VAE，缺哪个直接说 |
| 控制 ControlNet | 给 Ref2VA / FL2VA / 生图加姿态、深度、边缘控制 | ControlNet-Union v2；必须配 INT8/BF16 基底 DiT，INT4 不行 |
| 分镜 Storyboard | 多镜头按顺序生成后拼成一个 mp4 | 每镜独立提示词/时长/首帧/参考图/RefMod，可「接上一镜」 |
| 高级选项 | 文本编码器、Plato Key、GPU 占用上限、省内存/提速参数 | 默认值等价于不改引擎行为 |

切换模式时工具会**自动重启对应的 tela serve**（一个 serve 只服务一个 checkpoint）。

**参数会跟着模式变**：AI 生图页没有「时长」参数（静帧没有帧数概念），
Ref2VA / FL2VA / Viggle 各有自己的宽高比复选框。

### 一键下载

底部「下载…」按钮：

- **网盘下载全部模型**（最上面黄色按钮）：复制夸克链接 <https://pan.quark.cn/s/1250cdf308df>，提示用夸克网盘打开
- **① 下载 tela 程序**（cu128 约 600 MB / cu134 约 476 MB）：从 GitHub 下 `tela-windows-x86_64-cu128.zip` 或 `tela-windows-x86_64-cu134.zip`，解压到安装目录\tela
  - 地址是 `/releases/latest/download/…`，**每次点都是官方的最新正式版**（预发布版不算）
  - 安装目录里已经有 tela 引擎时会先提示已有版本，确认后才重新下载覆盖
  - 下完会打一行版本，例如 `完成：…\tela\bin\tela.exe　（sfumato tela 0.5.20 (abi v5)）`
  - 下载时先写 `文件名.zip.part`，下完并校验长度后才改成 `.zip` 并自动解压；`.part` 是未下完的临时文件，不能直接解压，中断后再点 ① 会接着续传
- **② 下载模型**（约 36 GB）：三个 INT4 checkpoint + 2D Image VAE，自动断点续传
- **③ 下载扩展模型**（约 50 GB）：Viggle 角色互换/视频剪辑 + pi-H3 DWD 适配器 + ControlNet-Union
- **④ 只下 ControlNet-Union**（6.3 GB）
- **⑤ 下载放大模型 RelayVSR x2**（DiT + Flash VAE，约 4.9 GB）
- **⑥ 下载放大模型 SeedVR2 3B**（DiT + EMA VAE，约 3.7 GB）
- **⑦ 下载 H3 INT8 基底**（FL2VA + Ref2VA，各约 19.5 GB；ControlNet 必需）

下载统一走 hf-mirror、先写 `.part` 校验长度后再改名；支持断线续传（服务器返回 200 时自动从头写），取消会保留 `.part` 下次接着下。

### 放大（Upscale）

放大是独立命令，不经过常驻 serve；点「开始放大」前工具会先停掉 serve 腾出显存。

- **RelayVSR x2**：`models\diffusion_models\relayvsr_x2_lightx2v_int8_convrot.safetensors` + `models\vae\relayvsr_flash_vae_x2_fp32.safetensors`
- **SeedVR2 3B**：`seedvr2_3b_int8_convrot.safetensors` + `ema_vae_fp16.safetensors`（对应下载页 ⑥）
- 4× 和 SeedVR2 7B 预设已支持，但需自己准备对应权重

实际发出的命令形态：

```bat
tela render -i "输入.mp4" --upscaler "relayvsr-x2:detail=1.0:interval=15" --models "E:\h3-tela\models" -o "输出.mp4" --vram-budget 12gb
```

### ControlNet

- 控制页选模型（`models\model_patches` 或 ComfyUI 的 `controlnet` 目录），再选控制图/视频（姿态、深度、Canny 等），填强度/起止，回 Ref2VA / FL2VA / 生图页生成。
- **必须用 INT8 / BF16 的 DiT 基底**（例如 `minimax_h3_ref2va_pruned_int8_convrot.safetensors`）；INT4 权重会报 `--controlnet needs --quant dit=int8 or dit=bf16`，工具开跑前就拦住。
- 0.5.20 的 HTTP `options` 只认 `model_patches` 里的裸文件名，外部路径会自动硬链接/复制进去。
- ControlNet 不能和长视频窗口化、步进缓存、DnA 参考缓存同时用。

### 环境检测（换电脑第一件事）

底部「环境检测」按钮会把整条链路查一遍，**18 项**逐条给结论：

```
[正常] tela 程序：E:\h3-tela\tela\bin\tela.exe
[正常] tela 运行文件：tela.dll（旧版 h3.dll）/ cudart / cublasLt 齐全
[正常] tela 自检：doctor 正常（abi v5）
[正常] tela 版本：0.5.20（/v1 接口：真进度条、参考缓存可用）
[正常] 显卡 / 驱动：RTX 5070 Ti（sm_120）　驱动 CUDA 13.4　运行时 CUDA 13.4
[正常] CUDA 运行时：tela 包自带 13.4，不用装 CUDA Toolkit
[正常] 显存：共 15 GB，当前空闲 14 GB
[正常] VC++ 运行库：vcruntime140 / msvcp140 已装
[正常] ffmpeg：tools\ffmpeg\bin\ffmpeg.exe
[正常] 内存：共 47 GB
[正常] 模型：主权重：找到 3 个 checkpoint
[正常] 模型：文本编码器 / 视频 VAE / 音频 VAE / 2D 图片 VAE
[正常] 磁盘空间：剩 381 GB
[正常] 输出目录：可写
[正常] 路径：纯英文路径
```

依据是 tela 官方的 `tela doctor --json`，再加上 tela 不会报告的项：VC++ 运行库、ffmpeg、磁盘空间、输出目录、中文路径。
checkpoint/文本编码器只统计 ≥16 MB 的文件，几 MB 的下载残包不会再被误报成已装好。

![环境检测](screenshots/env_dialog.png)

**缺什么点「一键安装缺失项」**：

| 缺的 | 怎么补 |
|---|---|
| ffmpeg | 自动下免安装版到 `tools\ffmpeg\bin`（GitHub / gyan 两个源，慢的那个自动跳过），并自动加到 `tela serve` 的 PATH |
| VC++ 运行库 | 自动下 vc_redist 静默装（**会弹一次 UAC，点「是」**） |
| tela 程序 / 模型 | 打开「下载…」窗口，你自己点对应按钮（大文件不会偷偷开始下） |
| 显卡驱动 | 打开 NVIDIA 驱动下载页（驱动没法静默装） |
| 中文路径 / 磁盘不足 / 老显卡 | 只能人工处理，界面直接把原因写出来 |

**几个故意这么做的设计**：

- tela 起不来时**不瞎猜**：程序会退回 WMI 查显卡型号和驱动版本，只报事实。
- 缺 **2D 图片 VAE** 会单独列一项：AI 生图缺它会掉回 3D 视频 VAE 并报 400。
- 点「开始生成」时会**预检**：缺关键项先弹窗列清楚，让你选「去装 / 照样跑 / 取消」，不静默失败也不硬拦。

命令行版：

```bat
tela-Studio.exe --env                 :: 打印 18 项检测报告，有缺失返回码 1
tela-Studio.exe --env-fix             :: 把能自动装的（ffmpeg/VC++）装掉，再复检
tela-Studio.exe --env --tela "E:\tela\bin\tela.exe" --models "E:\h3-tela\models"
tela-Studio.exe --plato-check --models "E:\h3-tela\models" --out "报告.txt"
tela-Studio.exe --dl-test             :: 测 HTTPS 下载通道
```

### 多模态参考怎么用

**不选任何参考 = 文生视频（T2VA）**：只写提示词直接开跑，工具就不会带 `refs`，tela 按文生视频处理。
下方的提示行会直接写「不选参考就是文生视频（T2VA）」。

Ref2VA 页有三列列表，拖文件进去会自动按扩展名分流：

| 列表 | 上限 | 提示词里怎么指代 |
|---|---|---|
| 参考图 | 9 张 | `<Picture 1>` … `<Picture 9>` |
| 参考视频 | 16 段 | `<Video 1>` … `<Video 16>`（自带音频轨会被一起用上） |
| 参考音频 | 16 段 | `<Audio 1>` … `<Audio 16>` |

参考视频就是「按这段视频的动作/镜头改」——给一张人物图 + 一段视频，
提示词写「把 `<Video 1>` 里的人换成 `<Picture 1>` 里的女子，保持动作和镜头」，
出来就是换脸换人但动作照搬。

**提示**：Ref2VA 用一句话提示词容易变成「原样复制视频」，官方建议写六段式
（subject_definitions / summary / retention_analysis / detailed_description /
overall_soundscape / non_diegetic_music）。

## 内核版本与接口

| 你装的 tela | 走哪个接口 | 你会看到 |
|---|---|---|
| **0.5.20 及以上**（建议） | `/v1/videos` + `/v1/images/*` | 真进度条、参考缓存、显存/GPU 上限（serve 级）、ControlNet-Union v2、RelayVSR、Plato Key |
| 0.4.24 ~ 0.5.19 | `/v1/videos` + `/v1/images/generations` | 真进度条（0→100%）、实时耗时、参考缓存可用 |
| 0.4.11 ~ 0.4.23 | 老的 `/render` | 跑马灯进度条（没有百分比），其余功能照旧 |

启动时读 `/health` 的 `version` 判断；`/v1` 一旦返回 404 会自动退回 `/render`。
头部会显示当前内核版本，例如「程序就绪　tela 0.5.20」。

> 0.5.20 起 `--gpu-limit` / `--vram-budget` 不能再走 HTTP（会 400），工具改用 `tela serve` 启动参数；改这两项会自动重启 serve。

### 真进度条

v0.4.24 起 tela 的 `/v1/videos` 是异步任务：提交后轮询 `/v1/videos/{id}` 拿 `progress`，
进度条是真的百分比，旁边显示已用时间。跑完从 `/v1/videos/{id}/content` 把 mp4 拿回来存到你指定的路径。

![生成中的真实进度](screenshots/v023_progress.png)

### 参考缓存（`--ref-cache`，DnA）

参数区「参考缓存」：`关闭` / `auto` / `dna` / `dna:0,3`。
同一批参考图连续出片时省掉重复的参考编码（第一次略慢，之后快）。需要 tela 0.4.24+。

### 顺带修掉的两个真 bug

1. **「显存预算」框以前填了没生效**——请求体里根本没这个字段，现在按版本正确下发。
2. **时长对不上**：tela 的视频帧数只认 `17k+5`（22/39/56/73/124/141…），
   以前按 24fps 硬算，填 1 秒实际出 1.63 秒。现在输入时自动对齐并显示真实时长（橙色字）。

## 创作者功能

### 局部重绘（第 5 个页签，v0.4.2 起暂时隐藏）

> 你反馈「局部重绘不好用」，所以这一页先从界面上拿掉了。代码和功能都还在，
> 只是页签不显示；想恢复的话把 `MainForm.InpaintTabVisible` 改回 `true` 重新编译即可。
> 下面是原来的说明，留着备查。

![局部重绘](screenshots/v030_inpaint.png)

1. 选**底图**（要改的那张图，拖进去也行）
2. 点「**框选生成…**」→ 在图上拖一个框 → 框里的白区就是要重绘的区域
   （也能反选、设边缘羽化；或者用「已有蒙版」直接给一张黑白图）
3. 填提示词（描述重绘后应该长什么样）+ 重绘强度（0.4 微调 / 0.6 常规 / 0.9 大改）
4. 想要人脸更清楚就勾「**人脸修复**」——它会把蒙版区域裁出来放大重绘再贴回
5. 勾「差分扩散」能让边缘更稳，但慢一点

**注意**：人脸修复也必须有蒙版（tela 的限制：`--facefix requires --mask`）。
尺寸不用选：出来就是底图尺寸（宽高各自向下对齐 32）。

### RefMod（Ref2VA 页）

RefMod 是官方的「角色调制」文件：把几张参考图固化成一个小文件，
之后每次生成都带上它，比每次重编码参考图稳，还能和局部重绘、长视频叠加。

用法：Ref2VA 页 →「生成 RefMod…」→ 加 1~4 张同一角色的图 → 起英文名 → 生成。
生成前会先停掉常驻 serve 腾显存，并带上当前显存预算；生成后下拉里就能选，强度默认 1.0。

### 分镜（Storyboard）

![分镜](screenshots/v030_board.png)

- 左边「新镜头」加一镜，右边填这一镜的提示词 / 时长 / 首帧 / 参考图 / RefMod
- 勾「**接上一镜**」= 把上一镜的最后一帧抽出来当这一镜的首帧（自动用 ffmpeg 抽）
- 生成时按顺序一镜一镜跑，进度条是**整部片**的百分比
- 跑完自动用 ffmpeg 拼成一个 mp4（先试无损 `-c copy`，不行再重编码）
- 「导出 storyboard.json」可以给命令行用：`tela render --shots @storyboard.json`

### Viggle 视频改写

- **角色互换**：把视频里的人换成参考图的人（`viggle_remake_swap_pruned_int8_convrot.safetensors`）
- **视频剪辑**：按提示词改视频内容（`viggle_remake_edit_pruned_int8_convrot.safetensors`）
- 两个模型分别独立，缺哪个开跑前直接提示；至少给 1 张参考图
- 「保持源视频宽高比」默认开启：读取视频旋转元数据，竖拍视频不会被输出成横屏
- 锁定帧 pins、保持到进度（`keyframe_until`）可调

## 资源自限

跟 h3-ncnn-Studio 一个思路：**开跑前预检 + 全程自限，绝不在运行中杀你的任务**。

| 什么时候 | 做什么 |
|---|---|
| 点「开始生成」前 | 可用内存 < 4 GB 或 显存空闲 < 2 GB → 弹一次提示，让你选继续还是先去腾地方 |
| 启动 tela serve 时 | 设 `H3_HOST_PIN_LIMIT_MB` = 可用内存 − 6 GB（且不超过总内存一半），超了走 mmap 分页，不把整机吃光 |
| 每次请求 | 显存预算 0 = 自动算 **总显存 − 1 GB**（最少 6 GB），给桌面留活路 |
| 运行中 | 可用内存掉到 1 GB 以下**只提醒一次**，任务照跑——停不停由你决定 |
| 状态栏 | 每 1 秒更新「内存 可用/总 · 显存 空闲/总」，**带一位小数** |

预算留白可以自己改：参数区「显存预算 / 内存上限」，填 0 就是自动。

## 小编码器 + Plato Key（省 25.6 GB 内存）

tela 默认挂 32B 文本编码器（约 25.6 GB 常驻内存）。换成 2B/4B/8B 小编码器 + 一个 **Plato Key** 投影矩阵，
提示词照样能编码，内存省下大半：

| 小编码器 | 隐藏维度 | 配套 key 的来源维度 |
|---|---|---|
| qwen3vl_2b | 2048 | 2048（官方 key 默认 2B 维度） |
| qwen3vl_4b | 2560 | 2560 |
| qwen3vl_8b | 4096 | 4096 |
| 32B（默认） | 5120 | 不需要 key |

**官方已经放了现成的 Plato Key**（[sfumato-ai/tela-showcase/plato-keys/keys](https://huggingface.co/datasets/sfumato-ai/tela-showcase/tree/main/plato-keys/keys)）：

- `qwen3vl_2b_to_h3_32b_ridge.safetensors`（约 42 MB）
- `qwen3vl_4b_to_h3_32b_ridge.safetensors`（约 52.5 MB）
- `qwen3vl_8b_to_h3_32b_ridge.safetensors`（约 84 MB）

国内可用 `hf-mirror.com` 同路径。把 `.safetensors` 放进 `models\plato_keys\`，或在管理页点「导入…」。

**小编码器要求**（踩过的坑）：

- tela 只接受**官方 BF16** 或 tela 自己的 W4A8/NVFP4 编码器；ComfyUI 的 `qwen3vl_4b_int8_convrot.safetensors` 把 `embed_tokens` 也做了 convrot-256 INT8 量化，serve 会报
  `embed_tokens uses unsupported ComfyUI convrot-256 int8 rotation`。
- 4B 想省内存可以用官方 `qwen3vl_4b_bf16.safetensors`（约 8.88 GB，来自 `Comfy-Org/Qwen3-VL`，带 `visual.*` 视觉塔）。
- 带参考图/视频必须用带视觉塔的 Qwen3-VL 编码器；纯文本的 `qwen_3_4b` 虽然隐藏维度也是 2560，但没有视觉塔，带图会报 `vision inputs provided but vision tower is not loaded`。
- key 的 `weight` 张量方向是 `[目标×来源]`（如 4B 为 5120×2560）。

**本工具不做标定**——标定脚本按 bf16 把 32B 模型整只加载进显存（约 64 GB），16 GB 的卡跑不了。

**怎么用**：高级选项 → 文本编码器选小编码器 → Plato Key 右边点「管理…」

- 自动扫 `models\plato_keys\*.safetensors`，导入（同盘硬链接，不占双份空间）、删除（移到 `.trash\`，可搬回）、打开文件夹、重新检查
- 列出每个 key 的写法（`weight/mu_x/mu_y` 或 `R/donor_mean/target_mean`）、来源维度 → 目标维度、dtype、元数据、有没有 vision 张量
- **自动配对**：来源维度 = 小编码器隐藏维度，目标维度 = 32B 的（本地读到多少用多少，一般是 5120）；对不上标红说明
- 点「用它并关闭」把小编码器和 key 一起填好；开跑前再查一遍配对、embed 精度、视觉塔

命令行核对：`tela-Studio.exe --plato-check --models E:\h3-tela\models --out 报告.txt`

## 已经替你处理掉的坑

1. **中文路径会崩**：tela 走 ANSI 读文件，路径里有中文会变成乱码。
   工具会自动把参考图**复制一份到 `data\refs\`（ASCII 名）**再交出去，原图不动，日志里写明转存了哪个。
2. **中文提示词过命令行会乱码**：工具**不走命令行**，走 HTTP JSON（UTF-8），中文直接可用。
3. **INT4 挂 LoRA 必须 `:branch`**：默认的 `:fold` 对预量化权重会报错，工具自动拼 `文件名:1.0:branch`。
4. **新版 tela（0.5.5 起）的 HTTP 接口默认禁止本地路径**：
   工具会自动扫一遍引擎，认 `--allow-local-paths` 就补上裸参数，老引擎没有就不加。
5. **ControlNet 模型路径**：0.5.20 的 `options` 只认裸文件名，外部路径自动硬链接/复制到 `models\model_patches\`。
6. **中文模型目录**：引擎和模型目录建议放在纯英文路径；参考图/视频/音频的中文路径会自动转存到 `data\refs\`（见第 1 条）。
7. **手机竖拍视频旋转**：读取旋转元数据后对调宽高，Viggle 输出不会变横屏。
8. **输出绝不覆盖**——默认文件名带日期+时间戳、按天分目录，重名自动加 `_2`、`_3`。

## 界面上的名片

不生成的时候，下面日志框里显示的是品牌名片：左边文字（链接是蓝色、可点、可复制），
右边并排两张二维码（QQ 学习群 / ComfyUI 招生）。
点「开始生成」后名片消失、日志占满整框；**成功跑完自动切回名片，失败则保留诊断日志**
（双击日志框可以在「最近日志」和「名片」之间来回切）。

## 参数

| 参数 | 说明 |
|---|---|
| 宽高比 + 百万像素 | 像 ComfyUI 的分辨率选择器：选 16:9 / 9:16 / 1:1 等，再填总像素量；**生视频默认 1 MP，AI 生图默认 16 MP**，两套各自记住；可填 0.01~64 MP，宽高自动对齐 32，内部宽高上限 8192，右边实时显示真实尺寸 |
| 时长(秒) | 自动换算帧数并**对齐到 tela 只认的 `17k+5`**，旁边显示真实时长 |
| 步数 / 种子 | 种子 -1 = 随机 |
| 显存预算 | 0 = 自动（总显存 − 1 GB，最少 6 GB）；也可填 `8192` 这类数值（MB）。0.5.20 走 serve 启动参数 |
| 内存上限 | 0 = 自动（可用内存 − 6 GB，再不超过总内存一半）；对应 `H3_HOST_PIN_LIMIT_MB` |
| LoRA | 从模型目录 `loras\` 里选第 1 个（自动加 `:branch`）。「多 LoRA…」最多再挂 4 个，一共 5 个，每个可调强度。**pi-H3 DWD 适配器**走 `--dwd-adapter`，采样器自动切 piflow、步数 2/4；但 INT4 权重用不了，也不能和别的 LoRA 混用 |
| 参考缓存 | Ref2VA 反复用同一批参考图时提速（DnA，需 tela 0.4.24+） |
| 参考图策略 | `默认` / `match 对齐总像素` / `max 短边≤2048`（只作用于图片参考）；「参考图/视频只进提示词编码器」等于 `:prompt` |
| 高级选项 | GPU 占用上限（serve 级）、SwiGLU 精细模式、spark 分块复用、步进缓存 tea/reuse/taylor + 阈值、锁定帧 pins、音频锁定窗口、像素格式 yuv420p/yuv444p、命名模板、文本编码器 / Plato Key |
| 局部重绘 | 重绘强度、人脸修复、差分扩散（页面暂隐藏） |

### 画质（有重影/糊就看这里）

默认是**快速档**：`lcm` 采样器 + 5 步，出得快但画面会糊、细节少。
改用「质量档」下拉：

| 档位 | 采样器 | 步数 | CFG | CRF | 832×480 / 3 秒约耗时 |
|---|---|---|---|---|---|
| 快速 | lcm | 5 | 1.0 | 18 | 15 秒 |
| 标准 | euler | 12 | 3.0 | 14 | 40 秒 |
| 高质量 | euler | 20 | 3.0 | 12 | 75 秒 |

也可以手动调：

- **采样器**：`lcm` 少步快、`euler` 质量好、`piflow` 给 pi-H3 用
- **步数**：euler 建议 12 起，20 明显更锐
- **CFG**：1.0 表示不引导；3 左右细节更足（高了会过饱和）
- **画质 CRF**：越小越清晰（12 很清晰，18 一般，0 无损），文件也更大

### 按原图 / 源视频宽高比

- Ref2VA 页：「按首图宽高比（总像素不变，自动对齐 32）」
- FL2VA 页：「按首帧宽高比」
- AI 生图·图像编辑：「保持参考图宽高比（总像素不变，对齐 32）」，默认开
- Viggle 页：「保持源视频宽高比（总像素不变，对齐 32）」，默认开

例如填 832×480、参考图是 9:16 竖图 → 自动变成 480×832 附近。

## 已知限制

- 一次只能跑一个任务；取消等于关掉 `tela serve`，下次生成要重新加载权重。
- 界面关闭时会杀掉 `tela serve`，下次启动要重新加载约 6 秒。
- Image 模式需要单独的 `minimax-h3-image-int4` 权重和 2D 图片 VAE。
- **放大/ControlNet/Plato Key 需要 tela 0.5.20+**；cu128 需要 CUDA 12.8+/R570+，cu134 需要 CUDA 13.0+/R580+。
- **ControlNet 只支持 INT8/BF16 的 DiT**，INT4 权重不能挂；不能和窗口化、步进缓存、DnA 缓存同用。
- **放大**需要 DiT + 专用 VAE 两个文件，RelayVSR x2 还需要 `vae\relayvsr_flash_vae_x2_fp32.safetensors`；SeedVR2 3B 需要 `ema_vae_fp16.safetensors`。
- **Viggle 编辑/互换**各需自己的 `viggle_remake_edit/swap` 权重，且至少 1 张参考图。
- **小编码器**必须用官方 BF16 或 tela W4A8/NVFP4；ComfyUI 的 `qwen3vl_*_int8_convrot` 会被 tela 拒绝。
- `ffmpeg` 要在 PATH 里（tela 用它封装 mp4）。没有也没关系：「环境检测」→「一键安装缺失项」会装到程序目录 `tools\ffmpeg\bin`，并自动加到 `tela serve` 的 PATH。
- **真进度条要 tela 0.4.24+**；更老的内核自动退回 `/render`。
- 下载、环境检测、RefMod、Mask、多 LoRA 等弹窗目前仍是系统浅色风格（主界面是暗色主题）；ListBox 的横向滚动条仍是原生样式。
- 局部重绘页自 v0.4.2 起隐藏（代码保留，`InpaintTabVisible = true` 可恢复）。
- 本工具**不含**任何模型文件；模型权重受各自许可约束。

## 从源码构建

```bat
build.cmd
```

只要 .NET Framework 4.x 自带的 `csc.exe`。源码：

- `H3Tela.cs`：核心工具（HTTP、路径、内存/显存、中文转存、不覆盖、版本缓存）
- `ServeHost.cs`：tela serve 进程管理（启动/健康检查/释放显存/给子进程补 ffmpeg PATH）
- `MainForm.cs`：界面主逻辑（生成、任务、参数、Viggle、分镜、RefMod、Ref2VA/FL2VA/生图）
- `StudioShell.cs` / `StudioLook.cs` / `StudioLayout.cs`：外壳页签、暗色主题、响应式布局与自绘滚动条
- `EnvCheck.cs` / `EnvForm.cs`：环境检测判定 + 一键安装
- `ModelDownloadForm.cs`：一键下载 tela 程序与模型（含网盘/放大/INT8 基底）
- `PlatoKey.cs` / `PlatoKeyForm.cs`：Plato Key 解析、校验、配对与管理页
- `MaskDialog.cs` / `RefModDialog.cs` / `LoraDialog.cs`：蒙版、RefMod、多 LoRA 对话框
- `SelfTest.cs`：内置回归测试
- `Program.cs`：入口与命令行参数

```bat
tela-Studio.exe --selftest    :: 跑内置自检（192 项）
```

### 无人值守（CLI）

```bat
tela-Studio.exe --auto-run --mode ref2va ^
  --refs "E:\pic\a.png;E:\pic\b.png" ^
  --prompt "中文提示词" ^
  --w 832 --h 480 --sec-ms 2000 --steps 5 ^
  --lora pika_h3_flex_ref2va_v1_bf16.safetensors ^
  --out "E:\out\x.mp4" ^
  --tela "E:\h3-tela\tela\bin\tela.exe" ^
  --models "E:\h3-tela\models"
```

`--mode` 可选 `ref2va` / `fl2va` / `image` / `viggle` / `inpaint` / `board`；
FL2VA 用 `--first <path>`（`--last` 可空）。
跑完自动退出，退出码 0 = 成功。中英文提示词都可以，走的是 Unicode 参数 + JSON。

```bat
:: 局部重绘
tela-Studio.exe --auto-run --mode inpaint --canvas 底图.png ^
  --mask "蒙版.png:feather=12" --denoise 0.6 --facefix ^
  --prompt "..." --steps 6 --out 出图.png

:: RefMod（Ref2VA 时带上）
tela-Studio.exe --auto-run --mode ref2va --refs a.png --refmod 角色名:1.0 ...

:: 分镜（storyboard.json 格式和 tela 的 --shots 一样）
tela-Studio.exe --auto-run --mode board --shots storyboard.json --out 成片.mp4
```

附加参数：`--aspect`、`--mp`、`--sampler`、`--cfg`、`--crf`、`--denoise`、`--facefix`、`--diff-diffusion`、`--refmod`、`--vig-src`、`--vig-edit`、`--vig-refs`、`--out` 等。
`--tab <ref2va|fl2va|image|viggle|inpaint|board|upscale|control|adv>` 可以只打开某个页签（不做别的）。

## 许可

- **本工具（界面）**：MIT。
- **tela**：只调用，不包含；其许可见 [sfumato-ai/tela](https://github.com/sfumato-ai/tela)。
- **MiniMax-H3 模型权重**：受 MiniMax H3 Community License 约束，商用前请自行阅读。
- 本仓库**不含**任何模型文件。
