"""Load the English demo projects into a running Proposal Manager instance through its API.

Additive and idempotent: projects whose name already exists are skipped, nothing is deleted or reset.

Usage (password from the environment, never on the command line):
    DEMO_PASSWORD=... python demo/load-demo.py https://<app>.azurewebsites.net
    python demo/load-demo.py http://localhost:5080          # local, no password gate

Projects marked analyze=True get the AI analysis started (drafts, readiness, expert questions);
the others are left as 'new' so a user can upload more files and press Analyse themselves.
"""
import json
import mimetypes
import os
import sys
import time
import urllib.error
import urllib.request
import uuid
from http.cookiejar import CookieJar
from pathlib import Path

HERE = Path(__file__).resolve().parent
OWNER = "Bid owner"

PROJECTS = [
    {
        "name": "MoLo Connect – customer portal",
        "customer": "Moravia Logistics a.s.",
        "deadline": "2026-12-04",
        "files": ["rfp/rfp-moravia-logistics.md", "rfp/annex-a-requirements-and-issues.xlsx"],
        "analyze": True,
    },
    {
        "name": "ClaimSight – claims data platform & AI assistant",
        "customer": "Kestrel Mutual Insurance AG",
        "deadline": "2026-12-18",
        "files": ["rfp/rfp-kestrel-mutual.md"],
        "analyze": True,
    },
    {
        "name": "Project Keystone – IBM i ERP support & modernisation",
        "customer": "Granitwerk Foods GmbH",
        "deadline": "2027-01-15",
        "files": ["rfp/rfp-granitwerk-foods.md"],
        "analyze": False,
    },
]

CONTENT_TYPES = {
    ".md": "text/markdown",
    ".xlsx": "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
    ".docx": "application/vnd.openxmlformats-officedocument.wordprocessingml.document",
    ".pdf": "application/pdf",
}


class Api:
    def __init__(self, base: str):
        self.base = base.rstrip("/") + "/api"
        self.http = urllib.request.build_opener(urllib.request.HTTPCookieProcessor(CookieJar()))

    def call(self, method, path, body=None, headers=None, timeout=180):
        # Serverless Azure SQL fails the first queries while it resumes from auto-pause: retry reads on 5xx.
        attempts = 6 if method == "GET" else 1
        for attempt in range(attempts):
            req = urllib.request.Request(self.base + path, data=body, method=method, headers=headers or {})
            try:
                with self.http.open(req, timeout=timeout) as r:
                    raw = r.read()
                    return r.status, (json.loads(raw) if raw else None)
            except urllib.error.HTTPError as e:
                result = e.code, e.read().decode("utf-8", "replace")
                if e.code < 500 or attempt == attempts - 1:
                    return result
                time.sleep(10)

    def json(self, method, path, payload=None):
        body = None if payload is None else json.dumps(payload).encode()
        return self.call(method, path, body, {"Content-Type": "application/json"})

    def upload(self, path, file: Path, uploaded_by: str):
        boundary = uuid.uuid4().hex
        ctype = CONTENT_TYPES.get(file.suffix.lower()) or mimetypes.guess_type(file.name)[0] or "application/octet-stream"
        parts = [
            f'--{boundary}\r\nContent-Disposition: form-data; name="uploadedBy"\r\n\r\n{uploaded_by}\r\n'.encode(),
            f'--{boundary}\r\nContent-Disposition: form-data; name="file"; filename="{file.name}"\r\n'
            f"Content-Type: {ctype}\r\n\r\n".encode() + file.read_bytes() + b"\r\n",
            f"--{boundary}--\r\n".encode(),
        ]
        return self.call("POST", path, b"".join(parts), {"Content-Type": f"multipart/form-data; boundary={boundary}"})


def main():
    if len(sys.argv) != 2:
        sys.exit(__doc__)
    api = Api(sys.argv[1])

    status, _ = api.json("GET", "/projects")
    if status == 401:
        password = os.environ.get("DEMO_PASSWORD")
        if not password:
            sys.exit("The instance needs a password: set DEMO_PASSWORD.")
        status, body = api.json("POST", "/auth/login", {"password": password})
        if status not in (200, 204):
            sys.exit(f"Sign-in failed: {status} {body}")
    status, existing = api.json("GET", "/projects")
    if status != 200:
        sys.exit(f"Cannot list projects: {status} {existing}")
    names = {p["name"] for p in existing}

    started = []
    for spec in PROJECTS:
        if spec["name"] in names:
            print(f"skip   {spec['name']} (already there)")
            continue
        status, project = api.json("POST", "/projects", {
            "name": spec["name"], "customer": spec["customer"], "deadline": spec["deadline"], "ownerName": OWNER,
        })
        if status != 200:
            sys.exit(f"Create failed for {spec['name']}: {status} {project}")
        pid = project["id"]
        for rel in spec["files"]:
            status, body = api.upload(f"/projects/{pid}/files", HERE / rel, OWNER)
            if status != 200:
                sys.exit(f"Upload of {rel} failed: {status} {body}")
            pages = body.get("pageCount") if isinstance(body, dict) else None
            print(f"       uploaded {rel}" + (f" ({pages} pages)" if pages else ""))
        print(f"create #{pid} {spec['name']}")
        if spec["analyze"]:
            status, body = api.json("POST", f"/projects/{pid}/analyze")
            print(f"       analysis: {status} {body}")
            started.append((pid, spec["name"]))

    # Wait for the analyses to finish so the demo data is complete when the script ends.
    deadline = time.time() + 20 * 60
    pending = dict(started)
    while pending and time.time() < deadline:
        time.sleep(15)
        for pid in list(pending):
            status, detail = api.json("GET", f"/projects/{pid}")
            state = detail["project"]["status"] if status == 200 else f"HTTP {status}"
            if state in ("analyzed", "failed"):
                print(f"done   #{pid} {pending.pop(pid)}: {state}")
    for pid, name in pending.items():
        print(f"still running after 20 min: #{pid} {name}")


if __name__ == "__main__":
    main()
