import json
import threading
import unittest
from http.server import BaseHTTPRequestHandler, HTTPServer
from api import address, call


class Mock(BaseHTTPRequestHandler):
    def log_message(self, *args):
        pass

    def do_GET(self):
        if self.path == "/redirect/models":
            self.send_response(302)
            self.send_header("Location", "/v1/models")
            self.end_headers()
        elif self.path != "/v1/models" or self.headers.get("Authorization") != "Bearer sample":
            self.send_error(401)
        else:
            self.send_response(200)
            self.end_headers()
            self.wfile.write(b'{"data":[{"id":"demo"},{"id":"demo"}]}')

    def do_POST(self):
        body = json.loads(self.rfile.read(int(self.headers["Content-Length"])))
        if self.path != "/v1/chat/completions" or body["messages"][0]["content"] != "Hello":
            self.send_error(400)
            return
        self.send_response(200)
        self.end_headers()
        self.wfile.write(json.dumps({"choices":[{"message":{"content":"你好"}}]}).encode())


class Tests(unittest.TestCase):
    def test_urls(self):
        self.assertEqual(address("https://example.org"), "https://example.org/v1")
        self.assertEqual(address("https://example.org/custom/chat/completions"), "https://example.org/custom")
        for url in ("http://example.org", "https://a:b@example.org", "https://example.org/?token=1"):
            with self.assertRaises(ValueError):
                address(url)

    def test_chat(self):
        with HTTPServer(("127.0.0.1", 0), Mock) as server:
            threading.Thread(target=server.serve_forever, daemon=True).start()
            base = f"http://127.0.0.1:{server.server_port}"
            prefs = dict(endpoint=base, model="demo")
            try:
                self.assertEqual(call(prefs,"sample"), ["demo"])
                self.assertEqual(call(prefs,"sample","Hello"), "你好")
                with self.assertRaisesRegex(RuntimeError, "401"):
                    call(prefs, "")
                with self.assertRaisesRegex(RuntimeError, "302"):
                    call(dict(endpoint=base+"/redirect"), "sample")
            finally:
                server.shutdown()


if __name__ == "__main__":
    unittest.main()

