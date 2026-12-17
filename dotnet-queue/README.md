# cadCompanionDOTNET Queue R02 · development

[ภาษาไทย](../README.th.md) · [Compare Live COM and the queue](../README.md#choose-a-connection)

The AutoCAD plug-in reads a local file queue during idle time. A single NETLOAD starts it for the current AutoCAD process. The Python client only submits structured jobs and reads receipts. No listener, automatic loading or raw AutoCAD commands are provided.

**Evidence and limits.** The local R01 pilot read a blank model, wrote four lines and a circle, reopened the DWG and checked five handles. Plotting returned `eNoMatchingMedia`. R02 queries the installed driver for A3 media and checks the validated settings. Native R02 plotting still needs confirmation on the target machine. A compiled DLL or a passing queue test does not qualify a plotted drawing.

## Build from the branch

Use Windows x64, PowerShell 7, a .NET SDK with .NET 8 reference assemblies and runtime, AutoCAD 2026, and Python 3.11+ with pypdfium2 for PDF readback. Use a dedicated workspace on a local fixed drive. Restrict access to trusted operators and agents. Owner labels track jobs but do not authenticate users.

Prepare an approved disposable blank DWG in Model space with INSUNITS=4, no external references or model entities, and CTB plot styles. Use the same approved BasedOnTrueScale.ctb as the active AutoCAD plot-style search path. Keep the input copy unchanged. No DWG, CTB, DLL, job or workstation profile is distributed here.

```powershell
git clone --branch feature/cadcompanion-dotnet-queue https://github.com/Zarchiki/cadCOMPANION.git
cd cadCOMPANION/dotnet-queue
$env:CC_QUEUE_ROOT = 'D:\CAD-Review\Queue01'
.\Build.ps1 -BlankCopy 'D:\CAD-Review\BlankCopy.dwg' -QueueRoot $env:CC_QUEUE_ROOT -PlotStyle 'D:\CAD-Review\BasedOnTrueScale.ctb' -AutoCadDir 'D:\Autodesk\AutoCAD 2026'
```

Replace all paths first. QueueRoot must be new, outside the checkout, and shared with the local client. The script creates a test copy, pins hashes and paths at build time, runs queue tests and prints the DLL path and SHA-256. Keep build-local private. Run in a dedicated test session with no customer drawings open.

1. Open `CC_QUEUE_TEST.dwg` inside the new root. Leave Model active and unmodified.
2. NETLOAD the printed DLL only if allowed by existing trust settings. Use `CCQ2STATUS` to check it. `CCQ2STOP` pauses processing and `CCQ2START` resumes. Do not load multiple builds together.
3. Set the same CC_QUEUE_ROOT in each client shell. Run the following from dotnet-queue. Replace the ID with the one returned for each request.

```powershell
python Client.py status
python Client.py inspect --owner Waew --key probe01
python Client.py write_plot --owner Codex --key test01 --lines '[[0,0,10000,0],[0,0,0,6000]]' --circles '[[5000,3000,1000]]'
python Client.py verify --id <returned-id>
```

Use `write` for DWG only. Each write starts from the blank copy. Lines are [x1,y1,x2,y2] and circles are [cx,cy,radius], all in mm. The permitted rectangle is 0–10000 × 0–6000 mm with at most 200 entities. Output uses layer 0. This is a calibration tool, not a project editor. Plotting temporarily opens the result read-only and uses DWG To PDF.pc3, A3 landscape, 1:50. Check the active tab after a failure.

## Recovery

- Reusing the same owner, key and data is a no-op. Changing the payload for that key is rejected. Each owner should have a single submitting client. Never delete claims to retry.
- Read `host.json`, `receipts/<id>.json` and `jobs/<id>/`. A stale heartbeat or claimed request without a receipt requires manual reconciliation. A partial DWG may already exist.
- On `HOLD_PLOT`, verify the DWG before doing anything else. After checking the device, A3 media and CTB, use `python Client.py replot_calibration --owner Codex --key plot02` only if the intended DWG is that owner's latest verified write in this loaded host. Confirm the parent ID. This plots a fresh byte copy without redrawing. After an AutoCAD restart the in-memory parent is unavailable.
- Verification checks receipt hashes and native readback metadata. The optional PDF check requires A3, nonblank content and measurable vector lines at least 1250 mm long in model space. Inspect the actual PDF visually. Never issue these tests for construction.
- When the host is unavailable, see the [connection alternatives](../README.md#choose-a-connection). Unload by stopping the queue and exiting the dedicated test session normally. No registry or startup changes are required.
