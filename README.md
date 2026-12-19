# cadCOMPANION

Supported by **[Based on True Scale](https://www.facebook.com/BasedOnTrueScale)** (Facebook Page)

## Feature comparison

| Feature | [main](https://github.com/Zarchiki/cadCOMPANION/tree/main) | [.NET](https://github.com/Zarchiki/cadCOMPANION/tree/dotnet) |
|---|---|---|
| Primary workflow | Python tools and integrated .NET RC | .NET development and testing |
| AutoCAD connection | Live COM on an interactive desktop or the .NET queue | .NET queue without direct COM |
| Native DWG editing | Active drawing via COM or a new revision via .NET | New revision with reopen checks |
| Entity and layer inspection | Live drawing or saved copy | Saved copy |
| Layer properties and viewport freeze/thaw | COM or .NET | Development build |
| PDF plotting | Active layout via COM or A3 preview via .NET | A3 preview in the development build |
| Read-only offline DXF | Included | Python tools also present |
| Writer setup | RC package with verified autoload on a pilot installation | Separate build for isolated tests |

**For new .NET work, use [0.8.2 RC on main](https://github.com/Zarchiki/cadCOMPANION/tree/main/dotnet).** The [dotnet branch](https://github.com/Zarchiki/cadCOMPANION/tree/dotnet/dotnet/query-dev) keeps the development build. Use one writer with its matching client and queue. Never replay an old job in another queue.

The .NET PDF test covered one disposable landscape A3 layout at 1:1 in AutoCAD 2026. Batch plotting and other paper sizes remain unverified.

> **Using Codex for native DWG editing? Use [cadCompanion .NET](dotnet/README.md).** This `main` branch does not provide Live COM access from sandboxed Codex. Its offline DXF route is still available for read-only inspection.
>
> **ถ้าใช้ Codex แก้ไฟล์ DWG ใน AutoCAD ให้ใช้ [cadCompanion .NET](dotnet/README.md)** เพราะ `main` ต่อ Live COM ตรงจาก sandbox ของ Codex ไม่ได้ ส่วนการอ่าน DXF ออฟไลน์ยังใช้ได้

**1.3.0 Stable** · Live AutoCAD COM for Antigravity on Windows. Codex support in this release is limited to read-only offline DXF. [cadCompanion .NET](dotnet/README.md)

**รุ่นเสถียร 1.3.0** · ใช้ Live COM กับ Antigravity บน Windows ส่วน Codex ในรุ่นนี้ใช้ตรวจ DXF ออฟไลน์แบบอ่านอย่างเดียว เปิด [คู่มือภาษาไทยล้วน](README.th.md) และ [คู่มือ cadCompanion .NET](dotnet/README.md)

## Choose a connection

| Route | When to use it | If unavailable |
|---|---|---|
| Desktop MCP / Live COM | An authorized interactive Windows desktop can see the running AutoCAD instance. Use `connection_status` with a known working copy before using drawing tools. | If COM is invisible, see [cadCompanion .NET](dotnet/README.md) for supported operations. A busy application should finish its current command first. |
| [cadCompanion .NET](dotnet/README.md) | For sandboxed Codex sessions that cannot reach Live COM. Use the local .NET plug-in for supported edits and save to a new DWG revision without file preregistration. | AutoCAD must already be open with the plug-in loaded. Automated A3 PDF previews require the 0.8.2 RC build. |
| Read-only DXF | Both native routes are unavailable, or inspection alone is sufficient. | Use an authorized DXF export. DWG writes and native plotting remain on hold. |

Before switching, check the queue, receipts, handles and existing files. Do not submit a second write for the same work. Do not change security settings to force a connection. The optional .NET source is included under [dotnet/](dotnet/README.md) on main.

Build the RC separately. The v1.3.0 stable tag is unchanged.

## เลือกวิธีเชื่อมต่อ AutoCAD

| ช่องทาง | เหมาะกับงาน | เมื่อเชื่อมต่อไม่ได้ |
|---|---|---|
| [Live COM ผ่าน Desktop MCP](README.th.md#live-com) | อ่าน แก้ไข และพล็อต DWG สำเนาที่ได้รับอนุญาตบน Desktop ที่เชื่อม AutoCAD ได้ | ตรวจ `connection_status` กับสำเนาที่กำหนด รอคำสั่งเดิมจบ หากมองไม่เห็น COM ดู cadCompanion .NET สำหรับงานที่รองรับ |
| [cadCompanion .NET](README.th.md#dotnet-queue) | สำหรับ Codex ที่อยู่ใน sandbox และต่อ Live COM ไม่ได้ ส่งคำสั่งแก้ DWG ที่รองรับแล้วเซฟเป็น revision ใหม่โดยไม่ต้องลงทะเบียนไฟล์ | ต้องเปิด AutoCAD และโหลดปลั๊กอินก่อน ใช้ 0.8.2 RC สำหรับพล็อต PDF A3 ผ่านคิว |
| [DXF ออฟไลน์](README.th.md#offline-dxf) | อ่าน ค้นหา และตรวจสำเนา DXF เมื่อทั้งสองช่องทางใช้ไม่ได้ | งานเขียน DWG และพล็อตจริงยังต้องรอช่องทาง Native |

ก่อนเปลี่ยนช่องทาง ให้ตรวจคิว ใบรับงาน handle และไฟล์ที่สร้างไว้ ห้ามส่งงานเขียนเดิมซ้ำหรือปรับลดความปลอดภัยเพื่อเชื่อมต่อ โค้ด cadCompanion .NET อยู่ใน [dotnet/](dotnet/README.md) บน main แยกจากแท็กเสถียร `v1.3.0`

ใช้ Client กับ Writer รุ่นเดียวกันและโหลด Writer เพียงตัวเดียว

## Connect either client · การเชื่อมต่อไคลเอนต์

### Install the stable version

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

**ติดตั้งรุ่นเสถียร**

ติดตั้งจากแท็กในสภาพแวดล้อม Python บน Windows หากเคยติดตั้ง 1.3.0 รุ่นก่อน ให้ติดตั้งใหม่เพราะการเทียบเลขรุ่นอย่างเดียวจะแยกสองชุดนี้ไม่ได้ หากยังชี้ไปชุดเก่า ให้ติดตั้งไลบรารีที่จำเป็นก่อน แล้วใช้ `python -m pip install --force-reinstall --no-deps .` ใช้พาธเต็มจาก `Get-Command` ในตัวอย่างถัดไป และเปลี่ยนโฟลเดอร์ตรวจงานให้เป็นที่เก็บสำเนา DXF สำหรับทดลองโดยเฉพาะ

### Antigravity · Desktop MCP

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

**เชื่อม Antigravity กับ AutoCAD บนเดสก์ท็อป**

เพิ่มรายการข้างต้นใน `mcp_config.json` โดยเก็บรายการเดิมไว้ เปิดใช้เฉพาะบนเครื่องที่ได้รับอนุญาต ตรวจว่าเห็นเครื่องมือทั้ง 56 รายการ แล้วเรียก `connection_status` พร้อมพาธสำเนาทดลองที่ต้องการตรวจ

### Codex · Read-only DXF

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

**เชื่อม Codex เพื่ออ่าน DXF**

เพิ่มรายการใน `config.toml` แล้วเริ่มไคลเอนต์ใหม่ ช่องทางนี้ควรแสดงเฉพาะ `cad_read_dxf` ทดสอบด้วย `{"action":"inspect","path":"plan.dxf"}` บนสำเนาที่มีอยู่ ใช้ `query` เพื่อค้นหาและ `audit` เพื่อตรวจคุณภาพ ตรวจ SHA-256 และ `result.passed` ที่ส่งกลับ

ระบุพาธสัมพัทธ์ภายในโฟลเดอร์ที่กำหนดและอย่าให้โปรแกรมอื่นเขียนพร้อมกัน ระบบจะหยุดอ่านหากตั้งค่าไม่ครบ พาธถูกเปลี่ยนปลายทาง หรือไฟล์เปลี่ยนระหว่างตรวจ ทั้งสองไคลเอนต์ใช้ช่องทางนี้ได้ด้วยโปรแกรม อาร์กิวเมนต์ และตัวแปรแวดล้อมชุดเดียวกัน ช่องทางนี้ไม่เปิด AutoCAD ไม่แก้ DWG ไม่พล็อต และไม่ให้สิทธิ์ออกแบบก่อสร้าง

### Direct PowerShell check

```powershell
$env:CADCOMPANION_DXF_ROOT = "D:/review-copies"
cadcompanion-codex status
cadcompanion-codex inspect plan.dxf
cadcompanion-codex query plan.dxf --layer A-DIM --entity-type DIMENSION
cadcompanion-codex audit plan.dxf
```

**ตรวจผ่าน PowerShell โดยตรง**

ตั้งโฟลเดอร์สำเนา แล้วตรวจสถานะ อ่านข้อมูลไฟล์ ค้นหามิติบนเลเยอร์ `A-DIM` และตรวจคุณภาพตามลำดับ

## Core Safety & Reliability Architecture · ความปลอดภัยและความเสถียร

### 1. Zero Ghost Processes & Multi-Version COM Attachment
- Attaches strictly to an already-running AutoCAD instance via `GetActiveObject` (`_get_running_autocad()`) — never spawns zombie background processes.
- Supports multi-version ProgID fallback: `CAD_PROGID` (if set) → `AutoCAD.Application` → `AutoCAD.Application.25.1` → `AutoCAD.Application.25`.

**การเชื่อมต่อ AutoCAD หลายรุ่น**

ระบบใช้ `GetActiveObject` เชื่อมเฉพาะ AutoCAD ที่เปิดอยู่ โดยลอง `CAD_PROGID` หากตั้งไว้ แล้วจึงลอง `AutoCAD.Application`, `AutoCAD.Application.25.1` และ `AutoCAD.Application.25` ตามลำดับ

### 2. Operator-Safe Fail-Fast (`CMDACTIVE`), COM Lock & Undo Grouping
- **Thread-Safe COM Serialization**: `_COM_LOCK` (`threading.RLock`) serializes concurrent tool calls against single-threaded AutoCAD.
- Multi-step changes request an AutoCAD undo group. Inspect `undo_grouped` and the drawing after a partial failure. Earlier operations may already have changed the document.
- **`com_retry()`** retries transient `RPC_E_CALL_REJECTED` errors with backoff **without** secretly sending `ESC` to the user's session.
- **`ensure_command_idle()`** refuses to execute another tool while `CMDACTIVE > 0`, protecting any active operator command.
- Explicit command cancellation is isolated to **`cancel_active_command`**, which sends Win32 `VK_ESCAPE` messages only when explicitly invoked.

**ป้องกันการรบกวนผู้ใช้และจัดกลุ่ม Undo**

- `_COM_LOCK` ให้คำสั่ง COM ทำงานทีละรายการ หาก `CMDACTIVE > 0` ให้รอคำสั่งเดิมจบ
- เมื่อพบ `RPC_E_CALL_REJECTED` ระบบจะเว้นช่วงแล้วลองใหม่โดยไม่ส่ง Esc การยกเลิกต้องเรียก `cancel_active_command` โดยตรง
- งานหลายขั้นจะขอจัดกลุ่ม Undo หากเกิดข้อผิดพลาด ให้ตรวจ `undo_grouped` และวัตถุที่อาจถูกแก้ไปแล้ว

### 3. Document Path & Concurrency Guards
- **`expected_full_path` / `expected_active_path`**: Verifies the active DWG path has not switched mid-task before mutating, saving, switching layouts, or plotting.
- **`edit_text_by_handle`**: Supports `expected_text` optimistic locking and `dry_run=True` previews before committing changes.
- **`save_drawing_as`**: Resolves relative `.dwg` paths, enforces saving beside the source DWG to preserve relative Xref paths, and refuses to overwrite existing files.
- **`plot_active_layout_pdf`**: Verifies Paper Space layout match, foreground `BACKGROUNDPLOT`, `.pc3` PDF plotter configuration, non-overwrite, and `%PDF-` header integrity.

**ตรวจไฟล์เป้าหมายก่อนแก้ไข**

- ใช้ `expected_full_path` หรือ `expected_active_path` ตรวจว่าแท็บยังชี้ไฟล์เดิมก่อนแก้ บันทึก เปลี่ยน Layout หรือพล็อต
- ตรวจข้อความเดิมด้วย `expected_text` และดูตัวอย่างด้วย `dry_run=True`
- `save_drawing_as` เก็บสำเนาข้างไฟล์เดิมเพื่อรักษาพาธ Xref และไม่เขียนทับ
- `plot_active_layout_pdf` ตรวจ Layout ใน Paper Space การพล็อตเบื้องหน้า เครื่องพล็อต PDF แบบ `.pc3` ชื่อไฟล์ที่ไม่ซ้ำ และส่วนหัว `%PDF-`

### 4. Interactive Popup Suppression & Cross-Desktop Support
- **Dialog settings:** Tools that suppress prompts snapshot `FILEDIA`, `CMDDIA`, `ATTDIA`, and `ATTREQ` before changing them and verify restoration by reading the changed values back. If restoration cannot be verified, check settings and the drawing/output before retrying; the CAD action may already have run.
- **Block Editor:** Block tools that require normal drawing space stop if Block Editor is open or its state is unknown. They do not close it or save the operator's changes.
- Desktop access depends on the process permissions. Check `connection_status` to confirm COM visibility.
- **Portable Relative Paths & State**: Resolves relative `.dwg`/`.pdf` paths against the active DWG directory (or `cwd`), with configurable state persistence via `CADCOMPANION_STATE_FILE`.

**กล่องโต้ตอบและการมองเห็นเดสก์ท็อป**

เครื่องมือที่พักกล่องโต้ตอบจะเก็บค่า `FILEDIA`, `CMDDIA`, `ATTDIA` และ `ATTREQ` ก่อนแก้ แล้วอ่านค่าที่เปลี่ยนกลับมาตรวจหลังคืนค่า หากยืนยันไม่ได้ ให้ตรวจค่ากับแบบหรือไฟล์ผลลัพธ์ก่อนสั่งซ้ำ เพราะคำสั่งอาจทำงานไปแล้ว เครื่องมือบล็อกที่ต้องใช้พื้นที่เขียนแบบปกติจะหยุดเมื่อ Block Editor เปิดอยู่หรือตรวจสถานะไม่ได้ โดยไม่ปิดหรือเซฟแทนผู้ใช้ การเข้าถึงเดสก์ท็อปยังขึ้นกับสิทธิ์ของโปรเซส ให้ตรวจ `connection_status` ก่อนใช้ COM พาธสัมพัทธ์ของ DWG และ PDF อ้างอิงโฟลเดอร์แบบปัจจุบันหรือโฟลเดอร์ทำงาน ตั้งไฟล์เก็บสถานะผ่าน `CADCOMPANION_STATE_FILE`

### 5. Zero-AutoCAD Headless DXF Engine (`ezdxf`)
- Inspect, query, and audit `.dxf` files directly via `headless_dxf.py` (`dxf_inspect`, `dxf_query_entities`, `dxf_audit_quality`) without needing AutoCAD open.

**ตรวจ DXF โดยไม่เปิด AutoCAD**

`headless_dxf.py` ใช้ `ezdxf` อ่านข้อมูล ค้นหาวัตถุ และตรวจคุณภาพผ่านเครื่องมือสามรายการข้างต้น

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

**ทำงานเขียนแบบเป็นชุด**

1. เรียงคำสั่งที่พึ่งพากันในชุดเดียว ทดสอบด้วย `batch_execute(operations, dry_run=True)` เพื่อตรวจรูปแบบข้อมูล รูปทรงเบื้องต้น และการอ้างอิง ตรวจเอกสาร เลเยอร์ ลาย Hatch และการพล็อตแยกต่างหาก ระบุ `expected_full_path` เป็นพาธเต็มของสำเนา DWG หน่วยมิลลิเมตรที่อนุญาตให้เขียน
2. ใช้ `bind_handle_as` ตั้งชื่ออ้างอิงเส้น โพลีไลน์ วงกลม ข้อความหนึ่งบรรทัด หรือมิติแนวเอียงรายตัวภายในชุดนั้น เฉพาะขอบนอกและขอบในของ Hatch เท่านั้นที่อ้างโพลีไลน์ปิดหรือวงกลมก่อนหน้าได้
3. ชุดที่ผูก handle รองรับการสร้างวัตถุ ลงลาย ใส่คำอธิบาย และตั้งเลเยอร์ โดยคงรูปแบบเลเยอร์เดิม ตรวจพาธซ้ำ และหยุดเมื่อพบข้อผิดพลาดแรก ใช้ `model_mm=true` กับ `draw_aligned_dim` เพื่อใช้มิลลิเมตรฐานสิบและตัวคูณ 1 กำหนดขนาดตัวอักษรและระยะเยื้องตามสเกลพล็อต
4. ตรวจ `status`, `succeeded`, `failed`, `results` และ `handles` ทีละรายการ ตรวจวัตถุที่สร้างค้างก่อนลองใหม่ บันทึกและพล็อตแยกเมื่อได้รับอนุญาต แล้วเปิดแบบกลับมาวัดจริง

## Desktop MCP tool reference · เครื่องมือ Desktop MCP

### Session, Inspection & File Operations (13)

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
| `connection_status` | Probe the connection without writing. |
| `check_cadcompanion_update` | Check GitHub for updates without installing them. |

**เซสชันและไฟล์ (13)**

| เครื่องมือ | หน้าที่ |
| :--- | :--- |
| `drawing_info` | ตรวจพาธ DWG หน่วย จำนวนวัตถุ เลเยอร์ บล็อก และรุ่น AutoCAD |
| `get_drawing_context` | อ่านจุดฐาน ขอบเขตแบบ Layout เลเยอร์ และหน่วย |
| `open_drawing` | เปิด DWG ในเครื่องโดยตรวจพาธ แท็บว่าง และโหมดอ่านอย่างเดียว |
| `save_drawing` | บันทึกแบบปัจจุบันครั้งเดียวเมื่อจบงาน ตรวจพาธได้ |
| `save_drawing_as` | บันทึกสำเนาข้างต้นฉบับ ตรวจว่าไฟล์มีข้อมูลและไม่เขียนทับ |
| `plot_active_layout_pdf` | พล็อต Paper Space ปัจจุบันด้วย PC3 ที่ตั้งไว้ แล้วตรวจส่วนหัว PDF |
| `cancel_active_command` | ส่ง Esc เมื่อสั่งยกเลิกโดยตรง แล้วรายงาน `CMDACTIVE` |
| `send_command_safe` | ส่งคำสั่งที่ไม่ต้องโต้ตอบเมื่อ AutoCAD ว่าง |
| `audit_entities_and_hatches` | ตรวจวัตถุใน Model Space โพลีไลน์ปิด และ Hatch ซ้ำ |
| `capture_drawing_view` | จับภาพวิวปัจจุบันเป็น PNG และเน้นขอบเพื่อตรวจงาน |
| `batch_execute` | เรียกหลายคำสั่งที่อนุญาตและขอจัดกลุ่ม Undo |
| `connection_status` | ตรวจการเชื่อมต่อแบบอ่านอย่างเดียว |
| `check_cadcompanion_update` | ตรวจรุ่นจาก GitHub โดยไม่ติดตั้ง |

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

**Layout และ Viewport (8)**

| เครื่องมือ | หน้าที่ |
| :--- | :--- |
| `layout_list` | แสดง Layout ตามลำดับแท็บและระบุแท็บปัจจุบัน |
| `switch_layout` | ตรวจพาธก่อนสลับ Layout |
| `manage_viewport_layers` | ตรวจ แช่แข็ง ยกเลิกการแช่แข็ง หรือคืนค่าเลเยอร์ราย Viewport ผ่าน XData |
| `list_layout_tabs` | แสดงขนาดกระดาษ CTB และจำนวน Viewport ของแต่ละ Layout |
| `batch_clone_layouts` | ทำสำเนา Layout ต้นแบบเป็นหลายแท็บ |
| `manage_layout_tabs` | เปลี่ยนชื่อ จัดลำดับ หรือลบแท็บ Paper Space |
| `inspect_layout_template` | ตรวจพื้นที่ว่างรอบกรอบชื่อแบบ ระยะขอบ และ Viewport เดิม |
| `place_enlarged_viewport_auto` | วางและปรับสเกล Viewport แบบขยายในพื้นที่ที่ตรวจพบ |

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

**รูปทรง เลเยอร์ Xref และการค้นหา (13)**

| เครื่องมือ | หน้าที่ |
| :--- | :--- |
| `ensure_layer` | สร้างเลเยอร์พร้อมสี ACI น้ำหนักและชนิดเส้น ใช้ `preserve_existing=true` เพื่อคงค่าเดิม |
| `manage_layers` | แสดง สร้าง หรือปรับคุณสมบัติหลายเลเยอร์โดยตรวจเลเยอร์ปัจจุบัน |
| `manage_xrefs` | แสดง โหลดใหม่ พัก หรือถอด Xref พร้อมป้องกันการถอดด้วย wildcard |
| `query_entities` | ค้นใน Model หรือ Layout ตามเลเยอร์ ชนิด ขอบเขต และข้อความ พร้อมรวมพื้นที่และความยาว |
| `draw_line` | วาดเส้นตรงสองมิติบนเลเยอร์ที่เลือก |
| `draw_circle` | วาดวงกลมจากจุดศูนย์กลางและรัศมี |
| `draw_text` | วาง TEXT บรรทัดเดียวตามตำแหน่งและความสูง |
| `draw_polyline` | วาดโพลีไลน์เปิดหรือปิดจากชุดพิกัดสองมิติ |
| `move_entities` | ย้ายวัตถุตาม handle และเวกเตอร์ |
| `copy_entities_basepoint` | คัดลอกวัตถุจากจุดฐานไปยังจุดเป้าหมาย |
| `scale_entities` | ย่อหรือขยายวัตถุรอบจุดฐาน |
| `delete_entity_by_handle` | ลบวัตถุเฉพาะตัวตาม handle ฐานสิบหก |
| `extract_plan_projection` | ดึงแนวฉายจากแปลนตามแนวตัดเพื่อเขียนรูปด้านหรือรูปตัด |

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

**ข้อความ คำอธิบาย ตาราง และลายวัสดุ (7)**

| เครื่องมือ | หน้าที่ |
| :--- | :--- |
| `edit_text_by_handle` | ดูตัวอย่างหรือแก้ TEXT และ MTEXT ตาม handle โดยตรวจพาธและข้อความเดิม |
| `draw_mtext` | วาง MTEXT กำหนดความกว้างและพื้นบังได้ |
| `draw_mleader` | วางเส้นชี้พร้อมช่วงพักและข้อความ |
| `draw_table` | สร้างตาราง AutoCAD พร้อมหัวตาราง แถว และความกว้างคอลัมน์ |
| `draw_hatch_closed` | สร้าง Hatch ที่สัมพันธ์กับขอบปิดตาม handle |
| `hatch_by_internal_point` | สร้าง Hatch ด้วยจุดภายในขอบปิด |
| `find_free_zones` | สแกนกริด 24×16 เพื่อหาพื้นที่ว่างอย่างน้อย 35% |

### Blocks & Attributes (5)

| Tool | Description |
| :--- | :--- |
| `create_block_with_attributes` | Creates a reusable block definition with attribute definitions (`ATTDEF`). |
| `inspect_block_reference` | Reads attributes, dynamic properties, and insertion metadata from a block reference handle. |
| `insert_or_configure_block` | Inserts a block reference or updates its attributes and dynamic properties. |
| `edit_block_in_place` | Updates block definition geometry/attributes safely without entering interactive `BEDIT`. |
| `place_library_symbols` | List or place validated library symbols. |

**บล็อกและแอตทริบิวต์ (5)**

| เครื่องมือ | หน้าที่ |
| :--- | :--- |
| `create_block_with_attributes` | สร้างนิยามบล็อกพร้อม ATTDEF สำหรับใช้ซ้ำ |
| `inspect_block_reference` | อ่านแอตทริบิวต์ คุณสมบัติไดนามิก และข้อมูลการวางตาม handle |
| `insert_or_configure_block` | วางบล็อกหรือปรับแอตทริบิวต์และคุณสมบัติไดนามิก |
| `edit_block_in_place` | แก้รูปทรงหรือแอตทริบิวต์ในนิยามบล็อกโดยไม่เข้า BEDIT |
| `place_library_symbols` | แสดงรายการหรือวางสัญลักษณ์จากคลังที่ตรวจสอบแล้ว |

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

**สัญลักษณ์สถาปัตยกรรม (7)**

| เครื่องมือ | หน้าที่ |
| :--- | :--- |
| `draw_level_datum` | วางเครื่องหมายระดับครึ่งทึบพร้อมเส้นพักและเส้นประอ้างอิง |
| `draw_aligned_dim` | ใส่มิติตามแนวพร้อมขีดเฉียง 45° |
| `draw_dim_chain` | วางมิติหลายชั้น เริ่มที่ 10×S และเพิ่มชั้นละ 8×S |
| `draw_grid_balloon` | วางแนวแกนเส้น CENTER พร้อมวงกลมเลขกริดนอกแนวมิติ |
| `draw_section_mark` | วางลูกศรแนวตัดและวงอ้างอิงแผ่น |
| `draw_interior_elevation_mark` | วางสัญลักษณ์รูปด้านภายในสี่ทิศ |
| `draw_enlarged_detail_callout` | วางกรอบขยายตัดมุมพร้อมเส้นชี้และช่วงพัก |

### Headless DXF Inspection & QA (3 — No AutoCAD Required)

| Tool | Description |
| :--- | :--- |
| `dxf_inspect` | Headlessly inspects a `.dxf` file (layers, layouts, `$INSUNITS`, entity counts, extents). |
| `dxf_query_entities` | Headlessly queries ModelSpace `.dxf` entities with layer, type, `bbox`, and text filters plus area/length totals. |
| `dxf_audit_quality` | Headlessly audits a `.dxf` file for duplicate hatches, zero-length lines, empty text, and layer-0 entities. |

**ตรวจ DXF โดยไม่เปิด AutoCAD (3)**

| เครื่องมือ | หน้าที่ |
| :--- | :--- |
| `dxf_inspect` | ตรวจเลเยอร์ Layout หน่วย จำนวนวัตถุ และขอบเขต |
| `dxf_query_entities` | ค้นวัตถุใน Model Space ตามเลเยอร์ ชนิด ขอบเขต และข้อความ พร้อมรวมพื้นที่และความยาว |
| `dxf_audit_quality` | ตรวจ Hatch ซ้ำ เส้นยาวศูนย์ ข้อความว่าง และวัตถุบนเลเยอร์ 0 |

## Companion Modules

- **`agent_preflight_guard.py`**: Portable state tracking (`project_state.json` via `CADCOMPANION_STATE_FILE` or `cwd`), scale math verification (`2.5S`), margin stacking bands (`10S`, `+8S`), and dimension chain preflight checks.
- **`context_pruner.py`**: Surgical domain skill routing by sheet prefix and prompt keywords (e.g., Bar/Kitchen, Wet Area, RCP, AV/KTV, Acoustic, Millwork) to minimize prompt bloat.

**โมดูลเสริม**

- `agent_preflight_guard.py` เก็บสถานะใน `project_state.json` ตามตำแหน่งที่ตั้งไว้หรือโฟลเดอร์ทำงาน ตรวจสเกล 2.5S ระยะขอบ 10S และ +8S รวมถึงแนวมิติก่อนเขียน
- `context_pruner.py` เลือกคำแนะนำตามรหัสแผ่นและคำสำคัญ เช่น ครัว พื้นที่เปียก ฝ้า ระบบเสียง และงานบิลต์อิน

## Requirements & Quick Start

- **OS**: Windows 10/11 with **AutoCAD** (2025/2026+ or compatible COM version) open.
- **Python**: 3.10 – 3.12+
- **Package Manager**: [`uv`](https://docs.astral.sh/uv/)

**สิ่งที่ต้องเตรียม**

ใช้ Windows 10/11, Python 3.10–3.12+ และ `uv` สำหรับ Live COM ให้เปิด AutoCAD 2025/2026 หรือรุ่นที่รองรับ COM ไว้ก่อน

### Run Directly

```bash
uv run --python 3.12 autocad_mcp_server.py
# or via entry point:
uv run cadcompanion
```

**เรียกใช้โดยตรง** เลือกคำสั่งด้านบนเพียงวิธีเดียวเพื่อเริ่มเซิร์ฟเวอร์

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

**ตั้งค่า Antigravity หรือ Claude Desktop ผ่าน uv** เพิ่มรายการข้างต้นใน `mcp_config.json` และปรับพาธให้ตรงกับเครื่อง

## Recommended Safe Agent Workflow

1. **Inspect**: Call `drawing_info` (or `get_drawing_context`) and `layout_list` to capture `full_path` and active layout state.
2. **Switch / Verify Layout**: Call `switch_layout` with `expected_full_path` before Paper Space operations.
3. **Preview & Edit**: Use `dry_run=True` and `expected_text` on `edit_text_by_handle`, and pass `expected_full_path` on guarded mutations.
4. **Visual & Geometry QA**: Run `audit_entities_and_hatches` and `capture_drawing_view` to verify clean geometry and zero duplicate hatches.
5. **Save & Plot**: Call `save_drawing` (or `save_drawing_as`) **once** at the end, then export with `plot_active_layout_pdf`.

**ขั้นตอนทำงานที่แนะนำ**

1. อ่านพาธเต็มและ Layout ปัจจุบันด้วย `drawing_info` หรือ `get_drawing_context` ร่วมกับ `layout_list`
2. ตรวจ `expected_full_path` เมื่อใช้ `switch_layout` ก่อนทำงานใน Paper Space
3. ดูตัวอย่างด้วย `dry_run=True` ตรวจข้อความเดิมด้วย `expected_text` และระบุพาธก่อนแก้
4. ตรวจรูปทรงและ Hatch ซ้ำด้วย `audit_entities_and_hatches` แล้วตรวจภาพจาก `capture_drawing_view`
5. บันทึกครั้งเดียวด้วย `save_drawing` หรือ `save_drawing_as` แล้วพล็อตด้วย `plot_active_layout_pdf`

## Development & Testing

Run the mock-COM and preflight unit test suite (no live AutoCAD instance required):

```bash
uv run --with pytest pytest -v
```

**พัฒนาและทดสอบ** คำสั่งข้างต้นทดสอบ COM จำลองและการตรวจเงื่อนไขก่อนทำงานได้โดยไม่ต้องเปิด AutoCAD

### Project Structure
- `autocad_mcp_server.py` — Desktop AutoCAD/DXF MCP server (`stdio` default + `--transport shared-http`)
- `connection_worker.py` — Dedicated STA COM connection probe with desktop-context diagnostics
- `shared_http_server.py` — Loopback Streamable HTTP server (Stages 1–5, single-writer lease, SHA-256 & PDF readback guards)
- `cadcompanion_codex.py` — Restricted DXF MCP server and CLI
- `headless_dxf.py` — Zero-AutoCAD DXF inspection, spatial query, and QA engine (`ezdxf`)
- `agent_preflight_guard.py` — Scale math, margin bands, and portable state guard
- `context_pruner.py` — Sheet/keyword skill router
- `tests/` — Unit tests (`test_preflight.py`, `test_server_guards.py`, `test_v12_features.py`, `test_shared_http_stage12.py`, `test_shared_http_stages345.py`)

## Shared Interactive-Desktop HTTP MCP Server (Stages 1–5) · เซิร์ฟเวอร์ Shared HTTP MCP บน Interactive Desktop

When a sandboxed or non-interactive client (such as Codex) cannot see AutoCAD's Running Object Table directly, `autocad_mcp_server.py` can run on the interactive Windows desktop as a **Shared Loopback HTTP MCP Server** (`127.0.0.1` only, Bearer token auth, JSONL audit log, all COM calls serialized on a single STA thread). The default `stdio` transport remains unchanged.

- **Default Read-Only (`--max-stage 2`)**: Exposes only `connection_status` and `drawing_info`.
- **Opt-in Guarded Disposable Stages (`--max-stage 3|4|5 --allowed-output-dir <dir>`)**:
  - **Stage 3**: Single-writer lease (`acquire_write_lease`, `release_write_lease`, `lease_status`) and `save_drawing_as_registered` (saves new `.dwg` copies inside `<dir>`, rejects `Master`/`Approved`/`Final`/`Release` paths, verifies `INSUNITS` and SHA-256).
  - **Stage 4**: `draw_guarded_batch` (verifies lease + SHA-256, supports `dry_run`, exposes declarative primitives `ensure_layer`, `draw_line`, `draw_polyline`, `draw_circle`, `draw_text`; never exposes `send_command_safe` over HTTP).
  - **Stage 5**: `plot_pdf_with_readback` (plots to `.pdf` and runs independent `pypdf`/`pypdfium2` non-blank pixel verification).

**สำหรับเครื่องลูกที่ถูกจำกัดสิทธิ์ (เช่น Codex)** สามารถเปิด `autocad_mcp_server.py` บน Interactive Desktop เป็น Shared HTTP MCP (`127.0.0.1` + Bearer Token + JSONL Audit Log + Single STA COM Thread) โดยค่าเริ่มต้น `--max-stage 2` เป็น Read-Only และต้องระบุ `--max-stage 3..5` พร้อม `--allowed-output-dir` สำหรับงานเขียน/พล็อตบนสำเนาชั่วคราวเท่านั้น

```powershell
# Read-only (default Stage 2)
uv run --python 3.12 autocad_mcp_server.py --transport shared-http --port 8765

# Full guarded disposable Stages 1-5
uv run --python 3.12 autocad_mcp_server.py --transport shared-http --max-stage 5 --port 8765 --allowed-output-dir <DISPOSABLE_DIR>
```

**โครงสร้างโครงการ**

- `autocad_mcp_server.py` เซิร์ฟเวอร์ Desktop สำหรับ AutoCAD และ DXF
- `cadcompanion_codex.py` เซิร์ฟเวอร์และคำสั่งอ่าน DXF แบบจำกัดสิทธิ์
- `headless_dxf.py` อ่าน ค้นหา และตรวจ DXF ด้วย ezdxf
- `agent_preflight_guard.py` ตรวจสเกล ระยะขอบ และสถานะงาน
- `context_pruner.py` เลือกคำแนะนำตามแผ่นและคำสำคัญ
- `tests/` ชุดทดสอบรายส่วน

## License
MIT License. See [LICENSE](LICENSE).

**สัญญาอนุญาต** ใช้สัญญาอนุญาต MIT อ่านรายละเอียดใน [LICENSE](LICENSE)

## Native symbol library (optional local setup)

Version 1.3 adds the connection probe, workshop batch operations and optional native symbol placement. The Python package and repository do not redistribute CAD drawings, AutoCAD backups or native DLL binaries. The rest of the Python tools install independently.

- **CADCOMPANION_CORE_CONSOLE:** Absolute path to the AutoCAD 2026 Core Console executable. Without an override, it is located on PATH or under the usual Windows Program Files installation.
- **CADCOMPANION_SYMBOL_DIR:** Absolute directory containing the matching approved SectionSYM.dwg and ElevationSYM.dwg. For a source checkout the fallback is its private Blocks folder. The pinned SHA-256 fingerprints are checked before use; do not substitute project drawings.
- **CADCOMPANION_NATIVE_DLL:** Absolute path to the trusted local SymbolLibraryFourWay.dll compiled for AutoCAD 2026. For a source checkout the fallback is its private symbol_native folder. This is a separate deployment prerequisite, not part of the wheel. Build from the included native source with dotnet build native/SymbolLibraryFourWay.csproj -c Release (use -p:AutoCadDir=... for a nonstandard install). Then point this setting to the built DLL.

Use place_library_symbols without placements to list the supported markers. Preview a saved DWG with dry_run before placing; the source is preserved and the new output must be beside it. Missing native prerequisites return HOLD, not a freehand fallback. Confirm drawing and plotted sheet before issue. The connection probe is read-only and never grants write authority.

For local automated checks on Windows with the project dependencies and pytest installed:

    python -m pytest -q

**คลังสัญลักษณ์ AutoCAD สำหรับติดตั้งเพิ่มเติม**

รุ่น 1.3 เพิ่มการตรวจการเชื่อมต่อ การทำงานเป็นชุด และการวางสัญลักษณ์ เครื่องมือ Python อื่นติดตั้งแยกได้ ชุดเผยแพร่ไม่รวมแบบ ไฟล์สำรอง หรือ DLL ที่คอมไพล์แล้ว

- `CADCOMPANION_CORE_CONSOLE` ระบุพาธเต็มของ Core Console 2026 หากไม่กำหนด ระบบจะค้นใน PATH และตำแหน่งติดตั้งมาตรฐาน
- `CADCOMPANION_SYMBOL_DIR` ระบุโฟลเดอร์เต็มที่เก็บ SectionSYM.dwg และ ElevationSYM.dwg ที่อนุมัติแล้ว ค่าเริ่มต้นสำหรับซอร์สคือโฟลเดอร์ Blocks ภายในเครื่อง ระบบตรวจ SHA-256 ก่อนใช้ ห้ามนำแบบโครงการมาแทน
- `CADCOMPANION_NATIVE_DLL` ระบุพาธเต็มของ SymbolLibraryFourWay.dll ที่เชื่อถือได้สำหรับ AutoCAD 2026 ค่าเริ่มต้นสำหรับซอร์สอยู่ใน symbol_native สร้างด้วย `dotnet build native/SymbolLibraryFourWay.csproj -c Release` เพิ่ม `-p:AutoCadDir=...` หากติดตั้งต่างจากมาตรฐาน แล้วชี้พาธไปยัง DLL ที่สร้าง

เรียก `place_library_symbols` โดยไม่ส่งตำแหน่งเพื่อดูรายการ ใช้ `dry_run` กับ DWG ที่บันทึกแล้วก่อนวาง เก็บผลข้างไฟล์เดิมโดยรักษาต้นฉบับ หากส่วนประกอบขาดให้คง HOLD ห้ามวาดแทน ตรวจแบบและผลพล็อตก่อนออกงาน การตรวจการเชื่อมต่อไม่ให้สิทธิ์เขียน ใช้คำสั่ง pytest ข้างต้นหลังติดตั้งส่วนประกอบสำหรับทดสอบ

## Update alert

Ask the MCP client to run check_cadcompanion_update for a read-only version check against the public GitHub main branch. For a startup alert, set CADCOMPANION_UPDATE_ALERT=1 in the MCP server's environment. Startup checking is off by default; when enabled it checks in the background and logs only when a newer stable version is available. A network failure does not block startup. The check sends no drawing or account data, and never downloads or installs an update.

**แจ้งเตือนรุ่นใหม่**

เรียก `check_cadcompanion_update` เพื่อเทียบรุ่นกับสาขา main บน GitHub หากต้องการตรวจเบื้องหลังตอนเริ่มเซิร์ฟเวอร์ ให้ตั้ง `CADCOMPANION_UPDATE_ALERT=1` ค่าเริ่มต้นปิดอยู่ ระบบแจ้งเฉพาะเมื่อพบรุ่นเสถียรใหม่กว่า หากเครือข่ายขัดข้องยังเริ่มงานได้ การตรวจไม่ส่งข้อมูลบัญชีหรือแบบ และไม่ดาวน์โหลดหรือติดตั้งรุ่นใหม่
