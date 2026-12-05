#!/usr/bin/env python3
"""Shared word lists for dictee.dyob.ca (standard library only).

POST /api/listes          {"semaine": "2026-11-30", "texte": "..."}  ->  {"code": "K7Q2MXA"}
GET  /api/listes/<code>   ->  {"semaine": ..., "texte": ..., "cree": ...}
GET  /api/health          ->  ok

There are no accounts. A saved list never changes: the code is derived from the content, so saving the
same list twice gives the same code, and an edited list gets a new code. Lists are only reachable by
their code (there is no listing), so nothing posted here is shown to anyone who was not given the link.
nginx (nginx-dictee.conf) proxies /api/ here and rate-limits it.
"""
import hashlib
import json
import os
import re
import sys
from datetime import datetime, timezone
from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer

STORE = os.environ.get("STATE_DIRECTORY", "/var/lib/dictee-listes")
PORT = int(os.environ.get("PORT", "8091"))
MAX_TEXT = 8000          # characters; a weekly list is a few hundred
MAX_LISTS = 20000        # refuse new lists past this (about 200 MB at worst)
ALPHABET = "23456789ABCDEFGHJKMNPQRSTUVWXYZ"  # no 0/O, 1/I/L: easy to read out loud
CODE_LEN = 7
CODE_RE = re.compile(r"^[%s]{%d}$" % (ALPHABET, CODE_LEN))
WEEK_RE = re.compile(r"^\d{4}-\d{2}-\d{2}$")


def make_code(semaine: str, texte: str) -> str:
    digest = hashlib.sha256((semaine + "\n" + texte).encode("utf-8")).digest()
    n = int.from_bytes(digest, "big")
    out = []
    for _ in range(CODE_LEN):
        n, r = divmod(n, len(ALPHABET))
        out.append(ALPHABET[r])
    return "".join(out)


class Handler(BaseHTTPRequestHandler):
    server_version = "dictee-listes"

    def log_message(self, fmt, *args):
        sys.stderr.write("%s %s\n" % (self.command, fmt % args))

    def send_json(self, status: int, body: dict) -> None:
        data = json.dumps(body, ensure_ascii=False).encode("utf-8")
        self.send_response(status)
        self.send_header("Content-Type", "application/json; charset=utf-8")
        self.send_header("Content-Length", str(len(data)))
        self.send_header("Cache-Control", "no-store")
        self.end_headers()
        self.wfile.write(data)

    def do_GET(self):
        if self.path == "/api/health":
            return self.send_json(200, {"ok": True})
        m = re.match(r"^/api/listes/([A-Za-z0-9]+)$", self.path)
        if not m:
            return self.send_json(404, {"erreur": "introuvable"})
        code = m.group(1).upper()
        path = os.path.join(STORE, code + ".json")
        if not CODE_RE.match(code) or not os.path.exists(path):
            return self.send_json(404, {"erreur": "introuvable"})
        with open(path, encoding="utf-8") as f:
            return self.send_json(200, json.load(f))

    def do_POST(self):
        if self.path != "/api/listes":
            return self.send_json(404, {"erreur": "introuvable"})
        try:
            length = int(self.headers.get("Content-Length", "0"))
            if length <= 0 or length > MAX_TEXT * 4 + 200:
                return self.send_json(413, {"erreur": "liste trop longue"})
            body = json.loads(self.rfile.read(length).decode("utf-8"))
            semaine = str(body.get("semaine", ""))
            texte = str(body.get("texte", "")).replace("\r\n", "\n")
        except (ValueError, UnicodeDecodeError, AttributeError):
            return self.send_json(400, {"erreur": "requête invalide"})
        if not WEEK_RE.match(semaine):
            return self.send_json(400, {"erreur": "semaine invalide"})
        try:
            datetime.strptime(semaine, "%Y-%m-%d")
        except ValueError:
            return self.send_json(400, {"erreur": "semaine invalide"})
        if not texte.strip() or len(texte) > MAX_TEXT:
            return self.send_json(400, {"erreur": "liste vide ou trop longue"})

        code = make_code(semaine, texte)
        path = os.path.join(STORE, code + ".json")
        if not os.path.exists(path):
            if len(os.listdir(STORE)) >= MAX_LISTS:
                return self.send_json(507, {"erreur": "plus de place"})
            record = {"semaine": semaine, "texte": texte,
                      "cree": datetime.now(timezone.utc).strftime("%Y-%m-%dT%H:%M:%SZ")}
            tmp = path + ".tmp"
            with open(tmp, "w", encoding="utf-8") as f:
                json.dump(record, f, ensure_ascii=False)
            os.replace(tmp, path)
        return self.send_json(200, {"code": code})


if __name__ == "__main__":
    os.makedirs(STORE, exist_ok=True)
    ThreadingHTTPServer(("127.0.0.1", PORT), Handler).serve_forever()
