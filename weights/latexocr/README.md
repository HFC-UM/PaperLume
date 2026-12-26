# LaTeX-OCR（约 116 MiB）

在「设置 → 识别 → LaTeX-OCR」选择 64 位 Python 3.10–3.12，点击「安装组件与权重」。手动下载后仍需安装 Python 组件。

也可手动下载以下两个文件，保留原名，放入 PaperLume.exe 同级目录下的 `weights/latexocr/`。源码构建后对应 `dist/PaperLume/weights/latexocr/`。

| 下载 | SHA-256 |
| --- | --- |
| [weights.pth](https://github.com/lukas-blecher/LaTeX-OCR/releases/download/v0.0.1/weights.pth) | `a63d9141c53d266cb682fb5a8bd83bd5cbe283145e0e78ebdc0f895195a1dfaa` |
| [image_resizer.pth](https://github.com/lukas-blecher/LaTeX-OCR/releases/download/v0.0.1/image_resizer.pth) | `1c3820659985ad142b526490bb25c23d977176ac2073591b3bddada692718458` |

在权重目录打开 PowerShell，运行 `Get-FileHash *.pth -Algorithm SHA256` 对照上表。若不一致，请重新下载后再加载。

[返回使用指南](../../docs/USAGE.md)
