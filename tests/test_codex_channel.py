import hashlib
import json
import os
import sys

import ezdxf
import pytest
import cadcompanion_codex as channel


@pytest.fixture
def drawing(tmp_path, monkeypatch):
    monkeypatch.setenv(channel.ROOT_ENV, str(tmp_path))
    doc = ezdxf.new()
    doc.modelspace().add_line((0, 0), (300, 0))
    p = tmp_path / "sample.dxf"
    doc.saveas(p)
    return p


@pytest.mark.parametrize("action", ["inspect", "query", "audit"])
def test_read(drawing, action):
    original = drawing.read_bytes()
    result = channel.read_dxf(action, drawing.name)
    assert result["sha256"] == hashlib.sha256(original).hexdigest()
    assert drawing.read_bytes() == original
    assert result["result"]["path"] == drawing.name
    assert not result["cad_started"] and not result["release_authorized"]
    assert result["result"][{"inspect": "entity_count", "query": "matched_count", "audit": "passed"}[action]] == 1


@pytest.mark.parametrize("path", ["../other.dxf", "test.dwg", "x:y.dxf", "//server/share/file.dxf", "a. /x.dxf"])
def test_invalid_path(drawing, path):
    with pytest.raises(ValueError):
        channel.read_dxf("inspect", path)


def test_root_and_absolute(drawing, monkeypatch):
    with pytest.raises(ValueError):
        channel.read_dxf("audit", str(drawing))
    monkeypatch.delenv(channel.ROOT_ENV)
    with pytest.raises(ValueError):
        channel.read_dxf("audit", drawing.name)


def test_drift(drawing, monkeypatch):
    def change(_):
        drawing.write_bytes(b"changed")
        return {}
    monkeypatch.setattr(channel.headless_dxf, "inspect_dxf", change)
    with pytest.raises(ValueError, match="changed"):
        channel.read_dxf("inspect", drawing.name)


def test_cli(drawing, monkeypatch, capsys):
    monkeypatch.setattr(sys, "argv", ["cadcompanion-codex", "audit", drawing.name])
    channel.main()
    assert json.loads(capsys.readouterr().out)["result"]["passed"]
