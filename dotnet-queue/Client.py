"""QueueR02. File queue only. Does not start AutoCAD or load a plug-in."""
from pathlib import Path
import hashlib,json,sys,os,uuid,argparse,re,math,datetime as dt,stat

if not os.environ.get("CC_QUEUE_ROOT"):
    raise SystemExit("Set CC_QUEUE_ROOT to the registered local queue")
ROOT=Path(os.environ["CC_QUEUE_ROOT"])
if not ROOT.is_absolute() or ROOT.resolve()!=ROOT or str(ROOT).startswith(("//",chr(92)*2)):
    raise SystemExit("Absolute local queue required")
PIN=json.loads((ROOT/"register.json").read_text(encoding="utf-8-sig"))["sha256"]
def need(ok,why):
    if not ok:
        raise ValueError(why)
def plain(path):
    for component in (path,*path.parents):
        need(not (getattr(component.lstat(),"st_file_attributes",0)&stat.FILE_ATTRIBUTE_REPARSE_POINT),"redirected path")
def sha(path):
    plain(path)
    with path.open("rb") as f:
        return hashlib.file_digest(f,"sha256").hexdigest().upper()
def load(path):
    plain(path)
    return json.loads(path.read_text(encoding="utf-8-sig"))
def check():
    for d in ("inbox","receipts","claimed","jobs"):
        plain(ROOT/d)
    need(sha(ROOT/"CC_QUEUE_TEST.dwg")==PIN,"fixture changed")
def path_for(folder,jid):
    need(re.fullmatch("[a-f0-9]{32}",jid),"invalid id")
    return ROOT/folder/(jid+".json")
def validate(lines,circles):
    need(isinstance(lines,list) and isinstance(circles,list) and len(lines)+len(circles)<=200,"invalid count")
    for size,rows in [(4,lines),(3,circles)]:
        for row in rows:
            need(isinstance(row,list) and len(row)==size and all(type(v) in (float,int) and math.isfinite(v) for v in row),"invalid coordinates")
            x,y=row[:2]
            if size==4:
                a,b=row[2:]
                need(0<=x<=10000 and 0<=a<=10000 and 0<=y<=6000 and 0<=b<=6000 and max(abs(a-x),abs(b-y))>=0.1,"line out of range")
            else:
                r=row[2]
                need(.1<=r<=min(x,10000-x,y,6000-y),"circle out of range")
def submit(owner,key,op,lines,circles):
    check()
    need(owner in ("Codex","Waew") and re.fullmatch("[a-zA-Z0-9_-]{1,60}",key),"bad owner or key")
    need(op in ("inspect","write","write_plot","replot_calibration") and (op in ("inspect","replot_calibration"))== (not lines and not circles),"operation/geometry mismatch")
    if op=="replot_calibration":
        need(status()["host"].get("version")=="R02","QueueR02 host required")
    validate(lines,circles)
    jid=hashlib.sha256(("CCQ1/"+owner+"/"+key).encode()).hexdigest()[:32]
    data=dict(schema="CCQ1",owner=owner,id=jid,source_sha256=PIN,operation=op,lines=lines,circles=circles)
    payload=json.dumps(data,separators=(",",":"),allow_nan=False).encode()
    for d in ("claimed","inbox"):
        p=path_for(d,jid)
        if p.exists():
            need(sha(p)==hashlib.sha256(payload).hexdigest().upper(),"key already bound to another request")
            return dict(id=jid,state="NO_OP",owner=owner)
    need(not path_for("receipts",jid).exists() and not (ROOT/"jobs"/jid).exists(),"id already used")
    temp=ROOT/"inbox"/(uuid.uuid4().hex+".pending")
    with temp.open("xb") as f:
        f.write(payload);f.flush();os.fsync(f.fileno())
    os.rename(temp,path_for("inbox",jid))
    return dict(id=jid,state="QUEUED",owner=owner)
def verify(jid):
    check()
    receipt=load(path_for("receipts",jid))
    claim=path_for("claimed",jid)
    job=load(claim)
    need(receipt["schema"]=="CCQ1_RESULT" and receipt["id"]==job["id"]==jid and receipt["requestHash"]==sha(claim)
         and receipt["fixture_sha256"]==job["source_sha256"]==PIN and receipt["owner"]==job["owner"]
         and receipt["operation"]==job["operation"] and receipt["release_authorized"] is False,"receipt mismatch")
    partial=receipt["status"]=="HOLD_PLOT"
    need(receipt["status"]=="EXECUTED_REVIEW_REQUIRED" or
         (partial and job["operation"] in ("write_plot","replot_calibration")),str(receipt.get("reason")))
    p=receipt["payload"]
    need(p["units"]==4 and p["layout"]=="Model","unit/layout mismatch")
    result=dict(id=jid,owner=job["owner"],release_authorized=False,status="READBACK_ONLY")
    if job["operation"]=="replot_calibration":
        parent=p["fromJob"]
        old=path_for("claimed",parent)
        original=load(path_for("receipts",parent))
        need(original["id"]==parent and original["owner"]==job["owner"] and
             original["requestHash"]==sha(old) and original["payload"]["dwgHash"]==
             p["dwgHash"]==sha(ROOT/"jobs"/parent/"result.dwg"),"parent mismatch")
        job=load(old)
        job["operation"]="write_plot"
    if job["operation"]!="inspect":
        out=ROOT/"jobs"/jid/"result.dwg"
        need(str(out)==p["output"] and sha(out)==p["dwgHash"] and p["reopened"] is True,"dwg drift")
        need(len(set(p["handles"]))==len(job["lines"])+len(job["circles"]),"count mismatch")
        with out.open("rb") as f:
            need(f.read(6)==b"AC1032","dwg header")
        result.update(dwg=str(out),handles=p["handles"])
    if job["operation"]=="write_plot":
        if partial:
            need(p["plotHold"] and not p["pdfHash"],"ambiguous plot status")
            result.update(status="HOLD_PLOT",reason=p["plotHold"])
            return result
        pdf=ROOT/"jobs"/jid/"result.pdf"
        need(str(pdf)==p["pdf"] and sha(pdf)==p["pdfHash"] and p["plotHold"] is None,"pdf drift")
        import pypdfium2
        with pypdfium2.PdfDocument(str(pdf)) as f:
            need(len(f)==1 and all(abs(u*25.4/72-v)<.5 for u,v in zip(f[0].get_size(),(420,297))),"not A3 landscape")
            bitmap=f[0].render(scale=2)
            need(sum(c<200 for c in bytes(bitmap.buffer))>80,"blank plot")
            from witness import measure_witness
            w=(-1000,-1000,11000,7000,50)
            axes=[]
            for x,y,a,b in job['lines']:
                if math.hypot(a-x,b-y)>=1250:
                    axes.append(measure_witness(f[0],w,[(x,y),(a,b)]))
            result.update(pdf=str(pdf),measured_mm=axes,status="VISUAL_REVIEW_REQUIRED" if axes else "HOLD_SCALE")
    return result
def status():
    check()
    host=ROOT/"host.json"
    state=load(host) if host.exists() else dict(state="NO_HEARTBEAT")
    if host.exists():
        state["age_seconds"]=int(dt.datetime.now().timestamp()-host.stat().st_mtime)
        if state['age_seconds']>30:
            state["state"]="STALE_OR_BUSY"
    return dict(host=state,pending=[p.stem for p in (ROOT/"inbox").glob("*.json")],
        unfinished=[p.stem for p in (ROOT/"claimed").glob("*.json") if not (ROOT/"receipts"/p.name).exists()],
        receipts=[p.stem for p in (ROOT/"receipts").glob("*.json")])
if __name__=="__main__":
    a=argparse.ArgumentParser()
    a.add_argument("action",choices=("inspect","write","write_plot","replot_calibration","status","verify"))
    a.add_argument("--owner",choices=("Codex","Waew"))
    a.add_argument("--key",default="")
    a.add_argument("--id",default="")
    a.add_argument("--lines",default="[]")
    a.add_argument("--circles",default="[]")
    args=a.parse_args()
    try:
        if args.action=="status":result=status()
        elif args.action=="verify":result=verify(args.id)
        else:result=submit(args.owner,args.key,args.action,json.loads(args.lines),json.loads(args.circles))
        print(json.dumps(result,indent=2))
        if str(result.get("status","")).startswith("HOLD"):
            sys.exit(2)
    except Exception as exc:
        print(json.dumps(dict(status="HOLD",reason=str(exc))))
        sys.exit(2)
