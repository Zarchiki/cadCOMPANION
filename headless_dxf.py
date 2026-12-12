"""Headless DXF inspection, spatial query, and quality audit engine via ezdxf.

Operates directly on .dxf files without requiring a running AutoCAD instance.
"""

from __future__ import annotations

import fnmatch
import math
from pathlib import Path
from typing import Any, Dict, List, Optional, Union

import ezdxf
from ezdxf import bbox as ezdxf_bbox
from ezdxf import math as ezdxf_math

_INSUNITS_MAP: Dict[int, str] = {
    0: "unitless",
    1: "in",
    2: "ft",
    4: "mm",
    5: "cm",
    6: "m",
}


def _resolve_dxf_path(raw_path: str) -> Path:
    """Validate and resolve a .dxf file path against cwd if relative."""
    cleaned = str(raw_path).strip()
    if not cleaned:
        raise ValueError("dxf_path must not be empty.")
    path = Path(cleaned)
    if path.suffix.lower() != ".dxf":
        raise ValueError(f"Expected a .dxf file path, got: {raw_path}")
    resolved = path if path.is_absolute() else (Path.cwd() / path).resolve()
    if not resolved.is_file():
        raise FileNotFoundError(f"DXF file not found: {resolved}")
    return resolved


def _parse_patterns(patterns: Union[str, List[str], None]) -> List[str]:
    """Normalize comma-separated string or list of wildcard patterns."""
    if patterns is None:
        return ["*"]
    if isinstance(patterns, str):
        items = [p.strip() for p in patterns.split(",") if p.strip()]
        return items or ["*"]
    items = [str(p).strip() for p in patterns if str(p).strip()]
    return items or ["*"]


def _match_patterns(value: str, patterns: Union[str, List[str], None]) -> bool:
    """Case-insensitive fnmatch against one or more wildcard patterns."""
    val = value.casefold()
    return any(fnmatch.fnmatchcase(val, p.casefold()) for p in _parse_patterns(patterns))


def _bbox_overlaps(a: List[float], b: List[float]) -> bool:
    """Check whether two 2D [min_x, min_y, max_x, max_y] boxes overlap."""
    return not (a[2] < b[0] or a[0] > b[2] or a[3] < b[1] or a[1] > b[3])


def _entity_bbox_and_metrics(ent: Any) -> Dict[str, Any]:
    """Extract 2D bounding box, length, area, text, and block metadata safely."""
    etype = ent.dxftype()
    info: Dict[str, Any] = {
        "handle": str(ent.dxf.handle),
        "type": etype,
        "layer": str(ent.dxf.layer),
        "bbox": None,
        "closed": None,
        "area": None,
        "length": None,
        "text": None,
        "block_name": None,
        "insertion_point": None,
    }

    if etype == "LINE":
        s = ent.dxf.start
        e = ent.dxf.end
        info["bbox"] = [
            round(min(s.x, e.x), 4),
            round(min(s.y, e.y), 4),
            round(max(s.x, e.x), 4),
            round(max(s.y, e.y), 4),
        ]
        info["length"] = round(math.hypot(e.x - s.x, e.y - s.y), 4)
    elif etype == "LWPOLYLINE":
        pts = [(float(p[0]), float(p[1])) for p in ent.get_points("xy")]
        is_closed = bool(ent.closed)
        info["closed"] = is_closed
        if pts:
            xs = [p[0] for p in pts]
            ys = [p[1] for p in pts]
            info["bbox"] = [round(min(xs), 4), round(min(ys), 4), round(max(xs), 4), round(max(ys), 4)]
            perim = sum(
                math.hypot(pts[i + 1][0] - pts[i][0], pts[i + 1][1] - pts[i][1])
                for i in range(len(pts) - 1)
            )
            if is_closed and len(pts) >= 2:
                perim += math.hypot(pts[0][0] - pts[-1][0], pts[0][1] - pts[-1][1])
            info["length"] = round(perim, 4)
            if is_closed and len(pts) >= 3:
                info["area"] = round(abs(float(ezdxf_math.area(pts))), 4)
    elif etype == "CIRCLE":
        c = ent.dxf.center
        r = float(ent.dxf.radius)
        info["bbox"] = [round(c.x - r, 4), round(c.y - r, 4), round(c.x + r, 4), round(c.y + r, 4)]
        info["closed"] = True
        info["area"] = round(math.pi * r * r, 4)
        info["length"] = round(2.0 * math.pi * r, 4)
    elif etype == "ARC":
        c = ent.dxf.center
        r = float(ent.dxf.radius)
        a1 = float(ent.dxf.start_angle)
        a2 = float(ent.dxf.end_angle)
        sweep = (a2 - a1) % 360.0
        info["length"] = round(2.0 * math.pi * r * (sweep / 360.0), 4)
        try:
            ext = ezdxf_bbox.extents([ent], fast=True)
            if ext.has_data:
                info["bbox"] = [
                    round(ext.extmin.x, 4),
                    round(ext.extmin.y, 4),
                    round(ext.extmax.x, 4),
                    round(ext.extmax.y, 4),
                ]
        except Exception:
            pass
    elif etype == "TEXT":
        info["text"] = str(ent.dxf.text)
        ins = ent.dxf.insert
        info["insertion_point"] = [round(ins.x, 4), round(ins.y, 4)]
        info["bbox"] = [round(ins.x, 4), round(ins.y, 4), round(ins.x, 4), round(ins.y, 4)]
    elif etype == "MTEXT":
        info["text"] = str(ent.plain_text())
        ins = ent.dxf.insert
        info["insertion_point"] = [round(ins.x, 4), round(ins.y, 4)]
        info["bbox"] = [round(ins.x, 4), round(ins.y, 4), round(ins.x, 4), round(ins.y, 4)]
    elif etype == "INSERT":
        info["block_name"] = str(ent.dxf.name)
        ins = ent.dxf.insert
        info["insertion_point"] = [round(ins.x, 4), round(ins.y, 4)]
        info["bbox"] = [round(ins.x, 4), round(ins.y, 4), round(ins.x, 4), round(ins.y, 4)]
    else:
        try:
            ext = ezdxf_bbox.extents([ent], fast=True)
            if ext.has_data:
                info["bbox"] = [
                    round(ext.extmin.x, 4),
                    round(ext.extmin.y, 4),
                    round(ext.extmax.x, 4),
                    round(ext.extmax.y, 4),
                ]
        except Exception:
            pass

    return info


def inspect_dxf(dxf_path: str) -> Dict[str, Any]:
    """Inspect a DXF file headlessly without opening AutoCAD."""
    path = _resolve_dxf_path(dxf_path)
    doc = ezdxf.readfile(str(path))
    msp = doc.modelspace()

    insunits = int(doc.header.get("$INSUNITS", 0))
    layers: List[Dict[str, Any]] = []
    for lyr in doc.layers:
        layers.append(
            {
                "name": str(lyr.dxf.name),
                "color": int(lyr.dxf.color),
                "on": bool(lyr.is_on()),
                "frozen": bool(lyr.is_frozen()),
                "locked": bool(lyr.is_locked()),
                "linetype": str(lyr.dxf.linetype),
            }
        )

    by_type: Dict[str, int] = {}
    by_layer: Dict[str, int] = {}
    for ent in msp:
        etype = ent.dxftype()
        lname = str(ent.dxf.layer)
        by_type[etype] = by_type.get(etype, 0) + 1
        by_layer[lname] = by_layer.get(lname, 0) + 1

    extents: Optional[List[float]] = None
    if len(msp) > 0:
        try:
            ext = ezdxf_bbox.extents(msp, fast=True)
            if ext.has_data:
                extents = [
                    round(ext.extmin.x, 4),
                    round(ext.extmin.y, 4),
                    round(ext.extmax.x, 4),
                    round(ext.extmax.y, 4),
                ]
        except Exception:
            extents = None

    return {
        "path": str(path),
        "dxf_version": str(doc.dxfversion),
        "insunits": insunits,
        "units": _INSUNITS_MAP.get(insunits),
        "layers": layers,
        "layouts": [lyt.name for lyt in doc.layouts],
        "block_count": len(doc.blocks),
        "entity_count": len(msp),
        "by_type": by_type,
        "by_layer": by_layer,
        "extents": extents,
    }


def query_dxf_entities(
    dxf_path: str,
    layer_pattern: str = "*",
    entity_types: Optional[List[str]] = None,
    bbox: Optional[List[float]] = None,
    text_contains: str = "",
    limit: int = 200,
) -> Dict[str, Any]:
    """Query ModelSpace entities in a DXF file with layer, type, bbox, and text filters."""
    path = _resolve_dxf_path(dxf_path)
    doc = ezdxf.readfile(str(path))
    msp = doc.modelspace()

    type_filter = {t.strip().upper() for t in entity_types if t.strip()} if entity_types else None
    if bbox is not None and len(bbox) != 4:
        raise ValueError("bbox must be [min_x, min_y, max_x, max_y].")
    text_needle = (text_contains or "").strip().casefold()
    cap = max(1, min(int(limit), 1000))

    matched_count = 0
    total_area = 0.0
    total_length = 0.0
    by_layer: Dict[str, int] = {}
    by_type: Dict[str, int] = {}
    results: List[Dict[str, Any]] = []

    for ent in msp:
        etype = ent.dxftype()
        lname = str(ent.dxf.layer)
        if type_filter is not None and etype.upper() not in type_filter:
            continue
        if not _match_patterns(lname, layer_pattern):
            continue

        metrics = _entity_bbox_and_metrics(ent)
        if bbox is not None:
            eb = metrics.get("bbox")
            if eb is None or not _bbox_overlaps(eb, bbox):
                continue
        if text_needle:
            txt = (metrics.get("text") or "").casefold()
            if text_needle not in txt:
                continue

        matched_count += 1
        by_layer[lname] = by_layer.get(lname, 0) + 1
        by_type[etype] = by_type.get(etype, 0) + 1
        if metrics.get("area") is not None:
            total_area += float(metrics["area"])
        if metrics.get("length") is not None:
            total_length += float(metrics["length"])
        if len(results) < cap:
            results.append(metrics)

    return {
        "path": str(path),
        "matched_count": matched_count,
        "returned_count": len(results),
        "truncated": matched_count > len(results),
        "total_area": round(total_area, 4),
        "total_length": round(total_length, 4),
        "by_layer": by_layer,
        "by_type": by_type,
        "entities": results,
    }


def audit_dxf_quality(dxf_path: str) -> Dict[str, Any]:
    """Audit a DXF file for duplicate hatches, zero-length lines, empty text, and layer-0 entities."""
    path = _resolve_dxf_path(dxf_path)
    doc = ezdxf.readfile(str(path))
    msp = doc.modelspace()

    seen_hatches: Dict[tuple, str] = {}
    duplicate_hatches: List[str] = []
    zero_length_lines: List[str] = []
    empty_texts: List[str] = []
    layer_zero_entities = 0
    open_polylines_count = 0

    for ent in msp:
        etype = ent.dxftype()
        lname = str(ent.dxf.layer)
        handle = str(ent.dxf.handle)

        if lname == "0" and etype != "INSERT":
            layer_zero_entities += 1

        if etype == "LINE":
            s = ent.dxf.start
            e = ent.dxf.end
            if math.hypot(e.x - s.x, e.y - s.y) < 1e-6:
                zero_length_lines.append(handle)
        elif etype == "LWPOLYLINE":
            if not bool(ent.closed):
                open_polylines_count += 1
        elif etype in ("TEXT", "MTEXT"):
            txt = str(ent.dxf.text if etype == "TEXT" else ent.plain_text()).strip()
            if not txt:
                empty_texts.append(handle)
        elif etype == "HATCH":
            pat = str(getattr(ent.dxf, "pattern_name", ""))
            eb = _entity_bbox_and_metrics(ent).get("bbox")
            key = (lname, pat, tuple(round(v, 2) for v in eb) if eb else None)
            if key in seen_hatches:
                duplicate_hatches.append(handle)
            else:
                seen_hatches[key] = handle

    passed = (
        len(duplicate_hatches) == 0
        and len(zero_length_lines) == 0
        and len(empty_texts) == 0
    )

    return {
        "path": str(path),
        "passed": passed,
        "duplicate_hatch_count": len(duplicate_hatches),
        "duplicate_hatch_handles": duplicate_hatches[:25],
        "zero_length_line_count": len(zero_length_lines),
        "zero_length_line_handles": zero_length_lines[:25],
        "empty_text_count": len(empty_texts),
        "empty_text_handles": empty_texts[:25],
        "layer_zero_entities": layer_zero_entities,
        "open_polylines_count": open_polylines_count,
    }
