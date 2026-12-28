# 声明

- 2026年圣诞额度重置那天，我让GPT设计了一个自用AI翻译软件。思路很简单：用量化模型在本地8GB显存的4060上跑翻译，针对部分数学公式翻译效果不佳的问题，用一些开源权重参数提升译文展示的质量；最终以Markdown渲染形式呈现翻译结果。除此了这段“声明”之外，其余的都是GPT大人帮我生成的。

- 第一种直接接入api，现在基本LLM都有多模态能力，然后在“模型”里面选择“图像输入”就可以直接用了

- 第二种就是文本模型+视觉模型，主要思路就是AI翻译+划词翻译/OCR视觉模型识别，然后使用markdown编辑器进行渲染，所以选用的AI决定你翻译的质量，公式提取效果取决于视觉模型选取。

# 纸译 PaperLume (解决公式翻译不全的问题)

面向论文阅读的 AI 翻译小窗，提供 Windows 版和 [Linux 桌面预览版](https://github.com/HFC-UM/PaperLume/releases/latest)。

**Linux 用户**可通过 GTK 3 和 WebKitGTK 使用双栏翻译、Markdown、LaTeX、术语插件、云端 API 和已运行的本地兼容服务。划词与截图通过桌面快捷键调用，普通图片使用 Tesseract。请参阅 [安装步骤与功能差异](https://github.com/HFC-UM/PaperLume/blob/main/linux/README.md)。

**Windows 版**支持以下功能。选中文字或框选一段扫描页，原文和译文都能显示 Markdown 与 LaTeX。默认在本机识别。可在「云端 / API」开启图片输入，将截图、打开或粘贴的图片发送给多模态模型识别正文与公式。普通文字用 PaddleOCR，独立公式可选 LaTeX-OCR，含行内数学的整段论文可用本地 MinerU 视觉模型。翻译支持本机 Ollama、llama.cpp 和兼容 Chat Completions 的 API。

[下载 Windows x64 版](https://github.com/HFC-UM/PaperLume/releases/latest) · [使用指南](docs/USAGE.md) · [插件开发](docs/PLUGINS.md)

## 论文翻译预览

选中可复制的文字按 **Ctrl+Q**，遇到扫描页或复杂公式时按 **Ctrl+Shift+Q** 框选论文段落。下图用 MinerU 识别一段含矩阵和求和符号的正文，左右两栏可按公式编号逐项核对。

![纸译双栏阅读界面，左侧为英文原文，右侧为中文译文，两栏都排版了行内符号和公式（4）至（6）](docs/images/paper.png)

用两栏上方的 **− / +** 分别调节原文和译文字号。窗口较窄时，点击右上角的分栏图标切换为上下对照。

### 3DGS 与计算机视觉术语

在「偏好设置 → 扩展」勾选「3DGS 与计算机视觉术语」并保存。插件内置 326 条术语，翻译为简体中文时生效，支持划词、截图和手动输入。例如 `3D Gaussian Splatting` 会提示模型采用「三维高斯泼溅」。

每个插件可配置 1024 条术语。每段只附加原文命中的术语，优先完整长词，去除重复项。公式提示、插件指令和术语共用 420 字符预算，无法容纳的条目自动跳过。

### 自定义快捷键

在「偏好设置 → 快捷键」点击按键框，再按新组合键，保存后立即生效。划词、截图、显示或隐藏是全局快捷键。编辑原文、翻译或停止、打开图片、清空输入和偏好设置只在纸译窗口内生效。

可直接按 F1–F11，也可用 Ctrl 或 Alt 搭配字母、数字、逗号、Enter 或 F1–F11，可加 Shift。按 Backspace 或 Delete 取消绑定。点击「恢复默认快捷键」后保存可重置全部八项。Esc 和 Alt+F4 保留原行为。重复或已被占用的组合键需要更换。

### 固定阅读窗口

拖动标题栏把纸译放到合适的位置。划词和截图翻译都会在原位置显示，重启也会记住上次拖动的位置。框选完成后窗口会自动回到前台，无需再次截图。图钉仅控制置顶。断开外接显示器后，如果标题栏已移出屏幕，纸译会将窗口移回可见区域。

## 配置翻译与识别

点击左下角的模型名或右上角的设置图标，打开「偏好设置」。先配置翻译模型，再按需启用截图识别。

| ① 模型 · 选择翻译服务 | ② 识别 · 配置公式识别 |
| --- | --- |
| ![本地模型设置，选择 Ollama 启动程序、GGUF 文件或已安装的模型](docs/images/model.png) | ![截图识别设置，展开 LaTeX-OCR 后可指定 Python 和本地权重](docs/images/ocr.png) |
| 已安装 Ollama 模型时，直接填写模型名即可。使用在线服务时切换到「云端 / API」。 | 使用 LaTeX-OCR 时选择 `python.exe`，按提示安装组件。使用 MinerU 时展开「论文图文」设置。 |

### 连接局域网模型

点击左下角模型名，选择「云端 / API」。填写兼容 Chat Completions 的地址，例如 `http://192.168.1.20:8000/v1`。也可以填根地址或完整的 `/v1/chat/completions` 路径。输入服务端提供的模型 ID，将密钥单独填入 API Key。点击「测试连接」，成功后保存。

本机和可信局域网的私有 IPv4 地址（`10.0.0.0/8`、`172.16.0.0/12`、`192.168.0.0/16`）支持 HTTP，局域网 HTTP 直连。HTTP 会明文传输密钥、文字和图片，优先使用 HTTPS。公网地址必须使用 HTTPS。

### 调整翻译速度和思考强度

| 使用场景 | 推荐设置 |
| --- | --- |
| 连续划词、快速阅读 | 选「自动」。局域网 Qwen 默认关闭思考，其他模型沿用服务端默认值。接口支持流式输出时，可在「翻译」中勾选「流式显示译文」 |
| 复杂段落 | 选「开启思考」，再选推荐、低、中或高。较高强度可能增加等待时间 |
| 手动控制或解决兼容问题 | 「关闭思考」会请求模型直接作答。「跟随模型」不发送思考参数。实际支持情况由接口决定 |

### 选择云端服务和模型

在「模型 → 云端 / API」选择服务商，纸译会填入对应地址。

- 国内服务包括 Kimi 开放平台、Kimi Code、DeepSeek、智谱 GLM、豆包、MiniMax、通义千问、魔搭和硅基流动。
- 国际服务包括 OpenAI GPT、Google Gemini、Anthropic Claude、xAI Grok、Mistral AI、Groq 和 OpenRouter。
- Kimi Code 使用专用密钥，请确认套餐允许所选客户端和用途。普通 Kimi API 密钥请选择「Kimi 开放平台」。

其他兼容服务选择「自定义」，填写服务商提供的基础地址（例如 `https://example.com/v1`）。

输入 API Key 后点击「获取模型列表」，从下拉框选择模型，再点击「测试连接」并保存。查询仅请求该地址的 `/models`，不会发送论文。部分服务不提供列表，或返回不支持聊天的模型，此时可手动输入聊天模型 ID。每个接口首次配置后点「保存设置」。切换回来会自动恢复模型和密钥，已保存的自定义地址也能从服务商列表选回。密钥框留空即可沿用，输入新密钥可替换，清除只影响当前地址。

### 用魔搭 ModelScope 配置云端翻译

点击左下角模型名，选择「模型 → 云端 / API」。使用前请在魔搭确认账号有该模型的推理权限和可用额度。

| 设置项 | 填写内容 |
| --- | --- |
| 兼容接口地址 | `https://api-inference.modelscope.cn/v1`，纸译会补全 `/chat/completions` |
| 云端模型名称 | 复制模型页的完整 ID，例如 `deepseek-ai/DeepSeek-V4.1-Flash-1017`。可用模型以平台当前列表为准 |
| API Key | 粘贴个人访问令牌，无需加 `Bearer` 前缀 |

点击「测试连接」发送一次简短请求，成功后点击「保存设置」。测试会消耗少量额度。遇到 401 或 403 时检查令牌和权限，404 时检查接口地址与模型 ID，429 时检查额度或稍后重试。云端翻译会将待译文字发送给服务商。

## 选择截图识别方案

默认在本机识别。只用 Ctrl+Q 划词翻译时可以跳过 OCR 配置。

| 阅读场景 | 识别方案 | 下载与校验 |
| --- | --- | --- |
| 普通正文 | 快速文字 · PaddleOCR | 随程序提供 |
| 正文与公式混排，已有支持图片输入的模型 | **大模型自带能力** · 直接识别截图中的文字与 LaTeX 公式 | API 需支持 `image_url` 图片输入，无需另装 OCR 组件或下载公式权重 |
| 正文为主，公式单独成行 | Python + PaddleOCR + LaTeX-OCR | [LaTeX-OCR 权重](weights/latexocr/README.md) |
| 行内公式密集，混排段落 | MinerU Flash 0.8B + llama.cpp | [MinerU 权重](weights/mineru/README.md) |

**使用大模型自带的图文识别能力**时，在「云端 / API」勾选「图片输入」，或在「识别」中选择「大模型图文」。图片输入默认关闭。 开启后，框选、打开或粘贴的图片会发给当前 API，模型先转录正文与 LaTeX 公式，再由纸译处理翻译。涉及保密内容时请选择本地识别和本地翻译。请对照原图核对上下标、矩阵及公式编号。

[识别方案的配置与使用步骤](docs/USAGE.md)

## Windows 运行

1. 在 Windows x64 上完整解压发布包，双击 `PaperLume.exe`。请保留同目录的 DLL、`models` 和 `plugins`。运行需要 .NET Framework 4.8、[WebView2 Runtime](https://developer.microsoft.com/microsoft-edge/webview2/) 和 Microsoft Visual C++ x64 运行库。
2. 点击左下角模型名，选择「本地模型」或「云端 / API」。本地可选择 `ollama.exe` 和 GGUF 导入，也可选择 `llama-server.exe` 直接加载 GGUF。已有 Ollama 模型可直接填名称。启动程序、翻译模型和云端账号需自行准备。
3. 选中文字按 **Ctrl+Q**，框选单栏论文按 **Ctrl+Shift+Q**，打开图片按 **Ctrl+O**。偏好设置可修改快捷键、字号、配色、布局和提示词。
4. 在「识别」内打开权重目录、安装 LaTeX-OCR、下载 MinerU Flash 0.8B，或选择已有 MinerU 模型。本地 MinerU 识别还需选择支持多模态的 `llama-server.exe`。程序包只内置 PaddleOCR。复杂公式建议与原图核对。
5. **Esc** 隐藏到托盘。点击 **×** 或按 **Alt+F4** 退出并释放本地模型。

详细操作见 [使用指南](docs/USAGE.md)，扩展开发见 [插件说明](docs/PLUGINS.md)。

## 从源码构建

在 Windows x64 上使用 Node.js 24、PowerShell 7 和系统 .NET Framework 4.8 的 C# 编译器。项目路径建议较短。首次构建需要联网获取 npm、NuGet 和 PaddleOCR 的依赖。

```powershell
npm ci --ignore-scripts
./scripts/prepare.ps1
npm run build
npm test
npm run pack
```

- `scripts/prepare.ps1` 校验固定版本的运行库和模型。已有相同的模型时，可传 `-ModelDir 'C:\models\pp-ocrv6-small'` 指定包含两个 ONNX 文件和字典的目录。
- `npm run build` 在 `dist/PaperLume` 生成可运行程序。重新构建前请从托盘退出旧版。网页、数学字体与图标编译进 EXE，运行时无需 Node.js。仅可选 LaTeX-OCR 组件需要 64 位 Python 3.10–3.12。
- `npm test` 使用内置短句、合成图和测试目录，覆盖文本处理、多行公式检测和重试、Markdown 往返排版、扩展、OCR、快捷键解析、边界裁剪和偏好保存。保存测试依赖当前 Windows 账户可用的 DPAPI。
- 可选的 `node scripts/local-smoke.mjs` 需要本机已有 `hymt3`。它在内存生成英文测试图，接入真实的 PaddleOCR 和本机模型，并核对流式译文、数字、单位与公式。它不会截取桌面。
- `npm run pack` 在 `dist` 中生成程序 ZIP、源码 ZIP 和校验清单。两个压缩包都排除本机的 `local.json` 与 `weights/` 中的可选模型文件。上传公开仓库前检查新加入的扩展和文件，不要提交个人密钥、模型目录或构建缓存。

## 代码结构

| 路径 | 用途 |
| --- | --- |
| `src/App.cs`、`Hotkeys.cs` | WinForms、WebView2 消息、托盘、选区和截图 |
| `src/Engine.cs`、`LocalServer.cs`、`Settings.cs` | 模型请求、流式响应、进程管理与设置 |
| `src/Ocr.cs` | PP-OCRv6 small 文本检测与识别 |
| `src/Weights.cs` | 应用相对路径、可选 Flash 主模型和视觉投影的下载与校验 |
| `src/Scanner.cs`、`Vision.cs`、`Formula*.cs`、`scripts/pix2tex_worker.py` | 识别路由、视觉推理、公式分区、可选依赖及权重校验 |
| `web/` | 阅读页、主题、提示词、公式保护与渲染 |
| `plugins/` | 可热加载的声明式插件 |
| `tests/`、`scripts/` | 回归测试与构建工具 |

## 第三方组件

数学排版使用 [KaTeX](https://github.com/KaTeX/KaTeX)，Markdown 使用 [markdown-it](https://github.com/markdown-it/markdown-it)。本地 OCR 使用 [PaddleOCR](https://github.com/PaddlePaddle/PaddleOCR) 的 [检测模型](https://huggingface.co/PaddlePaddle/PP-OCRv6_small_det_onnx)、[识别模型](https://huggingface.co/PaddlePaddle/PP-OCRv6_small_rec_onnx) 和字符字典，CPU 推理由 [ONNX Runtime](https://github.com/microsoft/onnxruntime) 提供。默认提示词参考 [Hy-MT3 模型卡](https://huggingface.co/tencent/Hy-MT3-1.8B) 的翻译用法。

可选组件由用户选择安装或指定。[LaTeX-OCR](https://github.com/lukas-blecher/LaTeX-OCR) 使用 pix2tex 0.1.4 和 [v0.0.1 官方权重](https://github.com/lukas-blecher/LaTeX-OCR/releases/tag/v0.0.1)。图文识别可使用 [MinerU](https://github.com/opendatalab/MinerU) Pro 或 [Flash 0.8B](https://huggingface.co/aijiag/MinerU2.5-Flash-0.8B) 的[社区 GGUF 量化版](https://huggingface.co/mradermacher/MinerU2.5-Flash-0.8B-GGUF)。推理程序可以选择 [Ollama](https://docs.ollama.com/import) 或 [llama.cpp](https://github.com/ggml-org/llama.cpp/tree/master/tools/server)。本仓库和发布 ZIP 均不分发这些程序或权重。使用、训练和再分发模型前，请查阅其许可。

项目代码见 [LICENSE](LICENSE)。第三方组件适用各自许可。发布包的 `ThirdParty.txt` 内附许可与声明。

