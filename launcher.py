"""Run the calculator locally and save its data in Documents automatically."""

import argparse
import hashlib
import json
import os
from pathlib import Path
import sys
import tempfile
import threading
import webbrowser
from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer
from urllib.parse import urlsplit


DATA_NAME = "interest-calculator-data.json"
INITIAL_DATA = {
    "version": 1,
    "register": {"next": 1, "notes": [], "deleted": []},
    "company": {"name": "", "address": "", "gst": "", "mobile": "", "email": "", "logo": ""},
}
ROOT = Path(getattr(sys, "_MEIPASS", Path(__file__).resolve().parent))


def etag(contents):
    return '"' + hashlib.sha256(contents).hexdigest() + '"'


def validate(data):
    if not isinstance(data, dict) or data.get("version") != 1:
        raise ValueError("Invalid data version")
    register, company = data.get("register"), data.get("company")
    if not isinstance(register, dict) or not isinstance(company, dict):
        raise ValueError("Missing register or company")
    if not isinstance(register.get("next"), int) or register["next"] < 1:
        raise ValueError("Invalid next PDN number")
    if not isinstance(register.get("notes"), list) or not isinstance(register.get("deleted"), list):
        raise ValueError("Invalid PDN list")
    if any(not isinstance(company.get(key), str) for key in INITIAL_DATA["company"]):
        raise ValueError("Invalid company details")


def create_server(data_dir, port):
    data_dir.mkdir(parents=True, exist_ok=True)
    data_path = data_dir / DATA_NAME
    if not data_path.exists():
        data_path.write_text(json.dumps(INITIAL_DATA, indent=2), encoding="utf-8")
    validate(json.loads(data_path.read_text(encoding="utf-8")))
    lock = threading.Lock()

    class Handler(BaseHTTPRequestHandler):
        def respond(self, code, body=b"", content_type="application/json", revision=None):
            self.send_response(code)
            self.send_header("Content-Type", content_type)
            self.send_header("Cache-Control", "no-store")
            self.send_header("Content-Length", str(len(body)))
            if revision:
                self.send_header("ETag", revision)
            self.end_headers()
            self.wfile.write(body)

        def trusted_origin(self):
            origin = self.headers.get("Origin")
            return not origin or origin == f"http://127.0.0.1:{self.server.server_port}"

        def do_GET(self):
            path = urlsplit(self.path).path
            if path == "/api/data":
                with lock:
                    contents = data_path.read_bytes()
                body = json.dumps({"data": json.loads(contents), "path": str(data_path)}).encode()
                self.respond(200, body, revision=etag(contents))
                return
            static = {"/": (ROOT / "index.html", "text/html; charset=utf-8"),
                      "/index.html": (ROOT / "index.html", "text/html; charset=utf-8"),
                      "/assets/logo.svg": (ROOT / "assets" / "logo.svg", "image/svg+xml")}
            if path not in static:
                self.respond(404)
                return
            file_path, mime = static[path]
            self.respond(200, file_path.read_bytes(), mime)

        def do_PUT(self):
            if self.path != "/api/data" or not self.trusted_origin():
                self.respond(403)
                return
            try:
                size = int(self.headers.get("Content-Length", "0"))
                if not 0 < size <= 25_000_000:
                    raise ValueError("Data file is too large")
                data = json.loads(self.rfile.read(size))
                validate(data)
                contents = json.dumps(data, ensure_ascii=False, indent=2).encode("utf-8")
            except (ValueError, UnicodeError):
                self.respond(400)
                return
            with lock:
                if self.headers.get("If-Match") != etag(data_path.read_bytes()):
                    self.respond(409)
                    return
                temp_path = None
                try:
                    with tempfile.NamedTemporaryFile(mode="wb", dir=data_dir, delete=False) as temp:
                        temp.write(contents)
                        temp_path = Path(temp.name)
                    os.replace(temp_path, data_path)
                finally:
                    if temp_path and temp_path.exists():
                        temp_path.unlink()
            self.respond(200, b"{}", revision=etag(contents))

        def do_POST(self):
            if self.path != "/api/open-folder" or not self.trusted_origin():
                self.respond(403)
                return
            if sys.platform == "win32":
                os.startfile(str(data_dir))
            self.respond(204)

        def log_message(self, format, *args):
            if not str(args[1] if len(args) > 1 else "").startswith("2"):
                super().log_message(format, *args)

    return ThreadingHTTPServer(("127.0.0.1", port), Handler), data_path


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--data-dir", type=Path, default=Path.home() / "Documents" / "Interest Calculator Data")
    parser.add_argument("--port", type=int, default=0)
    parser.add_argument("--no-browser", action="store_true")
    args = parser.parse_args()
    server, data_path = create_server(args.data_dir, args.port)
    url = f"http://127.0.0.1:{server.server_port}/?localapp=1"
    print(f"Interest Calculator: {url}\nData file: {data_path}\nKeep this window open while using the calculator.", flush=True)
    if not args.no_browser:
        webbrowser.open(url)
    try:
        server.serve_forever()
    except KeyboardInterrupt:
        pass
    finally:
        server.server_close()


if __name__ == "__main__":
    main()
