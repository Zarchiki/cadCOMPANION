"""Unit tests for Stage 3-5 Shared HTTP MCP server guards, leases, and PDF readback."""
from pathlib import Path
import sys
from tempfile import TemporaryDirectory
import unittest

from PIL import Image, ImageDraw

ROOT = Path(__file__).resolve().parents[1]
if str(ROOT) not in sys.path:
    sys.path.insert(0, str(ROOT))

import shared_http_server  # noqa: E402


class Stages345SharedHttpTests(unittest.TestCase):
    def test_refuses_stage3_without_allowed_dir(self):
        with self.assertRaises(ValueError):
            shared_http_server.build_app(token="t", max_stage=3, allowed_output_dir="")

    def test_refuses_master_or_approved_dir(self):
        with TemporaryDirectory() as td:
            with self.assertRaises(ValueError):
                shared_http_server.validate_disposable_dir(str(Path(td) / "Master" / "out"))
            with self.assertRaises(ValueError):
                shared_http_server.validate_disposable_dir(str(Path(td) / "Approved" / "out"))

    def test_single_writer_lease_contention_and_release(self):
        mgr = shared_http_server.WriteLeaseManager()
        a = mgr.acquire("antigravity", ttl_sec=60)
        self.assertTrue(a["granted"])
        b = mgr.acquire("codex", ttl_sec=60)
        self.assertFalse(b["granted"])
        self.assertEqual(b["status"], "LEASE_HELD")
        self.assertEqual(b["holder"], "antigravity")

        a2 = mgr.acquire("antigravity", ttl_sec=90)
        self.assertTrue(a2["granted"])
        self.assertEqual(a2["lease_id"], a["lease_id"])

        rel = mgr.release(a["lease_id"], "antigravity")
        self.assertTrue(rel["released"])
        b2 = mgr.acquire("codex", ttl_sec=60)
        self.assertTrue(b2["granted"])

    def test_disposable_path_guard(self):
        with TemporaryDirectory() as td:
            td_p = Path(td)
            allowed = td_p / "unit_test_disposable"
            allowed.mkdir(parents=True, exist_ok=True)
            good = shared_http_server.validate_disposable_path(str(allowed / "copy1.dwg"), allowed, ".dwg")
            self.assertEqual(good.name, "copy1.dwg")

            for bad in (
                str(td_p / "outside.dwg"),
                str(allowed / ".." / "escape.dwg"),
                str(allowed / "wrong.dxf"),
                str(allowed / "Master" / "copy.dwg"),
            ):
                with self.assertRaises(ValueError):
                    shared_http_server.validate_disposable_path(bad, allowed, ".dwg")

    def test_stage5_tool_registration_by_max_stage(self):
        with TemporaryDirectory() as td:
            allowed = str(Path(td) / "unit_test_disposable")
            m2, _ = shared_http_server.build_app(token="t", max_stage=2, audit_log=None)
            m3, _ = shared_http_server.build_app(token="t", max_stage=3, allowed_output_dir=allowed, audit_log=None)
            m4, _ = shared_http_server.build_app(token="t", max_stage=4, allowed_output_dir=allowed, audit_log=None)
            m5, _ = shared_http_server.build_app(token="t", max_stage=5, allowed_output_dir=allowed, audit_log=None)
            self.assertEqual(len(m2._tool_manager.list_tools()), 2)
            self.assertEqual(len(m3._tool_manager.list_tools()), 6)
            self.assertEqual(len(m4._tool_manager.list_tools()), 7)
            self.assertEqual(len(m5._tool_manager.list_tools()), 8)

    def test_verify_pdf_readback_nonblank_and_blank(self):
        with TemporaryDirectory() as td:
            td_p = Path(td)
            drawn_pdf = td_p / "drawn.pdf"
            blank_pdf = td_p / "blank.pdf"

            img1 = Image.new("RGB", (400, 300), "white")
            ImageDraw.Draw(img1).rectangle([40, 40, 360, 260], outline="black", width=4)
            img1.save(drawn_pdf, "PDF")

            img2 = Image.new("RGB", (400, 300), "white")
            img2.save(blank_pdf, "PDF")

            rb1 = shared_http_server.verify_pdf_readback(drawn_pdf, td_p / "drawn.png")
            rb2 = shared_http_server.verify_pdf_readback(blank_pdf, td_p / "blank.png")
            self.assertTrue(rb1["valid_pdf_header"])
            self.assertTrue(rb1["non_blank"])
            self.assertTrue(rb2["valid_pdf_header"])
            self.assertFalse(rb2["non_blank"])


if __name__ == "__main__":
    unittest.main()
