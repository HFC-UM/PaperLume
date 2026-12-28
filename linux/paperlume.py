#!/usr/bin/env python3
import json
import os
from pathlib import Path
import subprocess
import sys
import threading
import gi
gi.require_version("Gtk", "3.0")
gi.require_version("WebKit2", "4.1")
from gi.repository import Gtk, Gdk, Gio, GLib, WebKit2
from api import address, call

ROOT = Path(__file__).resolve().parents[1]
CONFIG = Path(GLib.get_user_config_dir()) / "paperlume" / "preferences.json"
DEFAULTS = dict(provider="api", model="选择模型", endpoint="", runner="shared", localName="",
                mode="paper", prompt="", target="auto", sourceSize=17, resultSize=18,
                paper="#FFFEFA", ink="#303533", translation="#173F37", accent="#136D5B",
                plugins=[], stream=False, joinLines=True, sideBySide=True, ocrMode="auto",
                thinking="auto", effort="default", selection="", capture="", toggle="",
                editKey="Ctrl+E", translateKey="Ctrl+Enter", imageKey="Ctrl+O",
                newKey="Ctrl+N", settingsKey="Ctrl+,")


def plugins():
    result = dict(items=[], invalid=[])
    for path in (ROOT / "plugins").glob("*/plugin.json"):
        try:
            result["items"].append(json.loads(path.read_text(encoding="utf-8-sig")))
        except (OSError, ValueError):
            result["invalid"].append(path.parent.name)
    return result


def ocr(image):
    if not image or len(image) > 24000000:
        raise RuntimeError("请选择小于 24 MB 的图片")
    out = subprocess.run(["tesseract", "stdin", "stdout", "-l",
                          os.environ.get("PAPERLUME_LANG", "eng+chi_sim")],
                         input=image, capture_output=True, timeout=60, check=True)
    text = out.stdout.decode().strip()
    if not text:
        raise RuntimeError("没有识别出文字")
    return text


class Reader(Gtk.Application):
    def __init__(self):
        super().__init__(application_id="io.github.hfcum.PaperLume",
                         flags=Gio.ApplicationFlags.HANDLES_COMMAND_LINE)
        self.keys = {}
        self.models = {}
        self.stored = set()
        self.keyring = None
        try:
            from keyring.backends.SecretService import Keyring
            if Keyring.priority > 0:
                self.keyring = Keyring()
        except Exception:
            pass
        self.ready = self.pinned = False
        self.pending = None
        self.generation = 0
        self.prefs = DEFAULTS.copy()
        if CONFIG.exists():
            saved = json.loads(CONFIG.read_text())
            self.models = saved.get("apiModels", {})
            self.stored = set(saved.get("apiKeys", []))
            self.prefs.update({k: saved[k] for k in DEFAULTS if k in saved})

    def do_command_line(self, cli):
        args = cli.get_arguments()[1:]
        if not self.get_windows():
            self.start_window()
        if "--capture" in args:
            self.capture()
        else:
            if "--selection" in args or "--clipboard" in args:
                atom = Gdk.SELECTION_PRIMARY if "--selection" in args else Gdk.SELECTION_CLIPBOARD
                text = Gtk.Clipboard.get(atom).wait_for_text()
                self.deliver(dict(type="source", text=text, source="selection") if text else
                             dict(type="notice", text="选区为空，请复制后粘贴。"))
            self.win.present()
        return 0

    def start_window(self):
        self.win = Gtk.ApplicationWindow(application=self, title="纸译 · PaperLume")
        self.win.set_default_size(980, 720)
        manager = WebKit2.UserContentManager()
        manager.connect("script-message-received::paper", self.message)
        manager.register_script_message_handler("paper")
        self.web = WebKit2.WebView.new_with_user_content_manager(manager)
        self.web.connect("decide-policy", self.policy)
        self.win.add(self.web)
        self.clip = Gtk.Clipboard.get(Gdk.SELECTION_CLIPBOARD)
        page = ROOT / "linux/linux.html"
        if not page.exists():
            page = ROOT / "build/linux.html"
        self.web.load_html(page.read_text(encoding="utf-8"), None)
        self.win.show_all()

    def policy(self, view, decision, kind):
        if kind == WebKit2.PolicyDecisionType.NEW_WINDOW_ACTION or (
                kind == WebKit2.PolicyDecisionType.NAVIGATION_ACTION and
                decision.get_navigation_action().get_request().get_uri() != "about:blank"):
            decision.ignore()
            return True
        return False

    def deliver(self, obj):
        if not self.ready:
            self.pending = obj
        else:
            self.web.run_javascript("window.paperReceive(" + json.dumps(obj) + ")", None, None, None)

    def profiles(self):
        return [dict(endpoint=url, model=name, hasKey=bool(self.keys.get(url) or url in self.stored))
                for url, name in self.models.items()]

    def key_for(self, endpoint):
        url = endpoint.strip().rstrip("/")
        if url in self.stored and url not in self.keys:
            try:
                self.keys[url] = self.keyring.get_password("PaperLume", url) or ""
            except Exception:
                raise RuntimeError("请解锁系统密钥环或重新填写密钥") from None
        return self.keys.get(url, "")

    def save(self, prefs, m):
        CONFIG.parent.mkdir(parents=True, exist_ok=True)
        tmp = CONFIG.with_suffix(".tmp")
        clean = {k: prefs[k] for k in DEFAULTS}
        url = clean["endpoint"].strip().rstrip("/")
        if url:
            self.models[url] = clean["model"]
            if m.get("clearKey") or m.get("key", "").strip():
                key = self.pending_key(m, url)
                if self.keyring or url in self.stored:
                    try:
                        if key:
                            self.keyring.set_password("PaperLume", url, key)
                            self.stored.add(url)
                        elif url in self.stored:
                            self.keyring.delete_password("PaperLume", url)
                            self.stored.remove(url)
                    except Exception:
                        raise RuntimeError("无法更新系统密钥环，请安装并解锁 Secret Service") from None
                self.keys[url] = key
        tmp.write_text(json.dumps(dict(clean, apiModels=self.models, apiKeys=sorted(self.stored))))
        tmp.replace(CONFIG)
        self.prefs = clean

    def pending_key(self, m, endpoint):
        if m.get("clearKey"):
            return ""
        key = m.get("key", "").strip()
        if key:
            return key
        return self.key_for(endpoint)

    def task(self, kind, ident, work):
        gen = self.generation

        def finish(obj):
            if kind == "ocr":
                self.win.present()
            if kind not in ("chat", "ocr") or gen == self.generation:
                self.deliver(obj)

        def run():
            try:
                value = work()
                if kind == "models":
                    obj = dict(type=kind, id=ident, models=value, text=f"返回 {len(value)} 个模型，可手动输入")
                elif kind == "ocr":
                    obj = dict(type="source", source="ocr", text=value, label="Tesseract")
                elif kind == "probe":
                    obj = dict(type=kind, id=ident, text="连接成功，请保存设置。")
                else:
                    obj = dict(type="done", id=ident, text=value)
            except Exception as exc:
                text = str(exc) if isinstance(exc, RuntimeError) else (
                    "请检查截图工具、Tesseract 和语言包" if kind == "ocr" else "请检查接口地址、模型和网络")
                obj = dict(type={"chat":"error", "ocr":"scanError"}.get(kind, kind),
                           id=ident, text=text, models=[])
            GLib.idle_add(finish, obj)
        threading.Thread(target=run, daemon=True).start()

    def capture(self):
        self.win.hide()
        def begin():
            self.task("ocr", "", lambda: ocr(subprocess.check_output(
                ["flameshot", "gui", "--raw"], timeout=120)))
        GLib.timeout_add(250, begin)

    def message(self, manager, result):
        m = json.loads(result.get_js_value().to_string())
        t = m["type"]
        try:
            self.handle(t, m)
        except (ValueError, RuntimeError, OSError) as exc:
            text = str(exc) if isinstance(exc, RuntimeError) else "请检查设置和接口地址"
            self.deliver(dict(type=t if t in ("models","probe") else "notice",
                              text=text, id=m.get("id"), models=[]))

    def handle(self, t, m):
        if t == "ready":
            self.ready = True
            self.deliver(dict(type="init", prefs=self.prefs, plugins=plugins(), profiles=self.profiles(), persistent=bool(self.keyring)))
            if self.pending:
                self.deliver(self.pending)
                self.pending = None
        elif t == "save":
            p = m["prefs"]
            if p["endpoint"]:
                address(p["endpoint"])
            self.save(p, m)
            self.deliver(dict(type="saved", prefs=self.prefs, profiles=self.profiles()))
        elif t == "quick":
            self.save(dict(self.prefs, **{k:m[k] for k in ("target","sourceSize","resultSize")}), {})
        elif t in ("models", "probe", "chat"):
            p = self.prefs if t == "chat" else m.get("prefs", dict(endpoint=m.get("text")))
            key = self.pending_key(m, p["endpoint"])
            prompt = m.get("text") if t == "chat" else "Reply only OK" if t == "probe" else None
            self.task(t, m["id"], lambda: call(p, key, prompt))
        elif t == "cancel":
            self.generation += 1
        elif t == "copy":
            self.clip.set_text(m["text"], -1)
            self.clip.store()
        elif t == "paste":
            text = self.clip.wait_for_text()
            if text:
                self.deliver(dict(type="source", source="manual", text=text))
            else:
                pix = self.clip.wait_for_image()
                if pix:
                    image = pix.save_to_bufferv("png", [], [])[1]
                    self.task("ocr", "", lambda: ocr(image))
        elif t == "capture":
            self.capture()
        elif t == "pick" and m["id"] == "image":
            dialog = Gtk.FileChooserNative.new("打开图片", self.win, Gtk.FileChooserAction.OPEN, "打开", "取消")
            if dialog.run() == Gtk.ResponseType.ACCEPT:
                path = Path(dialog.get_filename())
                if path.stat().st_size > 24000000:
                    raise RuntimeError("图片过大")
                self.task("ocr", "", lambda: ocr(path.read_bytes()))
            dialog.destroy()
        elif t == "folder":
            Gio.AppInfo.launch_default_for_uri((ROOT / "plugins").as_uri(), None)
        elif t == "plugins":
            self.deliver(dict(type=t, plugins=plugins()))
        elif t == "pin":
            self.pinned = not self.pinned
            self.win.set_keep_above(self.pinned)
            self.deliver(dict(type=t, value=self.pinned))
        elif t in ("min", "hide"):
            self.win.iconify()
        elif t == "expand":
            self.win.unmaximize() if self.win.is_maximized() else self.win.maximize()
        elif t == "quit":
            self.quit()


if __name__ == "__main__":
    sys.exit(Reader().run(sys.argv))

