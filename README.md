# cadCOMPANION .NET 0.8.2 RC

Supported by **[Based on True Scale](https://www.facebook.com/BasedOnTrueScale)** (Facebook Page)

[ภาษาไทย](README.th.md) · [Build and verify](dotnet/README.md) · [Command examples](dotnet/rc-0.8.2/README.md)

Use the matching 0.8.2 RC client and writer on Windows. Open AutoCAD 2026 and run this from the installed client folder. Wait for READY before submitting work.

~~~powershell
pwsh -NoProfile -File .\DrawingR05.ps1 -Action status
~~~

Use the `RevisionV082` queue with one writer. If a receipt is missing, check the original job ID. Never replay jobs across queues. The GUI plot test covered one landscape A3 layout at 1:1. Other sizes and batch plotting remain unverified.

## Choose a branch

| Feature | [main](https://github.com/Zarchiki/cadCOMPANION/tree/main) | [dotnet](https://github.com/Zarchiki/cadCOMPANION/tree/dotnet) |
|---|---|---|
| Workflow | Python / Live COM | Native .NET 0.8.2 RC |
| Connection | Interactive desktop with AutoCAD | PowerShell client and one AutoCAD 2026 writer |
| DWG edits | Work on the active drawing | Edit a saved drawing and reopen a new revision |
| Entity and layer queries | Live drawing | Saved copy |
| Layer properties and viewport freeze/thaw | Live COM | Queued edits |
| PDF plotting | Active layout via COM | A3 preview from a staged layout |
| Offline inspection | Read-only DXF | Use main for DXF |
| Job recovery | Check the drawing before retrying | Look up the same job ID and verify the published file hash |
