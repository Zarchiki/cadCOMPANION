# cadCompanion .NET

## Pick your branch

| Branch | Antigravity · Live COM | Codex · native DWG | Codex · offline DXF | What it does |
|---|---|---|---|---|
| [main](https://github.com/Zarchiki/cadCOMPANION/tree/main) | ✅ | — No direct Live COM from sandbox | ✅ Read-only | Read/edit live CAD and plot via COM; inspect exported DXF separately. |
| [dotnet](https://github.com/Zarchiki/cadCOMPANION/tree/dotnet) | — Use main for Live COM | ✅ Intended route* | — Use main | No file preregistration. Add a closed polyline and save to a new DWG revision; no plotting. |

\* The dotnet branch builds successfully. Native DWG writing in AutoCAD is not yet verified. AutoCAD must already be open with the plug-in loaded.

**Using Codex to edit a DWG in AutoCAD? Use this branch.** The local plug-in runs inside AutoCAD so a sandboxed Codex process does not need direct Live COM access.

[Build and use cadCompanion .NET](dotnet/README.md) · [คู่มือภาษาไทย](README.th.md)

There is no drawing preregistration. Point the job at the saved, active DWG; it writes a separate revision without overwriting the source. Current scope is adding a closed model-space polyline. Build verified; native save, reopen, and PDF plotting have not been verified for this branch. AutoCAD must already be open and the plug-in loaded.

For the stable Live COM and offline DXF tools, use [main](https://github.com/Zarchiki/cadCOMPANION/tree/main).
