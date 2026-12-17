"""Shared HTTP MCP server for cadCOMPANION (Stages 1-5, default Stage 2 Read-Only)."""
import argparse
from datetime import datetime, timezone
import hashlib
import json
import os
from pathlib import Path
import queue
import secrets
import tempfile
import threading
import time
from typing import Any, Dict, List, Optional

from mcp.server.fastmcp import FastMCP
import pythoncom
import pywintypes
import uvicorn
import win32com.client

import connection_worker

DEFAULT_TOKEN_FILE = Path(os.environ.get("CADCOMPANION_SHARED_TOKEN_FILE") or (Path(tempfile.gettempdir()) / "cadcompanion_shared_ro.token"))
DEFAULT_AUDIT_LOG = Path(os.environ.get("CADCOMPANION_SHARED_AUDIT_LOG") or (Path(tempfile.gettempdir()) / "cadcompanion_shared_ro_audit.jsonl"))
PROGIDS = ("AutoCAD.Application.25.1", "AutoCAD.Application.25", "AutoCAD.Application")
FORBIDDEN_DIR_SEGMENTS = {"master", "approved", "final", "release"}
KNOWN_UNITS = {0: "unitless", 1: "in", 2: "ft", 4: "mm", 5: "cm", 6: "m"}
ALLOWED_STAGE4_OPS = {"ensure_layer", "draw_line", "draw_polyline", "draw_circle", "draw_text"}


def file_sha256(path: Path) -> str:
    h = hashlib.sha256()
    with path.open("rb") as fh:
        for chunk in iter(lambda: fh.read(65536), b""):
            h.update(chunk)
    return h.hexdigest()


def _has_reparse_point(path: Path) -> bool:
    cur = path
    while True:
        if cur.exists() and (cur.is_symlink() or bool(os.lstat(cur).st_file_attributes & 0x400)):
            return True
        if cur.parent == cur:
            return False
        cur = cur.parent


def validate_disposable_dir(raw_dir: str) -> Path:
    cleaned = str(raw_dir or "").strip()
    if not cleaned:
        raise ValueError("--allowed-output-dir is required for max_stage >= 3")
    p = Path(cleaned)
    if not p.is_absolute() or ".." in p.parts:
        raise ValueError("allowed_output_dir must be an absolute path without '..'")
    if any(part.casefold() in FORBIDDEN_DIR_SEGMENTS for part in p.parts):
        raise ValueError("allowed_output_dir cannot contain Master/Approved/Final/Release segments")
    if p.exists() and _has_reparse_point(p):
        raise ValueError("allowed_output_dir cannot be or reside under a symlink/reparse point")
    p.mkdir(parents=True, exist_ok=True)
    return p.resolve()


def validate_disposable_path(
    raw_path: str,
    allowed_dir: Path,
    ext: str,
    must_exist: bool = False,
    must_not_exist: bool = False,
) -> Path:
    cleaned = str(raw_path or "").strip()
    if not cleaned:
        raise ValueError("target path cannot be empty")
    p = Path(cleaned)
    if not p.is_absolute() or ".." in p.parts:
        raise ValueError("target path must be an absolute path without '..'")
    if p.suffix.lower() != ext.lower():
        raise ValueError(f"target path must end with {ext}")
    if any(part.casefold() in FORBIDDEN_DIR_SEGMENTS for part in p.parts):
        raise ValueError("target path cannot contain Master/Approved/Final/Release segments")
    if _has_reparse_point(allowed_dir) or (p.parent.exists() and _has_reparse_point(p.parent)):
        raise ValueError("symlinks/reparse points are not permitted")
    resolved_dir = allowed_dir.resolve()
    resolved_target = (p.parent.resolve() / p.name) if p.parent.exists() else Path(os.path.abspath(str(p)))
    if not resolved_target.is_relative_to(resolved_dir):
        raise ValueError(f"target path must stay inside {resolved_dir}")
    if must_exist and not resolved_target.is_file():
        raise FileNotFoundError(f"target file does not exist: {resolved_target}")
    if must_not_exist and resolved_target.exists():
        raise FileExistsError(f"destination already exists: {resolved_target}")
    return resolved_target


class WriteLeaseManager:
    """Single-writer lease for Stage 3-5 operations."""

    def __init__(self) -> None:
        self._lock = threading.Lock()
        self._lease_id: Optional[str] = None
        self._holder: Optional[str] = None
        self._expires_at: float = 0.0

    def _clear_if_expired(self, now: float) -> None:
        if self._lease_id is not None and now >= self._expires_at:
            self._lease_id = None
            self._holder = None
            self._expires_at = 0.0

    def acquire(self, client_id: str, ttl_sec: int = 120) -> Dict[str, Any]:
        cid = str(client_id or "").strip()
        if not cid:
            return {"status": "INVALID_CLIENT_ID", "granted": False}
        ttl = max(10, min(600, int(ttl_sec)))
        now = time.monotonic()
        with self._lock:
            self._clear_if_expired(now)
            if self._lease_id is not None and self._holder != cid:
                return {
                    "status": "LEASE_HELD",
                    "granted": False,
                    "holder": self._holder,
                    "expires_in_sec": round(max(0.0, self._expires_at - now), 1),
                }
            if self._lease_id is None:
                self._lease_id = secrets.token_hex(12)
                self._holder = cid
            self._expires_at = now + ttl
            return {
                "status": "LEASE_GRANTED",
                "granted": True,
                "lease_id": self._lease_id,
                "holder": self._holder,
                "expires_in_sec": ttl,
            }

    def release(self, lease_id: str, client_id: str) -> Dict[str, Any]:
        now = time.monotonic()
        with self._lock:
            self._clear_if_expired(now)
            if self._lease_id is None:
                return {"status": "NO_ACTIVE_LEASE", "released": False}
            if self._lease_id != lease_id or self._holder != client_id:
                return {"status": "LEASE_MISMATCH", "released": False, "holder": self._holder}
            self._lease_id = None
            self._holder = None
            self._expires_at = 0.0
            return {"status": "LEASE_RELEASED", "released": True}

    def verify(self, lease_id: str, client_id: str) -> Optional[Dict[str, Any]]:
        now = time.monotonic()
        with self._lock:
            self._clear_if_expired(now)
            if self._lease_id is None:
                return {"status": "HOLD_NO_WRITE_LEASE", "write_authorized": False}
            if self._lease_id != lease_id or self._holder != client_id:
                return {"status": "HOLD_LEASE_MISMATCH", "holder": self._holder, "write_authorized": False}
            return None

    def status(self) -> Dict[str, Any]:
        now = time.monotonic()
        with self._lock:
            self._clear_if_expired(now)
            return {
                "active": self._lease_id is not None,
                "holder": self._holder,
                "expires_in_sec": round(max(0.0, self._expires_at - now), 1) if self._lease_id else 0.0,
            }


class RegisteredCopyStore:
    """In-memory registry of disposable DWG copies created/verified in this session."""

    def __init__(self) -> None:
        self._lock = threading.Lock()
        self._items: Dict[str, Dict[str, Any]] = {}

    @staticmethod
    def _k(path: Path) -> str:
        return os.path.normcase(os.path.normpath(str(path)))

    def register(self, path: Path, sha256: str, client_id: str, insunits: int) -> None:
        with self._lock:
            self._items[self._k(path)] = {
                "path": str(path),
                "sha256": sha256.lower(),
                "registered_by": client_id,
                "registered_at": datetime.now(timezone.utc).isoformat(),
                "insunits": insunits,
            }

    def get(self, path: Path) -> Optional[Dict[str, Any]]:
        with self._lock:
            rec = self._items.get(self._k(path))
            return dict(rec) if rec else None


class SharedStaComWorker:
    """Serialize all AutoCAD COM calls onto one dedicated STA thread."""

    def __init__(self) -> None:
        self._q: queue.Queue = queue.Queue(maxsize=8)
        self._closed = threading.Event()
        self._com_lock = threading.RLock()
        self._thread = threading.Thread(target=self._serve, name="cadcompanion-shared-sta", daemon=True)
        self._thread.start()

    @property
    def com_lock(self) -> threading.RLock:
        return self._com_lock

    def _serve(self) -> None:
        initialized = False
        try:
            pythoncom.CoInitializeEx(pythoncom.COINIT_APARTMENTTHREADED)
            initialized = True
        except pywintypes.com_error:
            pass
        try:
            while not self._closed.is_set():
                try:
                    fn, done, box = self._q.get(timeout=0.10)
                except queue.Empty:
                    if initialized:
                        pythoncom.PumpWaitingMessages()
                    continue
                try:
                    box.append(("ok", fn() if initialized else {"status": "COM_WORKER_INIT_FAILED"}))
                except Exception as exc:  # noqa: BLE001
                    box.append(("err", f"{type(exc).__name__}: {exc}"))
                finally:
                    done.set()
        finally:
            if initialized:
                pythoncom.CoUninitialize()

    def run(self, fn, timeout: float = 15.0) -> Any:
        done = threading.Event()
        box = []
        self._q.put((fn, done, box), timeout=1.0)
        if not done.wait(timeout=timeout):
            raise TimeoutError("Shared STA COM worker timed out")
        kind, payload = box[0]
        if kind == "err":
            raise RuntimeError(payload)
        return payload


_STA_WORKER: Optional[SharedStaComWorker] = None
_STA_LOCK = threading.Lock()


def _get_sta_worker() -> SharedStaComWorker:
    global _STA_WORKER
    with _STA_LOCK:
        if _STA_WORKER is None:
            _STA_WORKER = SharedStaComWorker()
        return _STA_WORKER


def _attach_active_acad():
    attempted = []
    for prog in PROGIDS:
        try:
            return win32com.client.GetActiveObject(prog), attempted, None
        except pywintypes.com_error as exc:
            code = exc.hresult & 0xFFFFFFFF
            attempted.append({"progid": prog, "hresult": f"0x{code:08X}"})
            if code in connection_worker.ABSENT:
                continue
            if code in connection_worker.BUSY:
                return None, attempted, "AUTOCAD_BUSY"
            if code in connection_worker.DISCONNECTED:
                return None, attempted, "COM_DISCONNECTED"
            return None, attempted, "COM_UNAVAILABLE"
    return None, attempted, "COM_NOT_REGISTERED"


def _pt3d(x: float, y: float, z: float = 0.0) -> win32com.client.VARIANT:
    return win32com.client.VARIANT(pythoncom.VT_ARRAY | pythoncom.VT_R8, [float(x), float(y), float(z)])


def _pt2d_flat(points: List[List[float]]) -> win32com.client.VARIANT:
    flat: List[float] = []
    for pt in points:
        flat.extend([float(pt[0]), float(pt[1])])
    return win32com.client.VARIANT(pythoncom.VT_ARRAY | pythoncom.VT_R8, flat)


def _probe_connection_sta(expected_full_path: Optional[str], mode: str, com_lock: threading.RLock, max_stage: int) -> Dict[str, Any]:
    tid = threading.get_ident()
    stage_label = "STAGE_1_2_READ_ONLY" if max_stage <= 2 else f"STAGE_1_{max_stage}_SHARED"
    if mode not in connection_worker.READ_PROFILES:
        return {**connection_worker.report("INVALID_MODE"), "read_only_server": max_stage <= 2, "stage": stage_label, "sta_thread_id": tid}
    if expected_full_path is not None and (
        not isinstance(expected_full_path, str)
        or not os.path.isabs(expected_full_path)
        or os.path.splitext(expected_full_path)[1].lower() != ".dwg"
    ):
        return {**connection_worker.report("INVALID_EXPECTED_PATH"), "read_only_server": max_stage <= 2, "stage": stage_label, "sta_thread_id": tid}

    _, total_timeout = connection_worker.READ_PROFILES[mode]
    deadline = time.monotonic() + total_timeout
    cancelled = threading.Event()
    res = connection_worker.rollout(
        expected_full_path,
        mode,
        probe=lambda p: connection_worker._with_connection_context(connection_worker.observe(p)),
        lock=com_lock,
        deadline=deadline,
        cancelled=cancelled,
    )
    return {**res, "read_only_server": max_stage <= 2, "stage": stage_label, "sta_thread_id": tid}


def _read_drawing_info_sta(com_lock: threading.RLock, max_stage: int) -> Dict[str, Any]:
    tid = threading.get_ident()
    stage_label = "STAGE_1_2_READ_ONLY" if max_stage <= 2 else f"STAGE_1_{max_stage}_SHARED"
    base = {"backend": "live_com", "read_only_server": max_stage <= 2, "stage": stage_label, "sta_thread_id": tid}
    with com_lock:
        acad, attempted, err_status = _attach_active_acad()
        if acad is None:
            return {**base, "error": err_status, "probes": attempted}
        version = str(acad.Version)
        try:
            doc_count = int(acad.Documents.Count)
        except (AttributeError, pywintypes.com_error) as exc:
            return {**base, "error": "AUTOCAD_BUSY", "autocad_version": version, "detail": f"{type(exc).__name__}: {exc}"}
        if doc_count == 0:
            return {**base, "error": "NO_ACTIVE_DRAWING", "autocad_version": version}
        doc = acad.ActiveDocument
        insunits = int(doc.GetVariable("INSUNITS"))
        return {
            **base,
            "name": str(doc.Name),
            "full_path": str(doc.FullName or ""),
            "saved": bool(doc.Saved),
            "insunits": insunits,
            "units": KNOWN_UNITS.get(insunits, str(insunits)),
            "entity_count": int(doc.ModelSpace.Count),
            "layer_count": int(doc.Layers.Count),
            "block_count": int(doc.Blocks.Count),
            "version": version,
        }


def _save_as_registered_sta(
    com_lock: threading.RLock,
    target_dwg: Path,
    client_id: str,
    set_units_mm: bool,
    allow_units_mismatch: bool,
    registry: RegisteredCopyStore,
) -> Dict[str, Any]:
    tid = threading.get_ident()
    with com_lock:
        acad, attempted, err_status = _attach_active_acad()
        if acad is None:
            return {"status": err_status, "probes": attempted, "sta_thread_id": tid}
        try:
            if int(acad.Documents.Count) == 0:
                return {"status": "NO_ACTIVE_DRAWING", "sta_thread_id": tid}
        except (AttributeError, pywintypes.com_error) as exc:
            return {"status": "AUTOCAD_BUSY", "detail": str(exc), "sta_thread_id": tid}
        doc = acad.ActiveDocument
        if int(doc.GetVariable("CMDACTIVE")) != 0:
            return {"status": "AUTOCAD_BUSY", "operator_command_active": True, "sta_thread_id": tid}

        if set_units_mm:
            doc.SetVariable("INSUNITS", 4)
        insunits = int(doc.GetVariable("INSUNITS"))
        if insunits != 4 and not allow_units_mismatch:
            return {"status": "HOLD_UNITS_NOT_MM", "insunits": insunits, "units": KNOWN_UNITS.get(insunits), "write_authorized": False, "sta_thread_id": tid}

        old_fd = int(doc.GetVariable("FILEDIA"))
        old_cd = int(doc.GetVariable("CMDDIA"))
        try:
            doc.SetVariable("FILEDIA", 0)
            doc.SetVariable("CMDDIA", 0)
            doc.SaveAs(str(target_dwg))
        finally:
            try:
                doc.SetVariable("FILEDIA", old_fd)
                doc.SetVariable("CMDDIA", old_cd)
            except Exception:
                pass

        written = str(doc.FullName or "")
        if os.path.normcase(os.path.normpath(written)) != os.path.normcase(os.path.normpath(str(target_dwg))):
            return {"status": "SAVE_PATH_MISMATCH", "reported": written, "expected": str(target_dwg), "sta_thread_id": tid}
        size = os.path.getsize(target_dwg)
        if size == 0:
            return {"status": "SAVE_EMPTY_FILE", "path": str(target_dwg), "sta_thread_id": tid}

        digest = file_sha256(target_dwg)
        registry.register(target_dwg, digest, client_id, insunits)
        return {
            "status": "REGISTERED_SAVED",
            "path": str(target_dwg),
            "bytes": size,
            "sha256": digest,
            "insunits": insunits,
            "units": KNOWN_UNITS.get(insunits, str(insunits)),
            "registered": True,
            "sta_thread_id": tid,
        }


def _validate_stage4_ops(operations: List[Dict[str, Any]]) -> Optional[str]:
    if not isinstance(operations, list) or not (1 <= len(operations) <= 200):
        return "operations must be a list of 1..200 items"
    for idx, item in enumerate(operations):
        if not isinstance(item, dict):
            return f"operation[{idx}] must be an object"
        op = item.get("op")
        if op not in ALLOWED_STAGE4_OPS:
            return f"operation[{idx}].op '{op}' is not allowed"
        if op == "ensure_layer" and not str(item.get("name", "")).strip():
            return f"operation[{idx}] ensure_layer requires non-empty name"
        if op == "draw_line" and not all(k in item for k in ("x1", "y1", "x2", "y2")):
            return f"operation[{idx}] draw_line requires x1,y1,x2,y2"
        if op == "draw_polyline" and (not isinstance(item.get("points"), list) or len(item["points"]) < 2):
            return f"operation[{idx}] draw_polyline requires >=2 points"
        if op == "draw_circle" and (not all(k in item for k in ("cx", "cy", "radius")) or float(item["radius"]) <= 0):
            return f"operation[{idx}] draw_circle requires cx,cy,radius>0"
        if op == "draw_text" and (not all(k in item for k in ("text", "x", "y", "height")) or float(item["height"]) <= 0):
            return f"operation[{idx}] draw_text requires text,x,y,height>0"
    return None


def _draw_guarded_batch_sta(
    com_lock: threading.RLock,
    target_dwg: Path,
    expected_sha256: str,
    operations: List[Dict[str, Any]],
    dry_run: bool,
    client_id: str,
    registry: RegisteredCopyStore,
) -> Dict[str, Any]:
    tid = threading.get_ident()
    rec = registry.get(target_dwg)
    if rec is None:
        return {"status": "HOLD_NOT_REGISTERED", "path": str(target_dwg), "write_authorized": False, "sta_thread_id": tid}
    disk_sha = file_sha256(target_dwg)
    if disk_sha != expected_sha256.lower() or disk_sha != rec["sha256"]:
        return {
            "status": "HOLD_HASH_MISMATCH",
            "expected_sha256": expected_sha256.lower(),
            "registered_sha256": rec["sha256"],
            "disk_sha256": disk_sha,
            "write_authorized": False,
            "sta_thread_id": tid,
        }

    with com_lock:
        acad, attempted, err_status = _attach_active_acad()
        if acad is None:
            return {"status": err_status, "probes": attempted, "sta_thread_id": tid}
        doc = acad.ActiveDocument
        active_path = str(doc.FullName or "")
        if os.path.normcase(os.path.normpath(active_path)) != os.path.normcase(os.path.normpath(str(target_dwg))):
            return {"status": "HOLD_ACTIVE_DRAWING_MISMATCH", "active": active_path, "expected": str(target_dwg), "sta_thread_id": tid}
        if int(doc.GetVariable("CMDACTIVE")) != 0:
            return {"status": "AUTOCAD_BUSY", "operator_command_active": True, "sta_thread_id": tid}

        if dry_run:
            return {
                "status": "DRY_RUN_VALID",
                "operation_count": len(operations),
                "verified_path": str(target_dwg),
                "verified_sha256": disk_sha,
                "write_authorized": False,
                "sta_thread_id": tid,
            }

        ms = doc.ModelSpace
        created = []
        for idx, item in enumerate(operations):
            op = item["op"]
            if op == "ensure_layer":
                lname = str(item["name"]).strip()
                lyr = doc.Layers.Add(lname)
                if "color" in item and item["color"] is not None:
                    lyr.Color = int(item["color"])
                created.append({"index": idx, "op": op, "name": lname})
                continue
            if op == "draw_line":
                ent = ms.AddLine(_pt3d(item["x1"], item["y1"]), _pt3d(item["x2"], item["y2"]))
            elif op == "draw_polyline":
                ent = ms.AddLightWeightPolyline(_pt2d_flat(item["points"]))
                ent.Closed = bool(item.get("closed", False))
            elif op == "draw_circle":
                ent = ms.AddCircle(_pt3d(item["cx"], item["cy"]), float(item["radius"]))
            elif op == "draw_text":
                ent = ms.AddText(str(item["text"]), _pt3d(item["x"], item["y"]), float(item["height"]))
            else:
                raise ValueError(f"Unsupported op: {op}")
            if item.get("layer"):
                ent.Layer = str(item["layer"])
            created.append({"index": idx, "op": op, "handle": str(ent.Handle)})

        doc.Regen(1)
        old_fd = int(doc.GetVariable("FILEDIA"))
        old_cd = int(doc.GetVariable("CMDDIA"))
        try:
            doc.SetVariable("FILEDIA", 0)
            doc.SetVariable("CMDDIA", 0)
            doc.Save()
        finally:
            try:
                doc.SetVariable("FILEDIA", old_fd)
                doc.SetVariable("CMDDIA", old_cd)
            except Exception:
                pass

        sha_after = file_sha256(target_dwg)
        insunits = int(doc.GetVariable("INSUNITS"))
        registry.register(target_dwg, sha_after, client_id, insunits)
        return {
            "status": "COMMITTED",
            "created_count": len(created),
            "created": created,
            "entity_count": int(doc.ModelSpace.Count),
            "layer_count": int(doc.Layers.Count),
            "sha256_before": disk_sha,
            "sha256_after": sha_after,
            "sta_thread_id": tid,
        }


def verify_pdf_readback(pdf_path: Path, png_out: Path) -> Dict[str, Any]:
    """Independently inspect a plotted PDF for header, geometry, page size, and non-blank pixels."""
    if not pdf_path.is_file():
        return {"valid_pdf_header": False, "non_blank": False, "error": "PDF_NOT_FOUND"}
    size = pdf_path.stat().st_size
    if size == 0:
        return {"valid_pdf_header": False, "non_blank": False, "pdf_bytes": 0, "error": "PDF_EMPTY"}
    with pdf_path.open("rb") as fh:
        header = fh.read(5)
    if header != b"%PDF-":
        return {"valid_pdf_header": False, "non_blank": False, "pdf_bytes": size, "error": "INVALID_PDF_HEADER"}

    try:
        import pypdf
        import pypdfium2
    except ImportError as exc:
        return {"valid_pdf_header": True, "non_blank": False, "error": "HOLD_MISSING_PDF_DEPS", "detail": str(exc)}

    pdf_sha = file_sha256(pdf_path)
    reader = pypdf.PdfReader(str(pdf_path))
    page_count = len(reader.pages)
    if page_count == 0:
        return {"valid_pdf_header": True, "non_blank": False, "pdf_bytes": size, "pdf_sha256": pdf_sha, "page_count": 0}
    box = reader.pages[0].mediabox
    page1_mm = [round(float(box.width) * 25.4 / 72.0, 1), round(float(box.height) * 25.4 / 72.0, 1)]

    doc = pypdfium2.PdfDocument(str(pdf_path))
    try:
        page = doc[0]
        pil_img = page.render(scale=150.0 / 72.0).to_pil().convert("RGB")
        png_out.parent.mkdir(parents=True, exist_ok=True)
        pil_img.save(str(png_out))
        pixels = pil_img.get_flattened_data() if hasattr(pil_img, "get_flattened_data") else pil_img.getdata()
        total_px = len(pixels)
        non_white = sum(1 for r, g, b in pixels if min(r, g, b) < 245)
        ratio = round(non_white / total_px, 6) if total_px else 0.0
    finally:
        doc.close()

    return {
        "valid_pdf_header": True,
        "pdf_bytes": size,
        "pdf_sha256": pdf_sha,
        "page_count": page_count,
        "page1_mm": page1_mm,
        "non_white_pixel_ratio": ratio,
        "non_blank": ratio > 0.0001,
        "readback_png": str(png_out),
    }


def _plot_pdf_sta(
    com_lock: threading.RLock,
    target_dwg: Path,
    expected_sha256: str,
    output_pdf: Path,
    layout_name: str,
    configure_disposable_pdf_setup: bool,
    registry: RegisteredCopyStore,
) -> Dict[str, Any]:
    tid = threading.get_ident()
    rec = registry.get(target_dwg)
    if rec is None:
        return {"status": "HOLD_NOT_REGISTERED", "path": str(target_dwg), "sta_thread_id": tid}
    disk_sha = file_sha256(target_dwg)
    if disk_sha != expected_sha256.lower() or disk_sha != rec["sha256"]:
        return {"status": "HOLD_HASH_MISMATCH", "disk_sha256": disk_sha, "expected_sha256": expected_sha256.lower(), "sta_thread_id": tid}

    with com_lock:
        acad, attempted, err_status = _attach_active_acad()
        if acad is None:
            return {"status": err_status, "probes": attempted, "sta_thread_id": tid}
        doc = acad.ActiveDocument
        active_path = str(doc.FullName or "")
        if os.path.normcase(os.path.normpath(active_path)) != os.path.normcase(os.path.normpath(str(target_dwg))):
            return {"status": "HOLD_ACTIVE_DRAWING_MISMATCH", "active": active_path, "expected": str(target_dwg), "sta_thread_id": tid}
        if int(doc.GetVariable("CMDACTIVE")) != 0:
            return {"status": "AUTOCAD_BUSY", "operator_command_active": True, "sta_thread_id": tid}

        target_layout = None
        for idx in range(int(doc.Layouts.Count)):
            lyt = doc.Layouts.Item(idx)
            if str(lyt.Name).casefold() == layout_name.strip().casefold():
                target_layout = lyt
                break
        if target_layout is None:
            return {"status": "HOLD_LAYOUT_NOT_FOUND", "layout": layout_name, "sta_thread_id": tid}
        doc.ActiveLayout = target_layout
        layout = doc.ActiveLayout

        old_bg = int(doc.GetVariable("BACKGROUNDPLOT"))
        old_fd = int(doc.GetVariable("FILEDIA"))
        old_cd = int(doc.GetVariable("CMDDIA"))
        try:
            doc.SetVariable("BACKGROUNDPLOT", 0)
            doc.SetVariable("FILEDIA", 0)
            doc.SetVariable("CMDDIA", 0)

            if configure_disposable_pdf_setup:
                layout.ConfigName = "DWG To PDF.pc3"
                layout.RefreshPlotDeviceInfo()
                media_names = list(layout.GetCanonicalMediaNames() or [])
                chosen_media = next(
                    (m for m in media_names if "ISO_full_bleed_A3_(420" in m or "ISO_A3_(420" in m),
                    next((m for m in media_names if "A3" in m), media_names[0] if media_names else ""),
                )
                if chosen_media:
                    layout.CanonicalMediaName = chosen_media
                layout.PlotType = 1  # acExtents
                layout.StandardScale = 0  # acScaleToFit
                layout.CenterPlot = True
                layout.PlotRotation = 0
            else:
                dev = str(layout.ConfigName)
                if not dev.lower().endswith(".pc3") or "pdf" not in dev.lower():
                    return {"status": "HOLD_NO_PDF_PLOTTER", "device": dev, "sta_thread_id": tid}

            device = str(layout.ConfigName)
            media = str(layout.CanonicalMediaName)
            ok = bool(doc.Plot.PlotToFile(str(output_pdf)))
            if not ok:
                return {"status": "PLOT_FAILED", "layout": str(layout.Name), "device": device, "sta_thread_id": tid}
        finally:
            try:
                doc.SetVariable("BACKGROUNDPLOT", old_bg)
                doc.SetVariable("FILEDIA", old_fd)
                doc.SetVariable("CMDDIA", old_cd)
            except Exception:
                pass

    deadline = time.monotonic() + 5.0
    last_size = -1
    while time.monotonic() < deadline:
        if output_pdf.is_file():
            sz = output_pdf.stat().st_size
            if sz > 0 and sz == last_size:
                break
            last_size = sz
        time.sleep(0.15)

    png_out = output_pdf.with_name(f"{output_pdf.stem}_readback_p1.png")
    rb = verify_pdf_readback(output_pdf, png_out)
    return {
        "status": "PLOT_VERIFIED" if rb.get("non_blank") else "PLOT_BLANK_HOLD",
        "layout": str(layout_name),
        "device": device,
        "media": media,
        "sta_thread_id": tid,
        **rb,
    }


class BearerAuthAuditMiddleware:
    """Enforce Bearer token auth on HTTP requests and append JSONL audit records."""

    def __init__(self, app, token: str, audit_log: Optional[Path] = None) -> None:
        self.app = app
        self.token = token
        self.audit_log = audit_log
        self._log_lock = threading.Lock()

    def write_event(self, record: Dict[str, Any]) -> None:
        if self.audit_log is None:
            return
        self.audit_log.parent.mkdir(parents=True, exist_ok=True)
        line = json.dumps(record, ensure_ascii=False) + "\n"
        with self._log_lock:
            with self.audit_log.open("a", encoding="utf-8") as fh:
                fh.write(line)

    async def __call__(self, scope, receive, send) -> None:
        if scope["type"] != "http":
            await self.app(scope, receive, send)
            return

        t0 = time.monotonic()
        headers = {k.decode("latin-1").lower(): v.decode("latin-1") for k, v in scope.get("headers", [])}
        auth = headers.get("authorization", "")
        authed = secrets.compare_digest(auth, f"Bearer {self.token}")
        client_info = scope.get("client")
        client_ip = client_info[0] if isinstance(client_info, (tuple, list)) and client_info else "unknown"
        method = scope.get("method", "")
        path = scope.get("path", "")

        if not authed:
            body = json.dumps({"error": "unauthorized"}).encode("utf-8")
            await send({
                "type": "http.response.start",
                "status": 401,
                "headers": [
                    (b"content-type", b"application/json"),
                    (b"content-length", str(len(body)).encode("ascii")),
                ],
            })
            await send({"type": "http.response.body", "body": body})
            self.write_event({
                "ts": datetime.now(timezone.utc).isoformat(),
                "client": client_ip,
                "method": method,
                "path": path,
                "status": 401,
                "duration_ms": round((time.monotonic() - t0) * 1000.0, 2),
                "authed": False,
            })
            return

        status_holder = {"status": 200}

        async def _send_wrapper(message):
            if message.get("type") == "http.response.start":
                status_holder["status"] = int(message.get("status", 200))
            await send(message)

        try:
            await self.app(scope, receive, _send_wrapper)
        finally:
            self.write_event({
                "ts": datetime.now(timezone.utc).isoformat(),
                "client": client_ip,
                "method": method,
                "path": path,
                "status": status_holder["status"],
                "duration_ms": round((time.monotonic() - t0) * 1000.0, 2),
                "authed": True,
            })


def build_app(
    token: str,
    port: int = 8765,
    audit_log: Optional[Path] = DEFAULT_AUDIT_LOG,
    max_stage: int = 2,
    allowed_output_dir: Optional[str] = None,
):
    """Build the Shared HTTP FastMCP instance (Stages 1-2 default; 3-5 opt-in) and ASGI app."""
    if max_stage not in (2, 3, 4, 5):
        raise ValueError("max_stage must be 2, 3, 4, or 5")
    allowed_dir: Optional[Path] = None
    if max_stage >= 3:
        allowed_dir = validate_disposable_dir(allowed_output_dir or "")

    mcp = FastMCP(
        "cadCOMPANION-Shared",
        host="127.0.0.1",
        port=port,
        stateless_http=True,
        json_response=True,
    )
    leases = WriteLeaseManager()
    registry = RegisteredCopyStore()
    authed_app = BearerAuthAuditMiddleware(mcp.streamable_http_app(), token=token, audit_log=audit_log)

    @mcp.tool()
    def connection_status(expected_full_path: Optional[str] = None, mode: str = "quick") -> Dict[str, Any]:
        """Check the existing AutoCAD COM connection; quick or recover_read. No launch or write."""
        worker = _get_sta_worker()
        return worker.run(lambda: _probe_connection_sta(expected_full_path, mode, worker.com_lock, max_stage), timeout=8.0)

    @mcp.tool()
    def drawing_info() -> Dict[str, Any]:
        """Inspect the live DWG path, insertion units and model-space counts (read-only)."""
        worker = _get_sta_worker()
        return worker.run(lambda: _read_drawing_info_sta(worker.com_lock, max_stage), timeout=8.0)

    if max_stage >= 3:
        assert allowed_dir is not None

        @mcp.tool()
        def acquire_write_lease(client_id: str, ttl_sec: int = 120) -> Dict[str, Any]:
            """Acquire or renew the single-writer lease for disposable Stage 3-5 operations."""
            return leases.acquire(client_id, ttl_sec)

        @mcp.tool()
        def release_write_lease(lease_id: str, client_id: str) -> Dict[str, Any]:
            """Release the active single-writer lease."""
            return leases.release(lease_id, client_id)

        @mcp.tool()
        def lease_status() -> Dict[str, Any]:
            """Inspect the current single-writer lease status."""
            return leases.status()

        @mcp.tool()
        def save_drawing_as_registered(
            lease_id: str,
            client_id: str,
            target_dwg: str,
            set_units_mm: bool = False,
            allow_units_mismatch: bool = False,
        ) -> Dict[str, Any]:
            """Stage 3: Save active AutoCAD drawing as a new registered disposable DWG inside allowed_output_dir."""
            err = leases.verify(lease_id, client_id)
            if err:
                return err
            try:
                target = validate_disposable_path(target_dwg, allowed_dir, ".dwg", must_not_exist=True)
            except (ValueError, FileExistsError) as exc:
                return {"status": "HOLD_INVALID_TARGET", "detail": str(exc), "write_authorized": False}
            worker = _get_sta_worker()
            res = worker.run(
                lambda: _save_as_registered_sta(worker.com_lock, target, client_id, set_units_mm, allow_units_mismatch, registry),
                timeout=15.0,
            )
            authed_app.write_event({"ts": datetime.now(timezone.utc).isoformat(), "tool": "save_drawing_as_registered", "client_id": client_id, "status": res.get("status"), "path": str(target), "sha256": res.get("sha256")})
            return res

    if max_stage >= 4:
        assert allowed_dir is not None

        @mcp.tool()
        def draw_guarded_batch(
            lease_id: str,
            client_id: str,
            expected_full_path: str,
            expected_sha256: str,
            operations: List[Dict[str, Any]],
            dry_run: bool = True,
        ) -> Dict[str, Any]:
            """Stage 4: Execute declarative drawing primitives on a registered disposable DWG with SHA-256 guard."""
            err = leases.verify(lease_id, client_id)
            if err:
                return err
            op_err = _validate_stage4_ops(operations)
            if op_err:
                return {"status": "HOLD_INVALID_OPERATIONS", "detail": op_err, "write_authorized": False}
            try:
                target = validate_disposable_path(expected_full_path, allowed_dir, ".dwg", must_exist=True)
            except (ValueError, FileNotFoundError) as exc:
                return {"status": "HOLD_INVALID_TARGET", "detail": str(exc), "write_authorized": False}
            worker = _get_sta_worker()
            res = worker.run(
                lambda: _draw_guarded_batch_sta(worker.com_lock, target, expected_sha256, operations, dry_run, client_id, registry),
                timeout=20.0,
            )
            authed_app.write_event({"ts": datetime.now(timezone.utc).isoformat(), "tool": "draw_guarded_batch", "client_id": client_id, "dry_run": dry_run, "status": res.get("status"), "path": str(target), "sha256_after": res.get("sha256_after")})
            return res

    if max_stage >= 5:
        assert allowed_dir is not None

        @mcp.tool()
        def plot_pdf_with_readback(
            lease_id: str,
            client_id: str,
            expected_full_path: str,
            expected_sha256: str,
            output_pdf: str,
            layout_name: str = "Model",
            configure_disposable_pdf_setup: bool = False,
        ) -> Dict[str, Any]:
            """Stage 5: Plot a registered disposable DWG to PDF and run independent pypdf/pypdfium2 readback."""
            err = leases.verify(lease_id, client_id)
            if err:
                return err
            try:
                target_dwg = validate_disposable_path(expected_full_path, allowed_dir, ".dwg", must_exist=True)
                target_pdf = validate_disposable_path(output_pdf, allowed_dir, ".pdf", must_not_exist=True)
            except (ValueError, FileNotFoundError, FileExistsError) as exc:
                return {"status": "HOLD_INVALID_TARGET", "detail": str(exc), "write_authorized": False}
            worker = _get_sta_worker()
            res = worker.run(
                lambda: _plot_pdf_sta(worker.com_lock, target_dwg, expected_sha256, target_pdf, layout_name, configure_disposable_pdf_setup, registry),
                timeout=25.0,
            )
            authed_app.write_event({"ts": datetime.now(timezone.utc).isoformat(), "tool": "plot_pdf_with_readback", "client_id": client_id, "status": res.get("status"), "pdf": str(target_pdf), "non_blank": res.get("non_blank")})
            return res

    return mcp, authed_app


def run_shared_http_server(argv=None) -> None:
    ap = argparse.ArgumentParser(description=__doc__)
    ap.add_argument("--host", default="127.0.0.1")
    ap.add_argument("--port", type=int, default=8765)
    ap.add_argument("--max-stage", type=int, choices=(2, 3, 4, 5), default=2)
    ap.add_argument("--allowed-output-dir", default="")
    ap.add_argument("--token", default="")
    ap.add_argument("--token-file", default=str(DEFAULT_TOKEN_FILE))
    ap.add_argument("--audit-log", default=str(DEFAULT_AUDIT_LOG))
    args = ap.parse_args(argv)

    if args.host != "127.0.0.1":
        raise SystemExit("Refusing to bind outside 127.0.0.1")

    token = args.token.strip() or secrets.token_urlsafe(24)
    token_path = Path(args.token_file)
    token_path.parent.mkdir(parents=True, exist_ok=True)
    token_path.write_text(token, encoding="utf-8")

    audit_path = Path(args.audit_log) if args.audit_log else None
    try:
        _, authed_app = build_app(
            token=token,
            port=args.port,
            audit_log=audit_path,
            max_stage=args.max_stage,
            allowed_output_dir=args.allowed_output_dir,
        )
    except ValueError as exc:
        raise SystemExit(str(exc)) from exc

    print(
        f"SHARED_MCP_READY url=http://127.0.0.1:{args.port}/mcp max_stage={args.max_stage} token_file={token_path} audit_log={audit_path} pid={os.getpid()}",
        flush=True,
    )
    uvicorn.run(authed_app, host="127.0.0.1", port=args.port, log_level="warning")
