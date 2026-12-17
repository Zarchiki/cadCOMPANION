# cadCOMPANION

[คู่มือภาษาไทยและวิธีเปลี่ยนช่องทาง](README.th.md) · [Build and run the .NET queue](https://github.com/Zarchiki/cadCOMPANION/blob/feature/cadcompanion-dotnet-queue/dotnet-queue/README.md)

**main · Stable v1.3.0** รองรับ Live COM และ DXF ส่วน [.NET Queue R02](https://github.com/Zarchiki/cadCOMPANION/tree/feature/cadcompanion-dotnet-queue) เป็นรุ่นทดลองแยกต่างหาก

## เลือกวิธีเชื่อมต่อ AutoCAD

| ช่องทาง | เหมาะกับงาน | เมื่อเชื่อมต่อไม่ได้ |
|---|---|---|
| [Live COM ผ่าน Desktop MCP](README.th.md#live-com) | อ่าน แก้ไข และพล็อต DWG สำเนาที่ได้รับอนุญาตบน Desktop ที่เชื่อม AutoCAD ได้ | หากมองไม่เห็น COM ใช้ .NET Queue สำหรับงานทดลองที่รองรับ |
| [.NET Queue R02](README.th.md#dotnet-queue) | โหลด DLL ครั้งเดียวต่อรอบ AutoCAD 2026 ให้ Codex และแววส่งคิวทดสอบเส้นและวงกลมบนสำเนาเปล่า | ถ้า NETLOAD ถูกบล็อก ให้ใช้ Live COM ที่ได้รับอนุญาต ห้ามลดการตั้งค่าความปลอดภัย |
| [DXF ออฟไลน์](README.th.md#offline-dxf) | อ่าน ค้นหา และตรวจสำเนา DXF เมื่อทั้งสองช่องทางใช้ไม่ได้ | งานเขียน DWG และพล็อตจริงยังต้องรอช่องทาง Native |

**สถานะทดลอง** รุ่น R01 เขียนและเปิด DWG กลับได้แล้ว แต่พล็อตติด `eNoMatchingMedia` รุ่น R02 ยังรอยืนยัน PDF จริง ก่อนเปลี่ยนช่องทางให้ตรวจไฟล์และใบรับงานเดิมเพื่อป้องกันการเขียนซ้ำ

[อ่านวิธีติดตั้ง ตัวอย่างคำสั่ง และการแก้ปัญหาฉบับภาษาไทย](README.th.md)

## Choose a connection

| Route | When to use it | If unavailable |
|---|---|---|
| Desktop MCP / Live COM | An authorized interactive Windows desktop can see the running AutoCAD instance. Use `connection_status` with a known working copy before using drawing tools. | If COM is invisible, try the [.NET queue](https://github.com/Zarchiki/cadCOMPANION/blob/feature/cadcompanion-dotnet-queue/dotnet-queue/README.md) for supported calibration jobs only. A busy application should finish its current command first. |
| .NET Queue R02 (development) | An operator can NETLOAD the local plug-in inside AutoCAD 2026. Codex and Waew submit bounded line/circle tests on a blank copy. | If loading is blocked, use an already authorized desktop MCP connection. If PDF plotting fails, preserve and inspect the saved DWG first. |
| Read-only DXF | Both native routes are unavailable, or inspection alone is sufficient. | Use an authorized DXF export. DWG writes and native plotting remain on hold. |

Before switching, check the queue, receipts, handles and existing files. Do not submit a second write for the same work. Do not change security settings to force a connection. The .NET queue source is on the separate development branch. The stable tag below does not include it.

**1.3.0 Stable** · Windows MCP servers for Antigravity and Codex over stdio.

### Connect either client

Install the tagged source in a Windows Python environment. Reinstall if you already have an earlier 1.3.0 checkout. A version-only update check cannot detect a new build with the same version.

```powershell
git clone --branch v1.3.0 https://github.com/Zarchiki/cadCOMPANION.git
cd cadCOMPANION
python -m pip install .
Get-Command cadcompanion, cadcompanion-codex
```

If an existing environment still points to an older build, run `python -m pip install --force-reinstall --no-deps .` after installing dependencies.
Use the absolute executable paths reported by Get-Command in the following examples.
Replace the sample review folder with a dedicated local folder of disposable DXF copies.

**Antigravity** — merge this entry into `mcp_config.json` for the desktop server (56 tools).
Only enable desktop access in an authorized environment. Start with tool discovery.
For a live session check, use `connection_status` with the expected disposable drawing path.

```json
{
  "mcpServers": {
    "cadcompanion": {
      "command": "D:/venv/Scripts/cadcompanion.exe",
      "args": [],
      "env": { "PYTHONUTF8": "1" }
    }
  }
}
```

**Codex** — add the restricted server to `config.toml`.

```toml
[mcp_servers.cadcompanion]
command = "D:/venv/Scripts/cadcompanion-codex.exe"
args = ["stdio"]

[mcp_servers.cadcompanion.env]
CADCOMPANION_DXF_ROOT = "D:/review-copies"
PYTHONUTF8 = "1"
```

Restart the client. Only `cad_read_dxf` should appear on this connection.
Try `{"action":"inspect","path":"plan.dxf"}` with an existing copy.
The server also supports `query` and `audit`. Keep the folder isolated from concurrent writers.
The client supplies a relative path. Missing configuration, redirected files and changed inputs
stop the read. Check the returned SHA-256 and `result.passed` for an audit.
This channel does not start AutoCAD, modify DWGs, plot, or grant release authority.
Both clients can use this read-only server by specifying the same executable, arguments and environment.

For a direct PowerShell check:

```powershell
$env:CADCOMPANION_DXF_ROOT = "D:/review-copies"
cadcompanion-codex status
cadcompanion-codex inspect plan.dxf
cadcompanion-codex query plan.dxf --layer A-DIM --entity-type DIMENSION
cadcompanion-codex audit plan.dxf
```

---

## Core Safety & Reliability Architecture

### 1. Zero Ghost Processes & Multi-Version COM Attachment
- Attaches strictly to an already-running AutoCAD instance via `GetActiveObject` (`_get_running_autocad()`) — never spawns zombie background processes.
- Supports multi-version ProgID fallback: `CAD_PROGID` (if set) → `AutoCAD.Application` → `AutoCAD.Application.25.1` → `AutoCAD.Application.25`.

### 2. Operator-Safe Fail-Fast (`CMDACTIVE`), COM Lock & Undo Grouping
- **Thread-Safe COM Serialization**: `_COM_LOCK` (`threading.RLock`) serializes concurrent tool calls against single-threaded AutoCAD.
- Multi-step changes request an AutoCAD undo group. Inspect `undo_grouped` and the drawing after a partial failure. Earlier operations may already have changed the document.
- **`com_retry()`** retries transient `RPC_E_CALL_REJECTED` errors with backoff **without** secretly sending `ESC` to the user's session.
- **`ensure_command_idle()`** refuses to execute another tool while `CMDACTIVE > 0`, protecting any active operator command.
- Explicit command cancellation is isolated to **`cancel_active_command`**, which sends Win32 `VK_ESCAPE` messages only when explicitly invoked.

### 3. Document Path & Concurrency Guards
- **`expected_full_path` / `expected_active_path`**: Verifies the active DWG path has not switched mid-task before mutating, saving, switching layouts, or plotting.
- **`edit_text_by_handle`**: Supports `expected_text` optimistic locking and `dry_run=True` previews before committing changes.
- **`save_drawing_as`**: Resolves relative `.dwg` paths, enforces saving beside the source DWG to preserve relative Xref paths, and refuses to overwrite existing files.
- **`plot_active_layout_pdf`**: Verifies Paper Space layout match, foreground `BACKGROUNDPLOT`, `.pc3` PDF plotter configuration, non-overwrite, and `%PDF-` header integrity.

### 4. Interactive Popup Suppression & Cross-Desktop Support
- **`suppress_autocad_dialogs()`**: Temporarily enforces `FILEDIA=0`, `CMDDIA=0`, `ATTDIA=0`, and `ATTREQ=0`, guaranteeing restoration afterward.
- **Cross-Desktop Compatibility**: Automatically switches to the interactive `Default` desktop (`win32service.OpenDesktop`) when invoked from sandboxed terminals.
- **Portable Relative Paths & State**: Resolves relative `.dwg`/`.pdf` paths against the active DWG directory (or `cwd`), with configurable state persistence via `CADCOMPANION_STATE_FILE`.

### 5. Zero-AutoCAD Headless DXF Engine (`ezdxf`)
- Inspect, query, and audit `.dxf` files directly via `headless_dxf.py` (`dxf_inspect`, `dxf_query_entities`, `dxf_audit_quality`) without needing AutoCAD open.

---

## Workshop batches

Pass an ordered list of operations to `batch_execute(operations, dry_run=True)` before writing. This checks argument schemas, basic geometry and references offline. Resolve document, layer, pattern and plot compatibility separately. For a live batch use the confirmed absolute `expected_full_path` of the intended writable millimetre DWG. Keep one batch per dependency chain.

Use `bind_handle_as` on a line, polyline, circle, single-line text or individual aligned dimension to capture the new entity's handle. Bindings are local to one dispatch. Only hatch outer and inner handles may refer to an earlier closed polyline or circle. A minimal operations list follows.

```json
[
  {"tool":"draw_polyline","bind_handle_as":"face","args":{"points":[[0,0],[80,0],[80,60],[0,60]],"closed":true}},
  {"tool":"draw_circle","bind_handle_as":"hole","args":{"x":40,"y":30,"radius":5}},
  {"tool":"draw_hatch_closed","args":{"outer_handle":"$HANDLE:face","inner_handles":["$HANDLE:hole"],"pattern_name":"ANSI31"}}
]
```

Bound batches allow creation, hatching, annotation and layer setup only. They preserve existing layer styles and stop at the first error. Nested calls use the pinned document and recheck its path. Use `model_mm=true` on `draw_aligned_dim` for decimal millimetres and scale multipliers of 1. The required text and offset sizes still depend on the target plot scale.

Check `status`, `succeeded`, `failed`, `results` and returned `handles` by mark. A failed operation may have created geometry before the error. Inspect the target and reconcile existing objects before any retry. Save and plot separately when authorized. Reopen to measure the actual drawing.

## Desktop MCP tool reference

### Session, Inspection & File Operations (10)
| Tool | Description |
| :--- | :--- |
| `drawing_info` | Lightweight fast-path check of live DWG path, `INSUNITS`, entity/layer/block counts, and AutoCAD version. |
| `get_drawing_context` | Detailed drawing metadata including `INSBASE`, extents, active layout, and layer/unit context. |
| `open_drawing` | Opens an existing local `.dwg` (absolute or relative) with `expected_active_path`, `read_only`, and `allow_blank_active` guards. |
| `save_drawing` | Saves the active DWG once at workflow completion (optional `expected_full_path` guard). |
| `save_drawing_as` | Saves a copy beside the source DWG without overwriting and verifies non-empty output. |
| `plot_active_layout_pdf` | Plots the active Paper Space layout to `.pdf` using its configured `.pc3` plotter and verifies `%PDF-` header. |
| `cancel_active_command` | Explicitly sends Win32 `VK_ESCAPE` to clear a stuck AutoCAD prompt and reports `CMDACTIVE`. |
| `send_command_safe` | Executes a non-interactive AutoCAD command string safely when idle. |
| `audit_entities_and_hatches` | Audits Model Space entities, closed polylines, and duplicate hatches. |
| `capture_drawing_view` | Renders the active viewport via `._-PNGOUT` with Pillow edge enhancement for visual QA/QC. |
| `batch_execute` | Executes multiple allowlisted drafting/management tools inside a single AutoCAD Undo Mark. |

### PaperSpace Layout & Viewport Management (8)
| Tool | Description |
| :--- | :--- |
| `layout_list` | Lightweight fast-path list of Paper Space layouts in tab order and the active tab name. |
| `switch_layout` | Switches the active layout tab safely after verifying `expected_full_path`. |
| `manage_viewport_layers` | Inspects, freezes, thaws, or resets per-viewport layer overrides (`VP Freeze`) via native `ACAD/MVIEW` XData without `VPLAYER` hangs. |
| `list_layout_tabs` | Detailed Paper Space layout inventory with paper dimensions, `.ctb` plot style, and viewport count. |
| `batch_clone_layouts` | Clones a template layout into multiple named tabs in batch. |
| `manage_layout_tabs` | Renames, reorders, or deletes Paper Space layout tabs. |
| `inspect_layout_template` | Inspects title-block safe zones, margins, and existing viewports on a layout tab. |
| `place_enlarged_viewport_auto` | Automatically places and scales an enlarged Paper Space viewport inside detected safe zones. |

### Core Geometry, Layers, Xrefs & Queries (13)
| Tool | Description |
| :--- | :--- |
| `ensure_layer` | Creates a layer with ACI color and optional `lineweight_mm` and `linetype`. Use `preserve_existing=true` to keep existing layer properties. |
| `manage_layers` | Lists, creates, or batch-updates layers (`on`, `frozen`, `locked`, `color`, `linetype`, `lineweight`, `plottable`) with active `CLAYER` guard. |
| `manage_xrefs` | Lists, reloads, unloads, or detaches external references (Xrefs) with wildcard-detach protection. |
| `query_entities` | Queries ModelSpace or a PaperSpace layout by layer wildcard, object type, 2D `bbox`, and text substring with area/length totals. |
| `draw_line` | Draws a 2D line segment on a target layer. |
| `draw_circle` | Draws a native circle from x, y and radius. |
| `draw_text` | Draws native single-line TEXT from x, y, text and height. |
| `draw_polyline` | Draws an open or closed `LightWeightPolyline` from 2D coordinate points. |
| `move_entities` | Moves entities by handle using a displacement vector. |
| `copy_entities_basepoint` | Copies entities by handle from a basepoint to target points. |
| `scale_entities` | Scales entities by handle around a basepoint. |
| `delete_entity_by_handle` | Deletes a specific entity (e.g., duplicate hatch) by its hexadecimal handle. |
| `extract_plan_projection` | Extracts plan projection geometry along a cut line for elevation/section drafting. |

### Text, Annotations, Tables & Hatches (7)
| Tool | Description |
| :--- | :--- |
| `edit_text_by_handle` | Previews (`dry_run=True`) or edits `AcDbText`/`AcDbMText` by handle with `expected_full_path` and `expected_text` guards. |
| `draw_mtext` | Places formatted MText with optional background mask and width clamping. |
| `draw_mleader` | Draws a clean MLeader callout with landing shoulder and text. |
| `draw_table` | Generates an AutoCAD `AcDbTable` with headers, rows, and column widths. |
| `draw_hatch_closed` | Creates an associative hatch from a closed boundary handle. |
| `hatch_by_internal_point` | Creates a hatch by picking an internal point inside closed boundaries. |
| `find_free_zones` | 24×16 grid density scanner using 2D empty-rectangle algorithms to locate clean whitespace ($\ge 35\%$). |

### Blocks & Attributes (4)
| Tool | Description |
| :--- | :--- |
| `create_block_with_attributes` | Creates a reusable block definition with attribute definitions (`ATTDEF`). |
| `inspect_block_reference` | Reads attributes, dynamic properties, and insertion metadata from a block reference handle. |
| `insert_or_configure_block` | Inserts a block reference or updates its attributes and dynamic properties. |
| `edit_block_in_place` | Updates block definition geometry/attributes safely without entering interactive `BEDIT`. |

### Architectural Construction Symbols (7)
| Tool | Description |
| :--- | :--- |
| `draw_level_datum` | Architectural level marker ($\nabla$ with half-shaded contrast, shelf, and dashed witness line). |
| `draw_aligned_dim` | Aligned architectural dimension with 45° ArchTicks. |
| `draw_dim_chain` | Multi-tiered architectural dimension strings (`10×S`, `+8×S` margin stacking). |
| `draw_grid_balloon` | `CENTER`-linetype grid axes with circular numbered balloons outside dimension lines. |
| `draw_section_mark` | Section cut arrows with sheet callout bubbles. |
| `draw_interior_elevation_mark` | 4-way interior room elevation markers. |
| `draw_enlarged_detail_callout` | Chamfered boundary callouts with shouldered leader landing lines. |

### Headless DXF Inspection & QA (3 — No AutoCAD Required)
| Tool | Description |
| :--- | :--- |
| `dxf_inspect` | Headlessly inspects a `.dxf` file (layers, layouts, `$INSUNITS`, entity counts, extents). |
| `dxf_query_entities` | Headlessly queries ModelSpace `.dxf` entities with layer, type, `bbox`, and text filters plus area/length totals. |
| `dxf_audit_quality` | Headlessly audits a `.dxf` file for duplicate hatches, zero-length lines, empty text, and layer-0 entities. |

---

## Companion Modules

- **`agent_preflight_guard.py`**: Portable state tracking (`project_state.json` via `CADCOMPANION_STATE_FILE` or `cwd`), scale math verification (`2.5S`), margin stacking bands (`10S`, `+8S`), and dimension chain preflight checks.
- **`context_pruner.py`**: Surgical domain skill routing by sheet prefix and prompt keywords (e.g., Bar/Kitchen, Wet Area, RCP, AV/KTV, Acoustic, Millwork) to minimize prompt bloat.

---

## Requirements & Quick Start

- **OS**: Windows 10/11 with **AutoCAD** (2025/2026+ or compatible COM version) open.
- **Python**: 3.10 – 3.12+
- **Package Manager**: [`uv`](https://docs.astral.sh/uv/)

### Run Directly

```bash
uv run --python 3.12 autocad_mcp_server.py
# or via entry point:
uv run cadcompanion
```

### Alternative Antigravity / Claude Desktop configuration using uv

Add the following to your `mcp_config.json`:

```json
{
  "mcpServers": {
    "cadcompanion": {
      "command": "uv",
      "args": [
        "run",
        "--python",
        "3.12",
        "<PATH_TO_REPO>/autocad_mcp_server.py"
      ],
      "env": {
        "PYTHONUTF8": "1",
        "CAD_PROGID": "AutoCAD.Application",
        "CADCOMPANION_STATE_FILE": "<PATH_TO_PROJECT>/project_state.json"
      }
    }
  }
}
```

---

## Recommended Safe Agent Workflow

1. **Inspect**: Call `drawing_info` (or `get_drawing_context`) and `layout_list` to capture `full_path` and active layout state.
2. **Switch / Verify Layout**: Call `switch_layout` with `expected_full_path` before Paper Space operations.
3. **Preview & Edit**: Use `dry_run=True` and `expected_text` on `edit_text_by_handle`, and pass `expected_full_path` on guarded mutations.
4. **Visual & Geometry QA**: Run `audit_entities_and_hatches` and `capture_drawing_view` to verify clean geometry and zero duplicate hatches.
5. **Save & Plot**: Call `save_drawing` (or `save_drawing_as`) **once** at the end, then export with `plot_active_layout_pdf`.

---

## Development & Testing

Run the mock-COM and preflight unit test suite (no live AutoCAD instance required):

```bash
uv run --with pytest pytest -v
```

### Project Structure
- `autocad_mcp_server.py` — Desktop AutoCAD/DXF MCP server
- `cadcompanion_codex.py` — Restricted DXF MCP server and CLI
- `headless_dxf.py` — Zero-AutoCAD DXF inspection, spatial query, and QA engine (`ezdxf`)
- `agent_preflight_guard.py` — Scale math, margin bands, and portable state guard
- `context_pruner.py` — Sheet/keyword skill router
- `tests/` — Unit tests (`test_preflight.py`, `test_server_guards.py`, `test_v12_features.py`)

---

## License
MIT License. See [LICENSE](LICENSE).

## Native symbol library (optional local setup)

Version 1.3 adds the connection probe, workshop batch operations and optional native symbol placement. The Python package and repository do not redistribute CAD drawings, AutoCAD backups or native DLL binaries. The rest of the Python tools install independently.

- **CADCOMPANION_CORE_CONSOLE:** Absolute path to the AutoCAD 2026 Core Console executable. Without an override, it is located on PATH or under the usual Windows Program Files installation.
- **CADCOMPANION_SYMBOL_DIR:** Absolute directory containing the matching approved SectionSYM.dwg and ElevationSYM.dwg. For a source checkout the fallback is its private Blocks folder. The pinned SHA-256 fingerprints are checked before use; do not substitute project drawings.
- **CADCOMPANION_NATIVE_DLL:** Absolute path to the trusted local SymbolLibraryFourWay.dll compiled for AutoCAD 2026. For a source checkout the fallback is its private symbol_native folder. This is a separate deployment prerequisite, not part of the wheel. Build from the included native source with dotnet build native/SymbolLibraryFourWay.csproj -c Release (use -p:AutoCadDir=... for a nonstandard install). Then point this setting to the built DLL.

Use place_library_symbols without placements to list the supported markers. Preview a saved DWG with dry_run before placing; the source is preserved and the new output must be beside it. Missing native prerequisites return HOLD, not a freehand fallback. Confirm drawing and plotted sheet before issue. The connection probe is read-only and never grants write authority.

For local automated checks on Windows with the project dependencies and pytest installed:

    python -m pytest -q

## Update alert

Ask the MCP client to run check_cadcompanion_update for a read-only version check against the public GitHub main branch. For a startup alert, set CADCOMPANION_UPDATE_ALERT=1 in the MCP server's environment. Startup checking is off by default; when enabled it checks in the background and logs only when a newer stable version is available. A network failure does not block startup. The check sends no drawing or account data, and never downloads or installs an update.
