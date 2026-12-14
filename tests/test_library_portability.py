import hashlib
from pathlib import Path

import pytest
import library_symbols as lib


def test_core_override_accepts_only_expected_executable(tmp_path, monkeypatch):
    core=tmp_path/"accoreconsole.exe"
    core.touch()
    monkeypatch.setenv("CADCOMPANION_CORE_CONSOLE",str(core))
    assert lib.resolve_core_console()==core.resolve()
    monkeypatch.setenv("CADCOMPANION_CORE_CONSOLE",str(tmp_path/"missing.exe"))
    assert lib.resolve_core_console() is None
    monkeypatch.setenv("CADCOMPANION_CORE_CONSOLE","accoreconsole.exe")
    with pytest.raises(ValueError,match="absolute"):
        lib.resolve_core_console()


def test_core_standard_install(tmp_path, monkeypatch):
    core=tmp_path/"Autodesk"/"AutoCAD 2026"/"accoreconsole.exe"
    core.parent.mkdir(parents=True)
    core.touch()
    monkeypatch.delenv("CADCOMPANION_CORE_CONSOLE",raising=False)
    monkeypatch.setenv("ProgramFiles",str(tmp_path))
    monkeypatch.delenv("ProgramW6432",raising=False)
    monkeypatch.setattr(lib.shutil,"which",lambda _:None)
    assert lib.resolve_core_console()==core.resolve()


def test_configured_donor_integrity_and_backend_hold(tmp_path, monkeypatch):
    blocks=tmp_path/"library"
    blocks.mkdir()
    donor=blocks/"SectionSYM.dwg"
    donor.write_bytes(b"mock donor; not a DWG")
    source=tmp_path/"source.dwg"
    source.write_bytes(b"mock drawing; no native call")
    target=tmp_path/"new.dwg"
    monkeypatch.setenv("CADCOMPANION_SYMBOL_DIR",str(blocks))
    monkeypatch.setenv("CADCOMPANION_CORE_CONSOLE",str(tmp_path/"accoreconsole.exe"))
    monkeypatch.setitem(lib.DONORS,"section",(donor.name,lib.sha(donor)))
    placement={"kind":"section","x":0,"y":0,"look":"N","layer":"A-ANNO","id":"A","sheet":"A-201","length":2000}
    def run(dry_run):
        return lib.run(str(source),lib.sha(source),str(target),[placement],dry_run,None)
    assert run(True)["status"]=="PREFLIGHT_ONLY"
    assert run(False)["status"]=="HOLD"
    assert not target.exists()
    donor.write_bytes(b"tampered")
    assert "fingerprint mismatch" in run(True)["reason"]
