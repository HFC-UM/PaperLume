# MinerU Flash 0.8B（社区量化版，约 513 MiB）

在「设置 → 识别 → MinerU」点击「下载轻量版」。还需从 [llama.cpp Releases](https://github.com/ggml-org/llama.cpp/releases) 下载支持多模态的 Windows x64 包，完整解压并选择 llama-server.exe。

也可手动下载以下两个文件，保留原名，放入 PaperLume.exe 同级目录下的 `weights/mineru/`。源码构建后对应 `dist/PaperLume/weights/mineru/`。

| 下载 | SHA-256 |
| --- | --- |
| [MinerU2.5-Flash-0.8B.Q2_K.gguf](https://huggingface.co/mradermacher/MinerU2.5-Flash-0.8B-GGUF/resolve/d79d10e5295fc3db844a6df23f733a65367d144c/MinerU2.5-Flash-0.8B.Q2_K.gguf) | `fb764dfdbac4d5c5155da2b92f7655fae8900df947732e2418765012501ed389` |
| [MinerU2.5-Flash-0.8B.mmproj-Q8_0.gguf](https://huggingface.co/mradermacher/MinerU2.5-Flash-0.8B-GGUF/resolve/d79d10e5295fc3db844a6df23f733a65367d144c/MinerU2.5-Flash-0.8B.mmproj-Q8_0.gguf) | `47423507617376ec5ded50f10f5e4b94598602eb447db3ded552336661d50a85` |

在权重目录打开 PowerShell，运行 `Get-FileHash *.gguf -Algorithm SHA256` 对照上表。若不一致，请重新下载后再加载。

[返回使用指南](../../docs/USAGE.md)
