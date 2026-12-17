"""C2 DEV: one COM owner for connection probes; never run drawing writers here."""
import atexit
import os
import queue
import re
import threading
import time
import win32com.client
import pythoncom
import pywintypes

BUSY = {0x80010001, 0x8001010A}
DISCONNECTED = {0x80010108, 0x800706BA, 0x800706BF}
ABSENT = {0x800401E3, 0x800401F3, 0x80040154}
READ_PROFILES = {
    # First call plus explicit delays. Total caller time also bounds a hung COM call.
    "quick": ((0.10, 0.20), 1.25),
    "recover_read": ((0.20, 0.35, 0.55, 0.80, 1.0, 1.0), 5.5),
}

def report(status, **kw):
    return {"backend":"live_com", "status":status, "write_authorized":False,
            "automatic_replay":False, **kw}


def _windows_connection_context():
    """Describe whether the current worker is on the interactive default desktop."""
    import ctypes as c
    from ctypes import wintypes as w
    try:
        user=c.WinDLL("user32",use_last_error=True)
        kern=c.WinDLL("kernel32",use_last_error=True)
        adv=c.WinDLL("advapi32",use_last_error=True)
        user.GetThreadDesktop.argtypes=(w.DWORD,)
        user.GetThreadDesktop.restype=w.HANDLE
        user.GetUserObjectInformationW.argtypes=(w.HANDLE,c.c_int,w.LPVOID,w.DWORD,c.POINTER(w.DWORD))
        kern.GetCurrentProcess.restype=w.HANDLE
        kern.CloseHandle.argtypes=(w.HANDLE,)
        adv.OpenProcessToken.argtypes=(w.HANDLE,w.DWORD,c.POINTER(w.HANDLE))
        adv.IsTokenRestricted.argtypes=(w.HANDLE,)
        desktop=user.GetThreadDesktop(kern.GetCurrentThreadId())
        buf=c.create_unicode_buffer(256)
        n=w.DWORD()
        label=buf.value if user.GetUserObjectInformationW(desktop,2,buf,c.sizeof(buf),c.byref(n)) else None
        token=w.HANDLE()
        restricted=None
        if adv.OpenProcessToken(kern.GetCurrentProcess(),8,c.byref(token)):
            try:restricted=bool(adv.IsTokenRestricted(token))
            finally:kern.CloseHandle(token)
        # Avoid returning internal desktop names or user identity in tool results.
        return {"interactive_desktop": None if label is None else label.casefold()=="default",
                "restricted_process":restricted}
    except (OSError,AttributeError):
        return {"interactive_desktop":None,"restricted_process":None}


def _with_connection_context(result, context=None):
    if context is None:
        context=_windows_connection_context()
    result={**result,"windows_context":context}
    if result["status"]=="COM_NOT_REGISTERED" and context.get("interactive_desktop") is False:
        result.update(status="COM_NOT_VISIBLE_FROM_THIS_DESKTOP",
                      next_check="Use the existing trusted local client in the interactive Windows session. Do not restart AutoCAD for this result alone.")
    elif result["status"]=="NO_ACTIVE_DRAWING":
        result["connected"]=True
        result["next_check"]="Open an authorized DWG in this existing AutoCAD session to verify the target; never open it automatically."
    return result


def key(p):
    return os.path.normcase(os.path.normpath(p))

def observe(expected, get_active=win32com.client.GetActiveObject):
    """Run entirely on the COM owner. Never launches or stores a COM object."""
    preferred=os.environ.get("CAD_PROGID","").strip()
    if preferred and not re.fullmatch(r"AutoCAD\.Application(?:\.\d+(?:\.\d+)?)?",preferred,re.I):
        return report("INVALID_CAD_PROGID")
    progids=(preferred,) if preferred else ("AutoCAD.Application.25.1","AutoCAD.Application.25","AutoCAD.Application")
    attempted=[]
    for prog in progids:
        try:
            acad=get_active(prog)
        except pywintypes.com_error as exc:
            code=exc.hresult & 0xffffffff
            attempted.append({"progid":prog,"hresult":f"0x{code:08X}"})
            if code in ABSENT:
                continue
            if code in BUSY:
                return report("AUTOCAD_BUSY", probes=attempted)
            if code in DISCONNECTED:
                return report("COM_DISCONNECTED", probes=attempted)
            return report("COM_UNAVAILABLE", probes=attempted)
        version=str(acad.Version)
        try:
            doc_count=int(acad.Documents.Count)
        except AttributeError:
            return report("AUTOCAD_BUSY",autocad_version=version,detail="Documents.Count AttributeError (Start tab or COM call rejected)")
        if doc_count==0:
            return report("NO_ACTIVE_DRAWING",autocad_version=version)
        doc=acad.ActiveDocument
        p=str(doc.FullName or "")
        state=int(doc.GetVariable("CMDACTIVE"))
        if state:
            return report("AUTOCAD_BUSY",autocad_version=version,cmdactive=state,operator_command_active=True)
        if int(doc.GetVariable("BLOCKEDITOR")):
            return report("BLOCK_EDITOR_ACTIVE",autocad_version=version)
        if key(str(acad.ActiveDocument.FullName or ""))!=key(p):
            return report("DRAWING_CHANGED",autocad_version=version)
        if not os.path.isabs(p) or os.path.splitext(p)[1].lower()!=".dwg":
            return report("DRAWING_NOT_SAVED_AS_DWG",autocad_version=version)
        if expected is not None and key(expected)!=key(p):
            return report("DRAWING_MISMATCH",autocad_version=version,target_verified=False)
        return report("READY_TO_INSPECT",autocad_version=version,
                      target_verified=expected is not None,read_only=bool(doc.ReadOnly))
    return report("COM_NOT_REGISTERED",probes=attempted)

def rollout(expected, mode, *, probe=observe, lock, deadline, cancelled, now=time.monotonic):
    pauses,_=READ_PROFILES[mode]
    for i in range(len(pauses)+1):
        if cancelled.is_set() or now()>=deadline:
            return report("PROBE_DEADLINE",checks=i)
        if not lock.acquire(blocking=False):
            return report("LOCAL_CAD_OPERATION_IN_PROGRESS",checks=i)
        try:
            try:
                result=probe(expected)
            except pywintypes.com_error as exc:
                code=exc.hresult & 0xffffffff
                state="AUTOCAD_BUSY" if code in BUSY else "COM_DISCONNECTED" if code in DISCONNECTED else "COM_UNAVAILABLE"
                result=report(state,hresult=f"0x{code:08X}")
        finally:
            lock.release()
        if cancelled.is_set() or now()>=deadline:
            return report("PROBE_DEADLINE",checks=i+1)
        retry=result["status"]=="AUTOCAD_BUSY" and not result.get("operator_command_active")
        if mode=="recover_read":
            retry|=result["status"] in {"COM_NOT_REGISTERED","COM_DISCONNECTED"}
        if not retry or i==len(pauses):
            return {**result,"checks":i+1,"probe_mode":mode}
        if cancelled.wait(min(pauses[i], max(0.0,deadline-now()))):
            return report("PROBE_DEADLINE",checks=i+1)

class ProbeWorker:
    """At most one accepted read. Timed-out calls keep the slot until COM returns."""
    def __init__(self):
        self.q=queue.Queue(maxsize=1)
        self.slot=threading.Lock()
        self.closed=threading.Event()
        self.thread=threading.Thread(target=self._serve,name="cadcompanion-connection-sta",daemon=True)
        self.thread.start()

    def _serve(self):
        initialized=False
        try:
            try:
                pythoncom.CoInitializeEx(pythoncom.COINIT_APARTMENTTHREADED)
                initialized=True
            except pywintypes.com_error:
                pass
            while not self.closed.is_set():
                try:
                    fn,done,box=self.q.get(timeout=0.10)
                except queue.Empty:
                    if initialized:
                        pythoncom.PumpWaitingMessages()
                    continue
                try:
                    box.append(fn() if initialized else report("COM_WORKER_INIT_FAILED"))
                except Exception:
                    box.append(report("COM_PROBE_FAILED"))
                finally:
                    self.slot.release()
                    done.set()
        finally:
            if initialized:
                pythoncom.CoUninitialize()

    def submit(self, fn, timeout):
        if self.closed.is_set() or not self.thread.is_alive():
            return report("COM_WORKER_UNAVAILABLE")
        if not self.slot.acquire(blocking=False):
            return report("PROBE_IN_FLIGHT")
        cancel=threading.Event()
        done=threading.Event()
        box=[]
        end=time.monotonic()+timeout
        self.q.put_nowait((lambda:fn(end,cancel),done,box))
        if not done.wait(timeout):
            cancel.set()
            return report("PROBE_DEADLINE",operation_may_still_be_in_flight=True)
        return box[0]

    def close(self):
        self.closed.set()

_worker=None
_start=threading.Lock()
def connection_probe(expected, mode, com_lock):
    global _worker
    if mode not in READ_PROFILES:
        return report("INVALID_MODE")
    if expected is not None and (not isinstance(expected,str) or not os.path.isabs(expected) or
                                os.path.splitext(expected)[1].lower()!=".dwg"):
        return report("INVALID_EXPECTED_PATH")
    with _start:
        if _worker is None:
            _worker=ProbeWorker()
            atexit.register(_worker.close)
        selected=_worker
    def observe_in_context(path):
        return _with_connection_context(observe(path))

    return selected.submit(lambda deadline,cancelled: rollout(expected,mode,probe=observe_in_context,lock=com_lock,
                                      deadline=deadline,cancelled=cancelled),
                           READ_PROFILES[mode][1])
