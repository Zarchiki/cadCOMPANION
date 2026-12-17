# cadCompanion .NET

**Using Codex to edit a DWG in AutoCAD? Use this branch.** The local plug-in runs inside AutoCAD so a sandboxed Codex process does not need direct Live COM access.

[Build and use cadCompanion .NET](dotnet/README.md) · [คู่มือภาษาไทย](README.th.md)

There is no drawing preregistration. Point the job at the saved, active DWG; it writes a separate revision without overwriting the source. Current scope is adding a closed model-space polyline. Build verified; native save, reopen, and PDF plotting have not been verified for this branch. AutoCAD must already be open and the plug-in loaded.

For the stable Live COM and offline DXF tools, use [main](https://github.com/Zarchiki/cadCOMPANION/tree/main).
