import contextlib
import threading
import time

import ezdxf
import pytest

import autocad_mcp_server as srv


class FakeLayer:
    def __init__(
        self,
        name: str,
        on: bool = True,
        frozen: bool = False,
        locked: bool = False,
        color: int = 7,
        linetype: str = "Continuous",
        lineweight: int = -3,
        plottable: bool = True,
    ):
        self.Name = name
        self.LayerOn = on
        self.Freeze = frozen
        self.Lock = locked
        self.color = color
        self.Linetype = linetype
        self.Lineweight = lineweight
        self.Plottable = plottable


class FakeLayers:
    def __init__(self, layers):
        self._layers = list(layers)

    @property
    def Count(self) -> int:
        return len(self._layers)

    def Item(self, idx: int):
        return self._layers[idx]

    def Add(self, name: str):
        for lyr in self._layers:
            if lyr.Name.casefold() == name.casefold():
                return lyr
        lyr = FakeLayer(name)
        self._layers.append(lyr)
        return lyr


class FakeViewport:
    def __init__(self, handle: str, frozen_layers=None):
        self.Handle = handle
        self.ObjectName = "AcDbViewport"
        self.updated = False
        frozen = list(frozen_layers or [])
        self._xd_types = (
            [1001, 1000, 1002, 1070, 1002]
            + [1003] * len(frozen)
            + [1002, 1002]
        )
        self._xd_vals = (
            ["ACAD", "MVIEW", "{", 16, "{"]
            + frozen
            + ["}", "}"]
        )

    def GetXData(self, app_name: str):
        assert app_name == "ACAD"
        return tuple(self._xd_types), tuple(self._xd_vals)

    def SetXData(self, xd_types, xd_vals):
        t_list = list(getattr(xd_types, "value", xd_types))
        v_list = list(getattr(xd_vals, "value", xd_vals))
        self._xd_types = t_list
        self._xd_vals = v_list

    def Update(self):
        self.updated = True


class FakeBlock:
    def __init__(self, name: str, items=None, is_xref: bool = False, path: str = ""):
        self.Name = name
        self._items = list(items or [])
        self.IsXRef = is_xref
        self.Path = path
        self.reloaded = 0
        self.unloaded = 0
        self.detached = 0

    @property
    def Count(self) -> int:
        return len(self._items)

    def Item(self, idx: int):
        return self._items[idx]

    def Reload(self):
        self.reloaded += 1

    def Unload(self):
        self.unloaded += 1

    def Detach(self):
        self.detached += 1


class FakeBlocks:
    def __init__(self, blocks):
        self._blocks = list(blocks)

    @property
    def Count(self) -> int:
        return len(self._blocks)

    def Item(self, idx: int):
        return self._blocks[idx]


class FakeLayout:
    def __init__(self, name: str, model_type: bool = False, items=None):
        self.Name = name
        self.ModelType = model_type
        self.Block = FakeBlock(f"*{name}", items=items or [])


class FakeLayouts:
    def __init__(self, layouts):
        self._layouts = list(layouts)
        self.Count = len(self._layouts)

    def Item(self, idx: int):
        return self._layouts[idx]


class FakeEntity:
    def __init__(
        self,
        handle: str,
        object_name: str,
        layer: str,
        bbox,
        closed=None,
        area=None,
        length=None,
        text=None,
        name=None,
    ):
        self.Handle = handle
        self.ObjectName = object_name
        self.Layer = layer
        self._bbox = bbox
        if closed is not None:
            self.Closed = closed
        if area is not None:
            self.Area = area
        if length is not None:
            self.Length = length
        if text is not None:
            self.TextString = text
        if name is not None:
            self.Name = name
            self.EffectiveName = name

    def GetBoundingBox(self):
        return (self._bbox[0], self._bbox[1], 0.0), (self._bbox[2], self._bbox[3], 0.0)


class FakeDoc:
    def __init__(self, full_name="C:\\work\\test.dwg", layers=None, layouts=None, blocks=None, ms_items=None):
        self.FullName = full_name
        self.Layers = FakeLayers(layers or [FakeLayer("0")])
        self._layouts = layouts or [FakeLayout("Model", model_type=True)]
        self.Layouts = FakeLayouts(self._layouts)
        self.Blocks = FakeBlocks(blocks or [])
        self.ModelSpace = FakeBlock("*Model_Space", items=ms_items or [])
        self._vars = {"CMDACTIVE": 0, "CLAYER": "0", "FILEDIA": 1, "CMDDIA": 1, "ATTDIA": 1, "ATTREQ": 1}
        self.undo_starts = 0
        self.undo_ends = 0
        self.regens = 0

    def GetVariable(self, name: str):
        return self._vars[name]

    def SetVariable(self, name: str, val):
        self._vars[name] = val

    def StartUndoMark(self):
        self.undo_starts += 1

    def EndUndoMark(self):
        self.undo_ends += 1

    def Regen(self, mode: int):
        self.regens += 1


class FakeAcad:
    def __init__(self, doc: FakeDoc):
        self.ActiveDocument = doc


def _patch_session(monkeypatch, acad: FakeAcad, doc: FakeDoc):
    @contextlib.contextmanager
    def _fake_session(auto_cancel_active: bool = True):
        yield acad, doc

    monkeypatch.setattr(srv, "autocad_session", _fake_session)


def test_manage_viewport_layers_freeze_thaw_reset_and_global(monkeypatch):
    sheet_vp = FakeViewport("VP0")
    vp1 = FakeViewport("VP1")
    vp2 = FakeViewport("VP2")
    layers = [
        FakeLayer("0"),
        FakeLayer("A-WALL"),
        FakeLayer("A-FURN", on=False, frozen=True),
        FakeLayer("XREF|ID-FUR", on=False, frozen=True),
        FakeLayer("I-FURN-BILT", on=True, frozen=True),
    ]
    layouts = [
        FakeLayout("Model", model_type=True),
        FakeLayout("MASTER", model_type=False, items=[sheet_vp, FakeViewport("VP_M")]),
        FakeLayout("ID-103 WALL & FLOOR", model_type=False, items=[sheet_vp, vp1, vp2]),
    ]
    doc = FakeDoc(layers=layers, layouts=layouts)
    acad = FakeAcad(doc)
    _patch_session(monkeypatch, acad, doc)

    res = srv.manage_viewport_layers(
        layout_name="ID-103 WALL & FLOOR",
        action="freeze",
        layer_patterns="*FUR*,*BUILT*,*BILT*",
        ensure_globally_visible=True,
    )
    assert res["matched_layers"] == ["A-FURN", "XREF|ID-FUR", "I-FURN-BILT"]
    assert res["globally_unfrozen_count"] == 3
    assert len(res["viewports"]) == 2
    assert res["viewports"][0]["frozen_after"] == ["A-FURN", "XREF|ID-FUR", "I-FURN-BILT"]
    assert doc.Layers.Item(2).LayerOn is True
    assert doc.Layers.Item(2).Freeze is False
    assert doc.undo_starts == 1 and doc.undo_ends == 1
    assert doc.regens == 1

    # Deduplication on repeat freeze
    res2 = srv.manage_viewport_layers("ID-103 WALL & FLOOR", action="freeze", layer_patterns="A-FURN")
    assert res2["viewports"][0]["frozen_count"] == 3

    # Thaw subset
    res3 = srv.manage_viewport_layers("ID-103 WALL & FLOOR", action="thaw", layer_patterns="XREF|*")
    assert res3["viewports"][0]["frozen_after"] == ["A-FURN", "I-FURN-BILT"]

    # Reset all
    res4 = srv.manage_viewport_layers("ID-103 WALL & FLOOR", action="reset")
    assert res4["viewports"][0]["frozen_after"] == []


def test_manage_layers_list_create_update_and_clayer_guard(monkeypatch):
    doc = FakeDoc(layers=[FakeLayer("0"), FakeLayer("A-WALL", color=1)])
    doc.SetVariable("CLAYER", "0")
    _patch_session(monkeypatch, FakeAcad(doc), doc)

    listed = srv.manage_layers(action="list", pattern="A-*")
    assert listed["count"] == 1
    assert listed["layers"][0]["name"] == "A-WALL"

    created = srv.manage_layers(action="create", pattern="A-FURN", color=3, plottable=False)
    assert created["count"] == 1
    assert created["layers"][0]["color"] == 3
    assert created["layers"][0]["plottable"] is False

    updated = srv.manage_layers(action="update", pattern="*", frozen=True)
    assert any("CLAYER" in w for w in updated["warnings"])


def test_manage_xrefs_list_reload_and_detach_guard(monkeypatch):
    xref_blk = FakeBlock("XREF_PLAN", is_xref=True, path="./xref/plan.dwg")
    ms_items = [FakeEntity("H1", "AcDbBlockReference", "0", [0, 0, 10, 10], name="XREF_PLAN")]
    doc = FakeDoc(blocks=[xref_blk], ms_items=ms_items)
    _patch_session(monkeypatch, FakeAcad(doc), doc)

    listed = srv.manage_xrefs(action="list")
    assert listed["count"] == 1
    assert listed["xrefs"][0]["instances"] == 1

    reloaded = srv.manage_xrefs(action="reload", xref_names="XREF_*")
    assert reloaded["affected"] == ["XREF_PLAN"]
    assert xref_blk.reloaded == 1

    with pytest.raises(ValueError, match="Explicit non-wildcard"):
        srv.manage_xrefs(action="detach", xref_names="*")


def test_query_entities_filters_and_totals(monkeypatch):
    ms_items = [
        FakeEntity("E1", "AcDbPolyline", "A-AREA", [0, 0, 4, 5], closed=True, area=20.0, length=18.0),
        FakeEntity("E2", "AcDbMText", "A-ANNO", [1, 1, 3, 2], text="Lobby Lounge"),
        FakeEntity("E3", "AcDbLine", "A-FURN", [100, 100, 110, 100], length=10.0),
    ]
    doc = FakeDoc(ms_items=ms_items)
    _patch_session(monkeypatch, FakeAcad(doc), doc)

    res = srv.query_entities(layer_pattern="A-AREA,A-ANNO", bbox=[0, 0, 10, 10])
    assert res["matched_count"] == 2
    assert res["total_area"] == 20.0
    assert res["total_length"] == 18.0

    txt_res = srv.query_entities(text_contains="lounge")
    assert txt_res["matched_count"] == 1
    assert txt_res["entities"][0]["handle"] == "E2"


def test_batch_execute_undo_group_and_allowlist(monkeypatch):
    doc = FakeDoc(layers=[FakeLayer("0")])
    _patch_session(monkeypatch, FakeAcad(doc), doc)

    with pytest.raises(ValueError, match="not allowed"):
        srv.batch_execute([{"tool": "send_command_safe", "args": {"command_str": "LINE"}}])

    res = srv.batch_execute(
        [
            {"tool": "manage_layers", "args": {"action": "create", "pattern": "A-TEST", "color": 2}},
            {"tool": "manage_layers", "args": {"action": "list", "pattern": "A-TEST"}},
        ]
    )
    assert res["status"] == "completed"
    assert res["succeeded"] == 2
    assert res["undo_grouped"] is True
    assert doc.undo_starts >= 1 and doc.undo_starts == doc.undo_ends


def test_com_lock_reentrant_and_serializes_threads():
    events = []

    def worker(tag: str):
        with srv._COM_LOCK:
            with srv._COM_LOCK:
                events.append(f"{tag}-start")
                time.sleep(0.03)
                events.append(f"{tag}-end")

    t1 = threading.Thread(target=worker, args=("A",))
    t2 = threading.Thread(target=worker, args=("B",))
    t1.start()
    t2.start()
    t1.join()
    t2.join()
    assert events in (
        ["A-start", "A-end", "B-start", "B-end"],
        ["B-start", "B-end", "A-start", "A-end"],
    )


def test_headless_dxf_inspect_query_and_audit(tmp_path):
    dxf_file = tmp_path / "sample.dxf"
    doc = ezdxf.new("R2018")
    doc.header["$INSUNITS"] = 6
    doc.layers.add("A-WALL", color=1)
    doc.layers.add("A-AREA", color=3)
    msp = doc.modelspace()

    msp.add_lwpolyline([(0, 0), (4, 0), (4, 5), (0, 5)], close=True, dxfattribs={"layer": "A-AREA"})
    msp.add_circle((10, 10), radius=2.0, dxfattribs={"layer": "A-WALL"})
    msp.add_mtext("VIP Room", dxfattribs={"layer": "A-WALL", "insert": (2, 2)})
    msp.add_line((0, 0), (0, 0), dxfattribs={"layer": "0"})
    msp.add_text("", dxfattribs={"layer": "0", "insert": (0, 0)})

    for _ in range(2):
        h = msp.add_hatch(dxfattribs={"layer": "A-WALL"})
        h.paths.add_polyline_path([(0, 0), (2, 0), (2, 2), (0, 2)], is_closed=True)

    doc.saveas(dxf_file)

    insp = srv.dxf_inspect(str(dxf_file))
    assert insp["units"] == "m"
    assert insp["entity_count"] == 7

    q = srv.dxf_query_entities(str(dxf_file), layer_pattern="A-AREA", entity_types=["LWPOLYLINE"])
    assert q["matched_count"] == 1
    assert q["total_area"] == 20.0
    assert q["total_length"] == 18.0

    audit = srv.dxf_audit_quality(str(dxf_file))
    assert audit["passed"] is False
    assert audit["duplicate_hatch_count"] == 1
    assert audit["zero_length_line_count"] == 1
    assert audit["empty_text_count"] == 1
    assert audit["layer_zero_entities"] == 2
