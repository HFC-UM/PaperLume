"""Optional, offline pix2tex bridge. Only 'install' uses the network."""
import base64
import contextlib
import hashlib
import io
import json
import os
from pathlib import Path
import subprocess
import sys

ROOT = Path(sys.argv[2]).resolve()
ENV = ROOT / "env"
WEIGHTS = Path(__file__).resolve().parent / "weights" / "latexocr"
PYTHON = ENV / "Scripts" / "python.exe"
FILES = {
    "weights.pth": "a63d9141c53d266cb682fb5a8bd83bd5cbe283145e0e78ebdc0f895195a1dfaa",
    "image_resizer.pth": "1c3820659985ad142b526490bb25c23d977176ac2073591b3bddada692718458",
}
os.environ.update(NO_ALBUMENTATIONS_UPDATE="1", HF_HUB_OFFLINE="1",
                  TRANSFORMERS_OFFLINE="1", TORCH_FORCE_WEIGHTS_ONLY_LOAD="1",
                  TOKENIZERS_PARALLELISM="false", PYTHONUTF8="1")


def valid(path, digest):
    if not path.is_file():
        return False
    sha = hashlib.sha256()
    with path.open("rb") as f:
        for block in iter(lambda: f.read(1024 * 1024), b""):
            sha.update(block)
    return sha.hexdigest() == digest


def install():
    if not (3, 10) <= sys.version_info[:2] <= (3, 12) or sys.maxsize <= 2**32:
        raise RuntimeError("python-version")
    import venv
    import importlib.metadata
    import urllib.request
    import shutil
    print("environment", flush=True)
    if not PYTHON.exists() or not (ENV / 'Lib' / 'site-packages' / 'pip').is_dir():
        # If compatible PyTorch is present, reuse it without writing to its environment.
        try:
            torch_ver = tuple(map(int, importlib.metadata.version("torch").split(".")[:2]))
            share = (2, 6) <= torch_ver < (2, 9)
        except (importlib.metadata.PackageNotFoundError, ValueError):
            share = False
        venv.EnvBuilder(with_pip=True, system_site_packages=share).create(ENV)
    print("packages", flush=True)
    subprocess.run([str(PYTHON), "-I", "-m", "pip", "--isolated", "install",
                    "--disable-pip-version-check", "--no-input", "--only-binary=:all:",
                    "--index-url", "https://pypi.org/simple", "--progress-bar", "off",
                    "pix2tex==0.1.4", "transformers==4.46.3", "albumentations==1.4.24",
                    "opencv-python-headless==4.11.0.86", "numpy>=1.26,<2.3", "torch>=2.6,<2.9",
                    "torchvision>=0.21,<0.24", "pandas<3"], stdout=sys.stderr, check=True)
    WEIGHTS.mkdir(parents=True, exist_ok=True)
    for name, digest in FILES.items():
        print(name, flush=True)
        dest = WEIGHTS / name
        if valid(dest, digest):
            continue
        tmp = dest.with_suffix(".partial")
        try:
            legacy = ROOT / "weights" / name
            if len(sys.argv) > 3:
                shutil.copyfile(Path(sys.argv[3]) / name, tmp)
            elif valid(legacy, digest):
                shutil.copyfile(legacy, tmp)
            else:
                url = "https://github.com/lukas-blecher/LaTeX-OCR/releases/download/v0.0.1/" + name
                with urllib.request.urlopen(url, timeout=90) as resp, tmp.open("wb") as f:
                    shutil.copyfileobj(resp, f, length=262144)
            if not valid(tmp, digest):
                raise RuntimeError("invalid-hash")
            tmp.replace(dest)
        finally:
            tmp.unlink(missing_ok=True)
    print("loading", flush=True)
    subprocess.run([str(PYTHON), "-I", "-X", "utf8", __file__, "check", str(ROOT)], check=True)
    (ROOT / "ready").write_text("0.1.4", encoding="utf-8")


def run():
    if not all(valid(WEIGHTS / f, d) for f, d in FILES.items()):
        raise RuntimeError("invalid-hash")
    import torch
    from munch import Munch
    from PIL import Image
    import pix2tex.cli as cli
    torch.set_num_threads(min(4, os.cpu_count() or 1))
    # pix2tex normally writes to the clipboard. The desktop host owns that action.
    cli.clipboard.copy = lambda *_: None
    model = cli.LatexOCR(Munch(config="settings/config.yaml",
                               checkpoint=str(WEIGHTS / "weights.pth"),
                               no_cuda=True, no_resize=False))
    model.args.temperature = 0.05
    if sys.argv[1] == "check":
        return
    for line in sys.stdin:
        answers = []
        for data in json.loads(line):
            torch.manual_seed(7)
            with Image.open(io.BytesIO(base64.b64decode(data, validate=True))) as image:
                try:
                    value = model(image).strip()
                except ValueError:
                    value = model(image, resize=False).strip()
                answers.append(value)
        print(json.dumps(answers, ensure_ascii=True), file=sys.__stdout__, flush=True)


if __name__ == "__main__":
    if sys.argv[1] == "install":
        install()
    else:
        with contextlib.redirect_stdout(sys.stderr):
            run()
