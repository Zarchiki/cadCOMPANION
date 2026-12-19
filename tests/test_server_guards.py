import contextlib
from pathlib import Path
import pytest
import pywintypes

import agent_preflight_guard as guard
import autocad_mcp_server as srv


class FakeModelSpace:
    def __init__(self, count: int = 0):
        self.Count = count


class FakeLayout:
    def __init__(
        self,
        name: str,
        model_type: bool = False,
        config_name: str = "DWG To PDF.pc3",
        media: str = "ISO_A3_(420.00_x_297.00_MM)",
        style_sheet: str = "monochrome.ctb",
    ):
        self.Name = name
        self.ModelType = model_type
        self.ConfigName = config_name
        self.CanonicalMediaName = media
        self.StyleSheet = style_sheet


class FakeLayouts:
    def __init__(self, layouts):
        self._layouts = list(layouts)
        self.Count = len(self._layouts)

    def Item(self, idx: int):
        return self._layouts[idx]


class FakeDocuments:
    def __init__(self, docs=None):
        self._docs = list(docs or [])
        self.opened = []

    @property
    def Count(self) -> int:
        return len(self._docs)

    def Item(self, idx: int):
        return self._docs[idx]

    def Open(self, target: str, read_only: bool):
        doc = FakeDoc(full_name=target, read_only=read_only)
        self._docs.append(doc)
        self.opened.append((target, read_only))
        return doc


class FakePlot:
    def __init__(self, doc, content: bytes = b"%PDF-1.4\n%fake\n", ok: bool = True):
        self._doc = doc
        self._content = content
        self._ok = ok

    def PlotToFile(self, target: str) -> bool:
        if not self._ok:
            return False
        Path(target).write_bytes(self._content)
        return True


class FakeTextEnt:
    def __init__(self, text: str, obj_name: str = "AcDbMText"):
        self.ObjectName = obj_name
        self.TextString = text
        self.updated = False

    def Update(self):
        self.updated = True


class FakeDoc:
    def __init__(
        self,
        full_name: str = "",
        saved: bool = True,
        read_only: bool = False,
        cmdactive: int = 0,
        active_layout_name: str = "ID-209-00",
        layouts=None,
        model_count: int = 0,
        backgroundplot: int = 0,
        plot_content: bytes = b"%PDF-1.4\n%fake\n",
        plot_ok: bool = True,
    ):
        self.FullName = full_name
        self.Name = Path(full_name).name if full_name else "Drawing1.dwg"
        self.Saved = saved
        self.ReadOnly = read_only
        self.ModelSpace = FakeModelSpace(model_count)
        self._vars = {
            "CMDACTIVE": cmdactive,
            "FILEDIA": 1,
            "CMDDIA": 1,
            "ATTDIA": 1,
            "ATTREQ": 1,
            "BACKGROUNDPLOT": backgroundplot,
        }
        self._layouts = layouts or [
            FakeLayout("Model", model_type=True),
            FakeLayout(active_layout_name, model_type=False),
        ]
        self.Layouts = FakeLayouts(self._layouts)
        self.ActiveLayout = next(
            (l for l in self._layouts if l.Name == active_layout_name),
            self._layouts[0],
        )
        self.Plot = FakePlot(self, content=plot_content, ok=plot_ok)
        self._handles = {}

    def GetVariable(self, name: str):
        return self._vars[name]

    def SetVariable(self, name: str, val):
        self._vars[name] = val

    def HandleToObject(self, handle: str):
        return self._handles[handle]

    def SaveAs(self, target: str):
        Path(target).write_bytes(b"AC1032-fake-dwg")
        self.FullName = target
        self.Name = Path(target).name
        self.Saved = True


class FakeAcad:
    def __init__(self, doc: FakeDoc, docs=None):
        self.ActiveDocument = doc
        self.Documents = FakeDocuments(docs if docs is not None else [doc])


def _patch_session(monkeypatch, acad: FakeAcad, doc: FakeDoc):
    @contextlib.contextmanager
    def _fake_session(auto_cancel_active: bool = True):
        if auto_cancel_active:
            srv.ensure_command_idle(acad, doc)
        yield acad, doc

    @contextlib.contextmanager
    def _fake_app():
        yield acad

    monkeypatch.setattr(srv, "autocad_session", _fake_session)
    monkeypatch.setattr(srv, "_autocad_application", _fake_app)


def test_cancel_active_command_still_active(monkeypatch):
    doc = FakeDoc(full_name=r"C:\work\a.dwg", cmdactive=1)
    acad = FakeAcad(doc)
    _patch_session(monkeypatch, acad, doc)
    monkeypatch.setattr(srv, "force_escape_autocad", lambda presses=3: True)

    res = srv.cancel_active_command()
    assert res == {"os_escape_sent": True, "cmdactive_after": 1, "status": "STILL_ACTIVE"}


def test_get_running_autocad_progid_fallback(monkeypatch):
    calls = []
    sentinel = object()

    def _fake_get_active(progid):
        calls.append(progid)
        if progid == "AutoCAD.Application.25.1":
            return sentinel
        raise pywintypes.com_error(-2147221021, "Unavailable", None, None)

    monkeypatch.setenv("CAD_PROGID", "AutoCAD.Custom")
    monkeypatch.setattr(srv.win32com.client, "GetActiveObject", _fake_get_active)

    assert srv._get_running_autocad() is sentinel
    assert calls == ["AutoCAD.Custom", "AutoCAD.Application", "AutoCAD.Application.25.1"]


def test_open_drawing_relative_and_blank_active(monkeypatch, tmp_path):
    target = tmp_path / "sub" / "plan.dwg"
    target.parent.mkdir()
    target.write_bytes(b"dwg")

    blank = FakeDoc(full_name="", saved=True, model_count=0)
    acad = FakeAcad(blank, docs=[blank])
    _patch_session(monkeypatch, acad, blank)
    monkeypatch.chdir(tmp_path)

    res = srv.open_drawing("sub/plan.dwg", read_only=True)
    assert Path(res["path"]) == target
    assert res["read_only"] is True

    with pytest.raises(RuntimeError, match="already open"):
        srv.open_drawing(str(target), expected_active_path="")


def test_open_drawing_saved_doc_mismatch(monkeypatch, tmp_path):
    cur = tmp_path / "cur.dwg"
    nxt = tmp_path / "nxt.dwg"
    cur.write_bytes(b"dwg")
    nxt.write_bytes(b"dwg")

    doc = FakeDoc(full_name=str(cur))
    acad = FakeAcad(doc)
    _patch_session(monkeypatch, acad, doc)

    with pytest.raises(RuntimeError, match="did not match"):
        srv.open_drawing(str(nxt), expected_active_path=str(tmp_path / "other.dwg"))


def test_edit_text_by_handle_dry_run_and_guards(monkeypatch, tmp_path):
    dwg = tmp_path / "sheet.dwg"
    doc = FakeDoc(full_name=str(dwg))
    ent = FakeTextEnt("OLD")
    doc._handles["A1"] = ent
    acad = FakeAcad(doc)
    _patch_session(monkeypatch, acad, doc)

    preview = srv.edit_text_by_handle("A1", "NEW", expected_full_path=str(dwg), expected_text="OLD", dry_run=True)
    assert "Preview" in preview
    assert ent.TextString == "OLD"
    assert ent.updated is False

    with pytest.raises(RuntimeError, match="Text changed"):
        srv.edit_text_by_handle("A1", "NEW", expected_full_path=str(dwg), expected_text="WRONG")


def test_save_drawing_as_relative_guards_and_dialogs(monkeypatch, tmp_path):
    src = tmp_path / "source.dwg"
    src.write_bytes(b"dwg")
    existing = tmp_path / "exists.dwg"
    existing.write_bytes(b"dwg")

    doc = FakeDoc(full_name=str(src))
    acad = FakeAcad(doc)
    _patch_session(monkeypatch, acad, doc)

    with pytest.raises(FileExistsError):
        srv.save_drawing_as(str(src), "exists.dwg")

    other_dir = tmp_path / "other"
    other_dir.mkdir()
    with pytest.raises(ValueError, match="beside the source DWG"):
        srv.save_drawing_as(str(src), str(other_dir / "copy.dwg"))

    res = srv.save_drawing_as(str(src), "copy.dwg")
    assert Path(res["path"]) == tmp_path / "copy.dwg"
    assert res["bytes"] > 0
    assert doc.GetVariable("FILEDIA") == 1


def test_plot_active_layout_pdf_relative_and_guards(monkeypatch, tmp_path):
    cad_dir = tmp_path / "cad"
    out_dir = tmp_path / "05_Output"
    cad_dir.mkdir()
    out_dir.mkdir()
    src = cad_dir / "main.dwg"
    src.write_bytes(b"dwg")

    doc = FakeDoc(full_name=str(src), active_layout_name="ID-209-00")
    acad = FakeAcad(doc)
    _patch_session(monkeypatch, acad, doc)

    res = srv.plot_active_layout_pdf(str(src), "id-209-00", "../05_Output/out.pdf")
    assert Path(res["path"]) == out_dir / "out.pdf"
    assert res["layout"] == "ID-209-00"
    assert doc.GetVariable("FILEDIA") == 1

    with pytest.raises(FileExistsError):
        srv.plot_active_layout_pdf(str(src), "ID-209-00", "../05_Output/out.pdf")

    doc_bg = FakeDoc(full_name=str(src), backgroundplot=1)
    _patch_session(monkeypatch, FakeAcad(doc_bg), doc_bg)
    with pytest.raises(RuntimeError, match="Foreground plotting"):
        srv.plot_active_layout_pdf(str(src), "ID-209-00", "../05_Output/bg.pdf")

    doc_bad_pdf = FakeDoc(full_name=str(src), plot_content=b"NOTPDF")
    _patch_session(monkeypatch, FakeAcad(doc_bad_pdf), doc_bad_pdf)
    with pytest.raises(RuntimeError, match="valid PDF header"):
        srv.plot_active_layout_pdf(str(src), "ID-209-00", "../05_Output/bad.pdf")


def test_switch_layout(monkeypatch, tmp_path):
    src = tmp_path / "main.dwg"
    doc = FakeDoc(
        full_name=str(src),
        active_layout_name="ID-209-00",
        layouts=[
            FakeLayout("Model", model_type=True),
            FakeLayout("ID-209-00", model_type=False),
            FakeLayout("ID-209-01", model_type=False),
        ],
    )
    acad = FakeAcad(doc)
    _patch_session(monkeypatch, acad, doc)

    res = srv.switch_layout(str(src), "id-209-01")
    assert res == {"previous_layout": "ID-209-00", "active_layout": "ID-209-01", "is_model": False}

    with pytest.raises(ValueError, match="Layout not found"):
        srv.switch_layout(str(src), "NO-SUCH-TAB")


def test_preflight_guard_portable_state_file(monkeypatch, tmp_path):
    state_path = tmp_path / "custom_state.json"
    monkeypatch.setenv("CADCOMPANION_STATE_FILE", str(state_path))

    updated = guard.update_project_state({"active_sheet": "ID-209-00"})
    assert updated["active_sheet"] == "ID-209-00"
    assert state_path.exists()
    assert guard.load_project_state()["active_sheet"] == "ID-209-00"

class DialogDoc(FakeDoc):
    sysvars = ("FILEDIA", "CMDDIA", "ATTDIA", "ATTREQ")

    def __init__(self):
        super().__init__()
        self._vars.update(BLOCKEDITOR=0, ATTDIA=0)
        self.history = []
        self.fail_get = set()
        self.fail_setup = set()
        self.fail_restore = set()
        self.ignore_restore = set()
        self.ignore_setup = set()

    def GetVariable(self, name):
        if name in self.fail_get:
            raise OSError("simulated read failure")
        return super().GetVariable(name)

    def SetVariable(self, name, val):
        self.history.append((name, val))
        if val == 1 and name in self.fail_restore:
            raise OSError("simulated restore failure")
        if (val == 1 and name in self.ignore_restore) or (
            val == 0 and name in self.ignore_setup
        ):
            return
        super().SetVariable(name, val)
        if val == 0 and name in self.fail_setup:
            raise OSError("simulated setup failure after applying value")

    def SendCommand(self, command):
        pytest.fail(f"the operator's command line must not be touched: {command!r}")


@pytest.mark.parametrize("editor_active", [True, False], ids=["active", "unknown"])
def test_create_block_never_exits_or_saves_block_editor(monkeypatch, editor_active):
    doc = DialogDoc()
    if editor_active:
        doc._vars["BLOCKEDITOR"] = 1
    else:
        doc.fail_get.add("BLOCKEDITOR")
    _patch_session(monkeypatch, FakeAcad(doc), doc)
    expected = "BLOCK_EDITOR_ACTIVE" if editor_active else "BLOCK_EDITOR_STATE_UNKNOWN"
    with pytest.raises(RuntimeError, match=expected):
        srv.create_block_with_attributes("Example")
    assert doc.history == []


@pytest.mark.parametrize("action_fails", [False, True])
def test_dialog_restore_on_success_and_operation_error(action_fails):
    doc = DialogDoc()
    original = dict(doc._vars)

    def run():
        with srv.suppress_autocad_dialogs(doc):
            assert all(doc.GetVariable(v) == 0 for v in doc.sysvars)
            if action_fails:
                raise ValueError("test operation error")

    if action_fails:
        with pytest.raises(ValueError, match="test operation error"):
            run()
    else:
        run()
    assert doc._vars == original
    assert not any(var == "ATTDIA" for var, _ in doc.history)


def test_dialog_never_changes_settings_when_snapshot_is_incomplete():
    doc = DialogDoc()
    doc.fail_get.add("ATTREQ")
    with pytest.raises(RuntimeError, match="DIALOG_PRECHECK_FAILED.*ATTREQ"):
        with srv.suppress_autocad_dialogs(doc):
            pytest.fail("operation ran without original values")
    assert doc.history == []


@pytest.mark.parametrize("case", ["after_write", "ignored_write"])
def test_dialog_setup_failure_prevents_action_and_restores(case):
    doc = DialogDoc()
    original = dict(doc._vars)
    if case == "after_write":
        doc.fail_setup.add("CMDDIA")
    else:
        doc.ignore_setup.add("CMDDIA")
    with pytest.raises(RuntimeError, match="DIALOG_SETUP_FAILED.*CMDDIA"):
        with srv.suppress_autocad_dialogs(doc):
            pytest.fail("operation ran with incomplete dialog setup")
    assert doc._vars == original


@pytest.mark.parametrize("restore_failure", ["set_error", "ignored_write", "read_error"])
def test_dialog_restore_reports_failure_and_attempts_remaining_vars(restore_failure):
    doc = DialogDoc()
    with pytest.raises(srv.DialogRestoreError, match="DIALOG_RESTORE_UNVERIFIED.*ATTREQ") as caught:
        with srv.suppress_autocad_dialogs(doc):
            if restore_failure == "set_error":
                doc.fail_restore.add("ATTREQ")
            elif restore_failure == "ignored_write":
                doc.ignore_restore.add("ATTREQ")
            else:
                doc.fail_get.add("ATTREQ")
    assert "may already have changed" in str(caught.value)
    assert doc._vars["CMDDIA"] == doc._vars["FILEDIA"] == 1


def test_save_as_reports_unverified_restore_without_replaying(monkeypatch, tmp_path):
    doc = DialogDoc()
    doc.FullName = str(tmp_path / "source.dwg")
    doc.Name = "source.dwg"
    Path(doc.FullName).write_bytes(b"source")
    _patch_session(monkeypatch, FakeAcad(doc), doc)
    calls = []
    save_as = doc.SaveAs

    def save_once(path):
        calls.append(path)
        save_as(path)
        doc.fail_restore.add("FILEDIA")

    monkeypatch.setattr(doc, "SaveAs", save_once)
    with pytest.raises(srv.DialogRestoreError, match="DIALOG_RESTORE_UNVERIFIED.*FILEDIA"):
        srv.save_drawing_as(expected_full_path=str(tmp_path / "source.dwg"), destination="revision.dwg")
    assert calls == [str(tmp_path / "revision.dwg")]
    assert (tmp_path / "revision.dwg").exists()
    assert (tmp_path / "source.dwg").read_bytes() == b"source"
