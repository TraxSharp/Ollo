#!/usr/bin/env python3
# ---------------------------------------------------------------------------
# A stand-in for the Ollo app, for ops/test/ops-test.sh: just enough of its HTTP side for one run of the sync job.
#   python3 fake-app.py <port> <mode>
#     honest  answers POST /identity with HMAC-SHA256(FAKE_KEY, "ollo-identity:" + nonce), as the app does
#     wrong   answers it with a proof made from another key (something else listening on the app's port)
#     none    has no /identity (404)
# Every request is written to FAKE_LOG as "<method> <path> key=<yes|no>", so a test can tell whether the sync key
# was ever sent. Each upload is answered FAKE_PUT_STATUS (default 204). It offers one note (FAKE_NOTE: a file, served as notes/<its meeting>), asks for one sync (request
# id FAKE_REQUEST), and takes every move it is sent.
# ---------------------------------------------------------------------------
import base64
import hashlib
import hmac
import json
import os
import re
import sys
from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer

PORT, MODE = int(sys.argv[1]), sys.argv[2]
KEY = os.environ.get("FAKE_KEY", "")
LOG = os.environ["FAKE_LOG"]
NOTE = os.environ.get("FAKE_NOTE", "")
MEETING = os.environ.get("FAKE_MEETING", "0" * 64)
REQUEST = os.environ.get("FAKE_REQUEST", "")


def b64url(data):
    return base64.urlsafe_b64encode(data).rstrip(b"=").decode()


def proof(key, nonce):
    return b64url(hmac.new(key.encode(), ("ollo-identity:" + nonce).encode(), hashlib.sha256).digest())


class App(BaseHTTPRequestHandler):
    def log_message(self, *args):
        pass

    def record(self):
        with open(LOG, "a") as f:
            f.write(f"{self.command} {self.path} key={'yes' if self.headers.get('X-Api-Key') else 'no'}\n")

    def body(self):
        return self.rfile.read(int(self.headers.get("Content-Length") or 0))

    def send(self, code, payload=b"", kind="application/json"):
        self.send_response(code)
        self.send_header("Content-Type", kind)
        self.send_header("Content-Length", str(len(payload)))
        self.end_headers()
        self.wfile.write(payload)

    def do_GET(self):
        self.record()
        if self.path == "/sync/state":
            self.send(200, json.dumps({"outbox": "1", "request": REQUEST, "autosync": "off"}).encode())
        elif self.path == f"/notes/{MEETING}" and NOTE:
            with open(NOTE, "rb") as f:
                self.send(200, f.read(), "text/markdown")
        else:
            self.send(404)

    def do_PUT(self):
        self.record()
        self.body()
        self.send(int(os.environ.get("FAKE_PUT_STATUS", "204")))

    def do_POST(self):
        self.record()
        body = self.body()
        if self.path == "/identity":
            if MODE == "none":
                return self.send(404)
            nonce = json.loads(body).get("nonce", "")
            if not re.fullmatch(r"[A-Za-z0-9_-]{43}", nonce):
                return self.send(400)
            key = KEY if MODE == "honest" else "someone-else-entirely-0123456789abcdef"
            return self.send(200, json.dumps({"proof": proof(key, nonce)}).encode())
        if self.path != "/trax/graphql":
            return self.send(404)
        query = json.loads(body).get("query", "")
        if "pendingNotes" in query:
            notes = []
            if NOTE:
                with open(NOTE, "rb") as f:
                    digest = hashlib.sha256(f.read()).hexdigest()
                notes = [{"sha256": MEETING, "version": 1, "hash": digest, "fileName": "Board pay review.md"}]
            data = {"discover": {"meetings": {"pendingNotes": {"notes": notes}}}}
        elif "withdrawnNotes" in query:
            data = {"discover": {"meetings": {"withdrawnNotes": {"notes": []}}}}
        else:
            field = re.search(r"dispatch\s*\{\s*(\w+)", query)
            name = field.group(1) if field else "unknown"
            # A recording is answered as one the app already has, so the job is done with it at once.
            output = {"state": "Transcribed", "problem": "DUPLICATE"} if name == "announceMeeting" else {"state": "Idle", "problem": None}
            data = {"dispatch": {name: {"output": output}}}
        self.send(200, json.dumps({"data": data}).encode())


ThreadingHTTPServer(("127.0.0.1", PORT), App).serve_forever()
