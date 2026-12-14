"""No running CAD session required. Exercise the real dispatch and nested guards."""
import contextlib
from copy import deepcopy
from types import SimpleNamespace
from unittest.mock import MagicMock, call

import pytest

import autocad_mcp_server as srv


TARGET = r"K:\scratch\workshop.dwg"
OUTER = {"tool": "draw_polyline", "bind_handle_as": "outer",
         "args": {"points": [[0, 0], [10, 0], [10, 10], [0, 10]], "closed": True}}
BORE = {"tool": "draw_circle", "bind_handle_as": "bore", "args": {"x": 5, "y": 5, "radius": 2}}
FILL = {"tool": "draw_hatch_closed",
        "args": {"outer_handle": "$HANDLE:outer", "inner_handles": ["$HANDLE:bore"]}}
NOTE = {"tool": "draw_text", "bind_handle_as": "note", "args": {"x": 5, "y": 8, "height": 1, "text": "T1"}}
DIM = {"tool": "draw_aligned_dim", "bind_handle_as": "dim",
       "args": {"x1": 1, "y1": 3, "x2": 8, "y2": 3, "orientation": "horizontal", "precision": 4, "model_mm": True}}


@pytest.fixture
def cad(monkeypatch):
    doc = MagicMock(FullName=TARGET, ReadOnly=False)
    doc.GetVariable.side_effect = {"INSUNITS": 4, "CMDACTIVE": 0}.__getitem__
    doc.Layers.Count = 1
    doc.Layers.Item.return_value = SimpleNamespace(Name="A-CUT", color=3)
    model = doc.ModelSpace
    for index, method in enumerate(("AddLightWeightPolyline", "AddCircle", "AddText", "AddDimRotated", "AddHatch")):
        item = getattr(model, method).return_value
        item.Handle = f"A{index}"
        item.Layer = "0"
    model.AddDimRotated.return_value.Measurement = 7
    model.AddDimRotated.return_value.GetBoundingBox.side_effect = TypeError("no output parameters")
    model.AddHatch.return_value.Area = 87.4
    doc.HandleToObject.side_effect = {"A0": model.AddLightWeightPolyline.return_value, "A1": model.AddCircle.return_value}.__getitem__
    monkeypatch.setattr(srv.win32com.client, "VARIANT", lambda _type, items: items)
    acad = SimpleNamespace(ActiveDocument=doc, attachments=0)

    @contextlib.contextmanager
    def attach():
        acad.attachments += 1
        yield acad

    monkeypatch.setattr(srv, "_autocad_application", attach)
    return acad, doc


def test_preflight_then_real_binding_and_styles(cad):
    acad, doc = cad
    ops = [{"tool": "ensure_layer", "args": {"layer_name": "A-CUT", "color_index": 5}},
           OUTER, BORE, FILL, NOTE, DIM]
    snapshot = deepcopy(ops)
    report = srv.batch_execute(ops, dry_run=True)
    assert report["status"] == "validated" and acad.attachments == 0
    assert report["binding_names"] == ["outer", "bore", "note", "dim"]
    result = srv.batch_execute(ops, expected_full_path=TARGET)
    assert result["status"] == "completed", result
    assert acad.attachments == 1 and srv._BATCH_SESSION.get() is None
    assert result["handles"] == {"outer": "A0", "bore": "A1", "note": "A2", "dim": "A3"}
    assert result["results"][-1]["result"]["bbox"] is None
    assert doc.Layers.Item(0).color == 3
    assert doc.Layers.Add.call_args_list == [call("A-SECT-HTCH"), call("G-ANNO-DIMS")]
    model = doc.ModelSpace
    model.AddHatch.assert_called_once_with(1, "ANSI31", True)
    hatch = model.AddHatch.return_value
    hatch.AppendOuterLoop.assert_called_once_with([model.AddLightWeightPolyline.return_value])
    hatch.AppendInnerLoop.assert_called_once_with([model.AddCircle.return_value])
    dim = model.AddDimRotated.return_value
    assert dim.PrimaryUnitsPrecision == 4 and dim.UnitsFormat == 2
    assert dim.ScaleFactor == dim.LinearScaleFactor == 1
    assert ops == snapshot
    doc.StartUndoMark.assert_called_once()
    doc.EndUndoMark.assert_called_once()


@pytest.mark.parametrize("bad", [
    OUTER, FILL, dict(BORE, bind_handle_as="outer"), dict(NOTE, bind_handle_as=""),
    dict(NOTE, args={**NOTE["args"], "unexpected": 3}),
    dict(NOTE, args={**NOTE["args"], "text": "$HANDLE:outer"}),
    dict(NOTE, args={**NOTE["args"], "text": "two\nlines"}),
    dict(BORE, args={**BORE["args"], "radius": -1}),
    dict(BORE, args={**BORE["args"], "x": True}),
    dict(BORE, args={**BORE["args"], "y": float("nan")}),
    dict(BORE, args={"radius": 4}),
    dict(OUTER, bind_handle_as="second", args={"points": [[1, 2], [3]], "closed": True}),
    dict(OUTER, bind_handle_as="second", args={"points": [[1, 2], [1, 3], [1, 5]], "closed": True}),
    {"tool": "delete_entity_by_handle", "args": {"handle": "AC"}},
    {"tool": "ensure_layer", "args": {"layer_name": "A", "lineweight_mm": 0.33}},
])
def test_invalid_tail_cannot_partially_draw(cad, bad):
    acad, doc = cad
    with pytest.raises(ValueError):
        srv.batch_execute([OUTER, bad], expected_full_path=TARGET)
    assert acad.attachments == 0
    doc.StartUndoMark.assert_not_called()


def test_closed_boundary_and_forward_reference(cad):
    for ops in ([OUTER, FILL, BORE], [dict(OUTER, args={**OUTER["args"], "closed": False}), BORE, FILL]):
        with pytest.raises(ValueError, match="earlier closed"):
            srv.batch_execute(ops, dry_run=True)


def test_target_guards(cad):
    _, doc = cad
    with pytest.raises(ValueError, match="absolute"):
        srv.batch_execute([OUTER])
    with pytest.raises(RuntimeError, match="match"):
        srv.batch_execute([OUTER], TARGET + ".other")
    doc.ReadOnly = True
    with pytest.raises(RuntimeError, match="writable"):
        srv.batch_execute([OUTER], TARGET)
    doc.ReadOnly = False
    doc.GetVariable.side_effect = {"INSUNITS": 6, "CMDACTIVE": 0}.__getitem__
    with pytest.raises(RuntimeError, match="INSUNITS"):
        srv.batch_execute([OUTER], TARGET)
    doc.StartUndoMark.assert_not_called()


def test_switched_target_stops_and_records_handles(cad):
    acad, doc = cad
    def switch():
        acad.ActiveDocument = SimpleNamespace(FullName="other.dwg")
    doc.ModelSpace.AddCircle.return_value.Update.side_effect = switch
    result = srv.batch_execute([BORE, NOTE, DIM], TARGET, stop_on_error=False)
    assert result["status"] == "partial_or_failed"
    assert result["failed"] == result["succeeded"] == 1
    assert result["handles"] == {"bore": "A1"}
    doc.ModelSpace.AddText.assert_not_called()
    doc.EndUndoMark.assert_called_once()
    assert srv._BATCH_SESSION.get() is None


def test_layer_properties(cad, monkeypatch):
    _, doc = cad
    monkeypatch.setattr(srv, "_ensure_linetype", lambda doc, lt: "Continuous")
    with pytest.raises(RuntimeError, match="linetype"):
        srv.ensure_layer("New", linetype="HIDDEN2")
    doc.Layers.Add.assert_not_called()
    srv.ensure_layer("New", linetype="CONTINUOUS", lineweight_mm=0.35)
    assert doc.Layers.Add.return_value.Lineweight == 35
