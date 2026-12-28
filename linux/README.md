# 纸译 Linux 预览版

使用 Python 3、GTK 3 和 WebKitGTK 4.1。与 Windows 版共用 Markdown、KaTeX、论文提示词、双栏布局、术语插件和服务商列表。以下以 Ubuntu 24.04 桌面为例，使用系统 Python 和 Node.js 22 或 24。

## 从 Release 安装

下载并解压 `linux-preview.zip`（文件名包含版本号），在解压出的 PaperLume 目录执行以下命令。此包已包含界面，无需 Node.js。

```bash
sudo apt update
sudo apt install python3-gi gir1.2-gtk-3.0 gir1.2-webkit2-4.1 fonts-noto-cjk
/usr/bin/python3 linux/paperlume.py
```

## 从源码构建

从仓库根目录执行。Node.js 仅用于构建界面。

```bash
sudo apt update
sudo apt install python3-gi gir1.2-gtk-3.0 gir1.2-webkit2-4.1 fonts-noto-cjk
npm ci --ignore-scripts
npm run build:linux
/usr/bin/python3 linux/paperlume.py
```

点击左下角「选择模型」，配置兼容 Chat Completions 的服务，获取模型列表或手动填写 ID，测试后保存。每个地址独立记住模型和密钥。安装 `sudo apt install python3-keyring gir1.2-secret-1` 并提供可用的 Secret Service 后，密钥保存在系统密钥环。没有密钥环时仅在当前会话内保留密钥。普通偏好存于 `~/.config/paperlume/preferences.json`。使用已运行的本机 Ollama 时，可填写 `http://127.0.0.1:11434/v1`，无需密钥。远程地址需要 HTTPS。

## 划词与截图

在桌面系统的「键盘 → 自定义快捷键」添加以下命令，将路径换成实际绝对路径。运行中的窗口会接收新命令。建议先在纸译中确认翻译接口已配置。

| 建议按键 | 命令 | 用途 |
| --- | --- | --- |
| Ctrl+Q | `/usr/bin/python3 /home/me/PaperLume/linux/paperlume.py --selection` | 读取主选区并翻译 |
| Ctrl+Shift+Q | `/usr/bin/python3 /home/me/PaperLume/linux/paperlume.py --capture` | 框选截图并翻译 |
| Ctrl+Alt+Q | `/usr/bin/python3 /home/me/PaperLume/linux/paperlume.py --clipboard` | 翻译已复制文字 |

Ctrl+Q 在部分应用中用于退出，请按需换键。Wayland 对跨应用选区和截图的支持取决于桌面环境，读不到选区时请复制后在纸译内粘贴。以上命令会将选中的文字或识别出的正文发给所选翻译服务。

可选的截图和本地文字识别依赖如下。也可以用 Ctrl+O 打开图片。

```bash
sudo apt install flameshot tesseract-ocr tesseract-ocr-eng tesseract-ocr-chi-sim
```

## 当前限制与测试

Linux 版一次显示完整回复，停止时忽略迟到结果，已发出的请求仍可能计费。暂不管理模型进程，不支持 Windows 版的 PaddleOCR、LaTeX-OCR、MinerU 和多模态识别。Tesseract 适合普通文字，复杂公式建议直接粘贴 LaTeX。Linux 图形桌面兼容性仍待实机验证。

`python3 linux/test_api.py` 运行本机模拟接口测试，无需真实密钥。更新源码后请重新构建界面。

