"""OpenAI-compatible transport. No redirects or credential persistence."""
import json
from urllib import request, error, parse
from ipaddress import ip_address


class NoRedirect(request.HTTPRedirectHandler):
    def redirect_request(self, *args):
        return None


def address(value):
    base = value.strip().rstrip("/")
    u = parse.urlsplit(base)
    if not u.hostname or u.username is not None or u.query or u.fragment or "\\" in base:
        raise ValueError("请检查接口地址")
    if u.scheme != "https":
        try:
            local = ip_address(u.hostname).is_loopback
        except ValueError:
            local = u.hostname == "localhost"
        if u.scheme != "http" or not local:
            raise ValueError("仅支持 HTTPS 或本机 HTTP")
    if base.endswith("/chat/completions"):
        return base[:-len("/chat/completions")]
    return base if u.path else base + "/v1"


def call(prefs, key, prompt=None):
    base = address(prefs["endpoint"])
    headers = {"Content-Type": "application/json"}
    claude = parse.urlsplit(base).hostname == "api.anthropic.com"
    if key:
        if claude and prompt is None:
            headers.update({"x-api-key": key, "anthropic-version": "2023-06-01"})
        else:
            headers["Authorization"] = "Bearer " + key
    body = None
    if prompt is not None:
        data = dict(model=prefs["model"], stream=False,
                    messages=[dict(role="user", content=prompt)])
        if claude:
            data["max_tokens"] = 4096
        body = json.dumps(data).encode()
    url = base + ("/models" if body is None else "/chat/completions")
    try:
        with request.build_opener(NoRedirect).open(request.Request(url, body, headers), timeout=90) as r:
            raw = r.read(2097153)
    except error.HTTPError as exc:
        raise RuntimeError(f"HTTP {exc.code} · 请检查接口、密钥和模型权限") from None
    if len(raw) > 2097152:
        raise RuntimeError("响应过大")
    obj = json.loads(raw)
    if prompt is None:
        return sorted({x["id"] for x in obj["data"] if isinstance(x.get("id"), str)})[:5000]
    text = obj["choices"][0]["message"]["content"]
    if not isinstance(text, str) or not text.strip():
        raise RuntimeError("模型返回空内容")
    return text

