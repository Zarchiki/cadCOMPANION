"""Scoped Codex MCP entry point for R06B. Outside-root paths and raw commands are not tools."""
import asyncio, hashlib, json, os, pathlib, shutil, subprocess, tempfile
from typing import Any
from mcp.server.fastmcp import FastMCP
mcp=FastMCP("cadCompanion-.NET")
HERE=pathlib.Path(__file__).resolve().parent
def pwin(p, arg):
    if not arg or pathlib.Path(arg).is_absolute() or ':' in arg or '\\' in arg or len(arg)>400:
        raise ValueError("RELATIVE_LOCAL_PATH_REQUIRED")
    parts=arg.split("/")
    if any(s in ("",".","..") for s in parts):raise ValueError("PATH_ESCAPE")
    v=p
    for s in parts:
        v=v/s
        if v.is_symlink() or getattr(v.lstat(),"st_file_attributes",0)&0x400:raise ValueError("REPARSE_PATH")
    z=v.resolve(strict=True)
    if not z.is_relative_to(p):raise ValueError("PATH_ESCAPE")
    return z
def root():
    raw=os.environ.get("CADCOMPANION_JOB_ROOT","")
    if not raw:raise ValueError("CONFIGURE_AUTHORIZED_JOB_ROOT")
    p=pathlib.Path(raw)
    if not p.is_absolute() or not p.is_dir() or p.resolve(strict=True)!=p:raise ValueError("INVALID_JOB_ROOT")
    for q in [p, *p.parents]:
        if q.is_symlink() or getattr(q.lstat(), "st_file_attributes", 0) & 0x400:
            raise ValueError("REPARSE_PATH")
    if p == p.parent:
        raise ValueError("DEDICATED_JOB_ROOT_REQUIRED")
    return p
def invoke(args):
    ps=shutil.which("pwsh")
    if not ps:return {"status":"HOLD","reason":"POWERSHELL_7_NOT_FOUND"}
    try:
        r=subprocess.run([ps,"-NoLogo","-NoProfile","-NonInteractive","-File",str(HERE/"Revision.ps1"),*args],capture_output=True,text=True,encoding="utf-8",errors="replace",timeout=15)
    except subprocess.TimeoutExpired:
        return {"status":"HOLD_UNCERTAIN_REPLY","reason":"Check receipts and queue before any new submission. Do not replay automatically."}
    if r.returncode:return {"status":"HOLD","reason":r.stderr[-1200:].strip(),"exit_code":r.returncode}
    try:return json.loads(r.stdout)
    except Exception:return {"status":"HOLD_UNCERTAIN_REPLY","reason":"Invalid reply; reconcile receipt before any retry"}
def draft(action,path,draft_edits=None,expected=None,output_folder=None,xref_pins=None):
    p=root(); f=pwin(p,path)
    if not f.is_file() or f.suffix.casefold()!=".dwg":raise ValueError("SAVED_DWG_REQUIRED")
    with tempfile.TemporaryDirectory(prefix="cadcompanion_transport_") as td:
        args=["-Action",action,"-Source",str(f)]
        if output_folder:
            out=pwin(p,output_folder)
            if not out.is_dir():raise ValueError("OUTPUT_DIR_REQUIRED")
            args+=["-OutputFolder",str(out)]
        if expected:args+=["-ExpectedSha256",expected]
        if draft_edits is not None:
            jj=pathlib.Path(td)/"ops.json";jj.write_text(json.dumps(draft_edits,allow_nan=False),encoding="utf-8")
            args+=["-Edits",str(jj)]
        if xref_pins is not None:
            js=pathlib.Path(td)/"xrefpins.json";js.write_text(json.dumps(xref_pins),encoding="utf-8")
            args+=["-XrefPins",str(js)]
        return invoke(args)
def guard(fn,*a):
    try:return fn(*a)
    except (ValueError,OSError) as e:return {"status":"HOLD","reason":str(e)}

@mcp.tool()
async def connection_status()->dict[str,Any]:
    """Check the R06B .NET CAD host heartbeat. No job sent."""
    return await asyncio.to_thread(invoke,["-Action","status"])

@mcp.tool()
async def inspect_drawing_snapshot(dwg:str,expected_sha256:str,block_queries:list[dict[str,Any]]|None=None)->dict[str,Any]:
    """Request native readback from an internal saved-file copy. The selected path is relative to the authorized job root."""
    if not expected_sha256:return {"status":"HOLD","reason":"SOURCE_PIN_REQUIRED"}
    return await asyncio.to_thread(guard,draft,"inspect",dwg,block_queries,expected_sha256)

@mcp.tool()
async def plan_drawing_revision(dwg:str,edits:list[dict[str,Any]],output_folder:str|None=None,xref_pins:dict[str,str]|None=None)->dict[str,Any]:
    """Dry run shape/category of a typed revision request. Never sends a CAD job; native evidence still required."""
    return await asyncio.to_thread(guard,draft,"plan",dwg,edits,None,output_folder,xref_pins)

@mcp.tool()
async def submit_drawing_revision(dwg:str,expected_sha256:str,edits:list[dict[str,Any]],output_folder:str|None=None,xref_pins:dict[str,str]|None=None)->dict[str,Any]:
    """Submit explicitly authorized typed edits to the native host and return a job ID, not a write or release confirmation."""
    if not expected_sha256 or not edits:return {"status":"HOLD","reason":"PIN_AND_EDITS_REQUIRED"}
    return await asyncio.to_thread(guard,draft,"edit",dwg,edits,expected_sha256,output_folder,xref_pins)

@mcp.tool()
async def revision_receipt(job_id:str)->dict[str,Any]:
    """Read a saved R06B receipt by the normalized job ID."""
    import re
    if not re.fullmatch(r"[A-Za-z0-9_-]{8,64}",job_id):return {"status":"HOLD","reason":"INVALID_JOB_ID"}
    # Receipts otherwise could expose another workspace's paths.
    try:r=root()
    except (OSError,ValueError) as e:return {"status":"HOLD","reason":str(e)}
    result=await asyncio.to_thread(invoke,["-Action","receipt","-Id",job_id])
    src=result.get("source")
    if not src or not pathlib.Path(src).resolve().is_relative_to(r):return {"status":"HOLD","reason":"RECEIPT_NOT_BOUND_TO_JOB_ROOT_OR_REVIEW_LOCALLY"}
    dest=result.get("revision")
    if dest and not pathlib.Path(dest).resolve().is_relative_to(r):return {"status":"HOLD","reason":"RECEIPT_OUTPUT_OUTSIDE_JOB_ROOT"}
    return result

if __name__=="__main__":mcp.run(transport="stdio")
