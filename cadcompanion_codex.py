"""Portable read-only DXF channel. No desktop server imports."""
import argparse
import hashlib
import json
import os
from pathlib import Path
import stat
from typing import Literal

import headless_dxf

ROOT_ENV = "CADCOMPANION_DXF_ROOT"


def _check_directory_chain(path: Path):
    for part in [*reversed(path.parents), path]:
        info = part.lstat()
        if stat.S_ISLNK(info.st_mode) or getattr(info, "st_file_attributes", 0) & stat.FILE_ATTRIBUTE_REPARSE_POINT:
            raise ValueError("Redirected paths are not supported")


def _root() -> Path:
    root = Path(os.environ.get(ROOT_ENV, ""))
    if (not root.is_absolute() or root == root.parent or ".." in root.parts
            or str(root).startswith(("\\\\", "//"))):
        raise ValueError(f"Set {ROOT_ENV} to a dedicated absolute local directory")
    _check_directory_chain(root)
    if not root.is_dir():
        raise ValueError("DXF directory unavailable")
    return root.resolve(strict=True)


def _file(path: str) -> Path:
    base = _root()
    rel = Path(path)
    if (rel.anchor or ":" in path or ".." in rel.parts or rel.suffix.lower() != ".dxf"
            or any(s.endswith((" ", ".")) or s != s.strip() for s in rel.parts)):
        raise ValueError("Expected a relative DXF path in the configured folder")
    target = base / rel
    _check_directory_chain(target)
    if target.resolve(strict=True) != target or not target.is_file() or target.stat().st_nlink != 1:
        raise ValueError("Expected a regular unlinked DXF copy")
    return target


def _sha(path: Path) -> str:
    digest = hashlib.sha256()
    with path.open("rb") as stream:
        for chunk in iter(lambda: stream.read(1024 * 1024), b""):
            digest.update(chunk)
    return digest.hexdigest()


def read_dxf(action: Literal["inspect", "audit", "query"], path: str,
             layer: str = "*", entity_type: str = "", limit: int = 25) -> dict:
    """Read a relative DXF in the operator-configured folder. No CAD session or writes."""
    source = _file(path)
    before = _sha(source)
    if action == "inspect":
        result = headless_dxf.inspect_dxf(str(source))
    elif action == "audit":
        result = headless_dxf.audit_dxf_quality(str(source))
    elif action == "query":
        result = headless_dxf.query_dxf_entities(
            str(source), layer, [entity_type] if entity_type else None, limit=max(1, min(limit, 100)))
    else:
        raise ValueError("Unknown DXF action")
    if _file(path) != source or before != _sha(source):
        raise ValueError("DXF changed during read")
    result["path"] = path
    return dict(stage="DXF_ONLY", sha256=before, result=result,
                cad_started=False, release_authorized=False)


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("mode", choices=("status", "inspect", "query", "audit", "stdio"))
    parser.add_argument("path", nargs="?")
    parser.add_argument("--layer", default="*")
    parser.add_argument("--entity-type", default="")
    args = parser.parse_args()
    if args.mode == "stdio":
        from mcp.server.fastmcp import FastMCP
        server = FastMCP("cadCOMPANION-Codex")
        server.tool(name="cad_read_dxf")(read_dxf)
        server.run(transport="stdio")
        return
    try:
        if args.mode == "status":
            _root()
            data = dict(stage="DXF_ONLY", ready=True, cad_started=False, release_authorized=False)
        else:
            data = read_dxf(args.mode, args.path or "", args.layer, args.entity_type)
        print(json.dumps(data, allow_nan=False))
    except Exception as exc:
        print(json.dumps(dict(status="HOLD", reason=str(exc))))
        raise SystemExit(2)


if __name__ == "__main__":
    main()
