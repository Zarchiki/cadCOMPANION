# cadCompanion .NET

[0.8.1 RC writer and Shell Client](dotnet/rc-0.8.1/README.md) · The instructions below cover older R06B.

## Pick your branch

| Branch | Antigravity · Live COM | Codex · native DWG | Codex · offline DXF | What it does |
|---|---|---|---|---|
| [main](https://github.com/Zarchiki/cadCOMPANION/tree/main) | ✅ | — No direct Live COM from sandbox | ✅ Read-only | Read/edit live CAD and plot via COM; inspect exported DXF separately. |
| [dotnet](https://github.com/Zarchiki/cadCOMPANION/tree/dotnet) | — Use main for Live COM | ✅ Verified write path* | — Use main | Typed edits, no file preregistration, new DWG revisions; no plotting. |

\* The R06B writer saved and reopened two test DWGs in AutoCAD 2026. Not every operation is verified. AutoCAD must already be open with the plug-in loaded.

**Using Codex to edit a DWG in AutoCAD? Use this branch.** The local plug-in runs inside AutoCAD so a sandboxed Codex process does not need direct Live COM access.

[Build and use cadCompanion .NET](dotnet/README.md) · [คู่มือภาษาไทย](README.th.md)

There is no drawing preregistration. Point the job at a saved local DWG; it writes a separate revision without overwriting the source. The receiver has a typed edit surface, not full Live COM parity. Automated PDF plotting is not part of this build.

For the stable Live COM and offline DXF tools, use [main](https://github.com/Zarchiki/cadCOMPANION/tree/main).
