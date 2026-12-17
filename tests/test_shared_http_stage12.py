"""Unit tests for Stage 1-2 Read-Only Shared HTTP MCP server."""
import asyncio
import json
from pathlib import Path
import sys
from tempfile import TemporaryDirectory
import unittest

ROOT = Path(__file__).resolve().parents[1]
if str(ROOT) not in sys.path:
    sys.path.insert(0, str(ROOT))

import connection_worker  # noqa: E402
import shared_http_server  # noqa: E402


class _BadDocuments:
    @property
    def Count(self):
        raise AttributeError("<unknown>.Count")


class _StartTabAcad:
    Version = "25.1s (LMS Tech)"
    Documents = _BadDocuments()


class Stage12SharedHttpTests(unittest.TestCase):
    def test_start_tab_attribute_error_returns_autocad_busy(self):
        res = connection_worker.observe(None, get_active=lambda _prog: _StartTabAcad())
        self.assertEqual(res["status"], "AUTOCAD_BUSY")
        self.assertEqual(res["autocad_version"], "25.1s (LMS Tech)")
        self.assertFalse(res["write_authorized"])

    def test_stage12_exposes_only_readonly_tools(self):
        mcp, _ = shared_http_server.build_app(token="unit-test-token", audit_log=None)
        tools = sorted(t.name for t in mcp._tool_manager.list_tools())
        self.assertEqual(tools, ["connection_status", "drawing_info"])

    def test_refuses_non_loopback_host(self):
        with self.assertRaises(SystemExit):
            shared_http_server.run_shared_http_server(["--host", "0.0.0.0"])

    def test_bearer_auth_middleware_and_audit_log(self):
        async def _inner(scope, receive, send):
            body = b'{"ok":true}'
            await send({
                "type": "http.response.start",
                "status": 200,
                "headers": [(b"content-type", b"application/json"), (b"content-length", str(len(body)).encode("ascii"))],
            })
            await send({"type": "http.response.body", "body": body})

        async def _call(app, auth_header=None):
            headers = []
            if auth_header is not None:
                headers.append((b"authorization", auth_header.encode("latin-1")))
            scope = {"type": "http", "method": "POST", "path": "/mcp", "headers": headers, "client": ("127.0.0.1", 50000)}
            messages = []

            async def _receive():
                return {"type": "http.request", "body": b"{}", "more_body": False}

            async def _send(msg):
                messages.append(msg)

            await app(scope, _receive, _send)
            return messages[0]["status"]

        secret = "super-secret-stage12-token"
        with TemporaryDirectory() as td:
            audit_path = Path(td) / "audit.jsonl"
            mw = shared_http_server.BearerAuthAuditMiddleware(_inner, token=secret, audit_log=audit_path)
            self.assertEqual(asyncio.run(_call(mw, None)), 401)
            self.assertEqual(asyncio.run(_call(mw, "Bearer wrong-token")), 401)
            self.assertEqual(asyncio.run(_call(mw, f"Bearer {secret}")), 200)

            raw = audit_path.read_text(encoding="utf-8")
            self.assertNotIn(secret, raw)
            lines = [json.loads(line) for line in raw.splitlines() if line.strip()]
            self.assertEqual([x["status"] for x in lines], [401, 401, 200])
            self.assertEqual([x["authed"] for x in lines], [False, False, True])


if __name__ == "__main__":
    unittest.main()
