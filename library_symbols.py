
"""Pinned native symbol inserts on a new saved drawing; no live COM, no fallback drawing."""
from pathlib import Path
import hashlib,json,math,os,re,shutil,subprocess,tempfile

ROOT=Path(__file__).resolve().parent
def configured_path(name, default):
    value=os.environ.get(name)
    if not value:
        return default
    p=Path(value)
    if not p.is_absolute():
        raise ValueError(name+" must be an absolute path")
    return p

def resolve_core_console():
    configured=configured_path("CADCOMPANION_CORE_CONSOLE",None)
    if configured is not None:
        candidates=[configured]
    else:
        candidates=[]
        exe=shutil.which("accoreconsole.exe")
        if exe:candidates.append(Path(exe))
        for key in ("ProgramW6432","ProgramFiles"):
            parent=os.environ.get(key)
            if parent:
                candidates.append(Path(parent)/"Autodesk"/"AutoCAD 2026"/"accoreconsole.exe")
    for p in candidates:
        if p.is_absolute() and p.name.lower()=="accoreconsole.exe" and p.is_file():
            return p.resolve()
    return None
DONORS={"section":("SectionSYM.dwg","58400220107ac1b5d91fcf6333707161e85baf1442efbbd3886f1022c774c9db"),
        "elevation":("ElevationSYM.dwg","88057de5999b5507f1e5705a158e4583670426a5cb71f80950b1d8852859cf85")}
ROT={"section":"WSEN","elevation":"NWSE"}
def sha(p):
    with p.open("rb") as f:
        h=hashlib.sha256()
        for block in iter(lambda:f.read(1024*1024),b""):h.update(block)
        return h.hexdigest()
def same(a,b):
    if type(a) != type(b):return False
    if isinstance(a,float):return math.isclose(a,b,rel_tol=1e-10,abs_tol=1e-7)
    if isinstance(a,list):return len(a)==len(b) and all(same(x,y) for x,y in zip(a,b))
    if isinstance(a,dict):return a.keys()==b.keys() and all(same(a[k],b[k]) for k in a)
    return a==b
def run(source_dwg, expected_source_sha256, output_dwg, placements, dry_run, plot_layout):
    d=None
    def hold(message): return dict(status="HOLD",reason=str(message),workspace=str(d) if d else None,no_freehand_fallback=True)
    try:
        if not placements:
            return dict(status="CATALOG",available=sorted([*DONORS,"interior_elevation_4way"]),missing=["grid","wall_spec","floor_spec","ceiling_spec","door_spec","window_spec"],write_requires_saved_source=True,no_freehand_fallback=True)
        if not (1<=len(placements)<=80):return hold("1 to 80 markers per batch")
        expanded=[]; assemblies=[]
        for v in placements:
            if not isinstance(v,dict):return hold("Placement must be an object")
            if v.get("kind")!="interior_elevation_4way":
                expanded.append(v)
                continue
            if set(v)-{"kind","x","y","sheet","layer","scale","views","spacing_mm"}:
                return hold("Unknown field for four-way elevation")
            views=v["views"]; x=v["x"]; y=v["y"]; s=v.get("scale",1.0)
            if not isinstance(views,dict) or set(views)!=set("NESW"):
                return hold("Four-way requires exactly N/E/S/W view IDs")
            if any(type(j) not in (int,float) or not math.isfinite(j) for j in (x,y,s)) or not .05<=s<=8:
                return hold("Invalid four-way position or scale")
            if any(not isinstance(z,str) for z in views.values()) or len({z.casefold() for z in views.values()})!=4:
                return hold("Four distinct view IDs are required")
            spacing=v.get("spacing_mm",1050*s)
            if type(spacing) not in (int,float) or not math.isfinite(spacing) or not 1000*s<=spacing<=1e5:
                return hold("Four-way spacing is too small or out of range")
            indexes=[]
            # The pinned ElevationSYM bubble is 1250 mm left of its insertion point
            # before rotation. Align bubble centres around the requested group centre.
            original=1250*s
            for direction,dx,dy,ox,oy in (
                ("N",0,spacing,original,0),("E",spacing,0,0,-original),
                ("S",0,-spacing,-original,0),("W",-spacing,0,0,original)
            ):
                indexes.append(len(expanded))
                expanded.append(dict(kind="elevation",x=x+dx+ox,y=y+dy+oy,id=views[direction],
                    sheet=v["sheet"],layer=v["layer"],look=direction,scale=s))
            assemblies.append(dict(indexes=indexes,center=[x,y],spacing=spacing))
        if len(expanded)>80:return hold("Maximum 80 actual symbols, counting four for each four-way group")
        items=[]; seen=set()
        for v in expanded:
            if set(v)-{"kind","x","y","id","sheet","look","layer","scale","length","flip"}:return hold("Unknown placement field")
            kind=v["kind"]; direction=v["look"]; layer=v["layer"]
            if kind not in DONORS:return hold("No approved library tool for "+str(kind))
            if direction not in ("N","E","S","W"):return hold("look must be N/E/S/W in WCS")
            if not isinstance(layer,str) or not 1<=len(layer)<=80 or any(c in layer for c in '\r\n<>/\\":;?*|='):return hold("Invalid layer")
            id=v["id"];sheet=v["sheet"]
            if any(not isinstance(a,str) or not re.fullmatch(r"[A-Za-z0-9.-]{1,24}",a) for a in (id,sheet)):return hold("Invalid symbol ID or destination sheet")
            x,y,s=v["x"],v["y"],v.get("scale",1)
            if any(type(a) not in (float,int) or not math.isfinite(a) for a in (x,y,s)) or max(abs(x),abs(y))>1e8 or not .05<=s<=8:return hold("Invalid position or scale")
            key=kind,x,y,direction
            if key in seen:return hold("Duplicate marker position/direction in the batch")
            seen.add(key)
            f=v.get("flip",0)
            if type(f) is not int or f not in (0,1):return hold("flip must be 0 or 1")
            z=dict(kind=kind,x=x,y=y,scale=s,layer=layer,id=id,sheet=sheet,look=direction,rotation=ROT[kind].index(direction)*math.pi/2,flip=f,anchor_angle=math.pi/2+(.001*(1+len(items))))
            if kind=="section":
                n=v["length"]
                if type(n) not in (int,float) or not math.isfinite(n) or not 100<=n/s<=100000:return hold("Invalid section length in model millimetres")
                z["length"]=n
            elif "length" in v:return hold("ElevationSYM has no Distance1")
            items.append(z)
        raw=Path(source_dwg); out=Path(output_dwg)
        if not raw.is_absolute() or not out.is_absolute():return hold("Absolute saved source and new output DWG paths required")
        source=raw.resolve(strict=True)
        parent=out.parent.resolve(strict=True)
        output=parent/out.name
        if source.suffix.lower()!=".dwg" or output.suffix.lower()!=".dwg" or not source.is_file() or output.exists() or output.is_symlink() or Path(source)==output:return hold("Source must be DWG and output must be a new DWG")
        if source.parent!=parent:return hold("Output must be beside the source to retain relative Xrefs")
        if not re.fullmatch(r"[a-f0-9]{64}",expected_source_sha256.lower()) or sha(source)!=expected_source_sha256.lower():return hold("Saved DWG hash mismatch")
        if plot_layout is not None and (not isinstance(plot_layout,str) or plot_layout=="Model" or not 0<len(plot_layout)<=100):return hold("Invalid paper-space plot layout")
        paths={}
        blocks=configured_path("CADCOMPANION_SYMBOL_DIR",ROOT/"Blocks")
        for kind in {v["kind"] for v in items}:
            name,digest=DONORS[kind]; p=blocks/name
            if not p.is_file() or sha(p)!=digest:return hold("Published library fingerprint mismatch: "+name)
            paths[name]=(p,digest)
        if dry_run:return dict(status="PREFLIGHT_ONLY",placements=len(items),four_way_groups=len(assemblies),source_sha256=expected_source_sha256,output_dwg=str(output),note="Native units, layers and same-name definitions checked only on execution")
        dll=configured_path("CADCOMPANION_NATIVE_DLL",ROOT/"symbol_native"/"SymbolLibraryFourWay.dll")
        core=resolve_core_console()
        if core is None or not dll.is_file():
            return hold("Native backend not installed: set CADCOMPANION_CORE_CONSOLE and CADCOMPANION_NATIVE_DLL")
        dll=dll.resolve()
        if dll.suffix.lower()!=".dll" or any(c in dll.as_posix() for c in ('"',chr(10),chr(13))):
            return hold("Invalid native backend DLL path")
        d=Path(tempfile.mkdtemp(prefix=".cc-symbol-",dir=parent))
        stage=d/"source.dwg"; shutil.copyfile(source,stage)
        if sha(stage)!=expected_source_sha256.lower():return hold("Source changed during copy")
        for name,(p,digest) in paths.items():
            shutil.copyfile(p,d/name)
            if sha(d/name)!=digest:return hold("Donor changed during copy")
        (d/"job.json").write_text(json.dumps(dict(items=items,plot=plot_layout,assemblies=assemblies),allow_nan=False),encoding="utf-8")
        def native(tag,path,command):
            script=d/(tag+".scr")
            # Fixed command and installed DLL only; caller inputs travel in JSON, never in AutoCAD commands.
            script.write_text('(command "_.NETLOAD" "'+dll.as_posix()+'")\n'+command+'\n_.QUIT\n_Y\n',encoding="ascii")
            with (d/(tag+".log")).open("wb") as log:
                subprocess.run([str(core),"/i",str(path),"/s",str(script),"/l","en-US"],cwd=d,stdin=subprocess.DEVNULL,stdout=log,stderr=subprocess.STDOUT,creationflags=subprocess.CREATE_NO_WINDOW,timeout=75)
            f=d/(tag+".json")
            if not f.is_file(): raise RuntimeError(tag+" native receipt missing")
            r=json.loads(f.read_bytes())
            if r["status"]!="PASS":raise RuntimeError(r.get("reason",tag+" failed"))
            return dict(symbols=r["symbols"],groups=r["groups"])
        w=native("write",stage,"CCLIBRARYSYMBOL")
        result=d/"result.dwg"; h=sha(result)
        v=native("verify",result,"CCLIBRARYSYMBOLVERIFY")
        if not same(w,v) or sha(result)!=h or sha(stage)!=expected_source_sha256.lower() or sha(source)!=expected_source_sha256.lower():
            return hold("Source or result drift; not published")
        # Windows rename is no-replace, same volume; no existing DWG can be overwritten.
        os.rename(result,output)
        return dict(status="PLACED",output_dwg=str(output),source_sha256=expected_source_sha256,dwg_sha256=h,symbols=v["symbols"],groups=v["groups"],
                    plot_pdf=str(d/"symbol-review.pdf") if plot_layout else None,
                    review="Check destination and sheet legibility before issuing; original DWG was not edited.")
    except (OSError,ValueError,TypeError,KeyError,RuntimeError,subprocess.SubprocessError) as e:
        return hold(e)
