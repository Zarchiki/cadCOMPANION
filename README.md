# cadCompanion .NET · 0.8.1 RC

Supported by **[Based on True Scale](https://www.facebook.com/BasedOnTrueScale)** (Facebook Page)

[ภาษาไทย](README.th.md) · [Install and run a first job](dotnet/README.md) · [Source and test results](dotnet/rc-0.8.1/README.md)

Use the **dotnet** branch to create a new DWG revision from a saved, local drawing in millimetres. The PowerShell client sends structured edits to a writer running inside AutoCAD 2026 on Windows. The writer saves a separate file and opens it again to check the changes. No drawing registration or direct COM connection is required.

**Start in [dotnet/rc-0.8.1](dotnet/rc-0.8.1/).** The scripts directly under `dotnet/` belong to R06B. Keep older writers inactive. For interactive Live COM or read-only DXF tools, see [main](https://github.com/Zarchiki/cadCOMPANION/tree/main).

## Already installed?

From the repository root in PowerShell 7, check the local writer without submitting a job.

```powershell
pwsh -NoProfile -File .\dotnet\rc-0.8.1\Client\DrawingR05.ps1 -Action status
```

1. Wait for **READY**. Use one AutoCAD session and the matching client under the same Windows account.
2. [Plan a disposable circle](dotnet/README.md#plan), review the source hash and output folder, then submit once.
3. Save the job ID. **QUEUED_NOT_EXECUTED** confirms only that the request entered the queue. [Look up the result](dotnet/README.md#receipt) before relying on a revision.

If the receipt is missing, use the **same ID**. The client can verify publication from the stored evidence and the output hash. Never resubmit an uncertain edit as a new job.

## What was verified?

The GUI pilot covered automatic loading, circle geometry, SaveAs, reopening and recovery after a restart when receipt writes failed. One revision remained and the source hash stayed unchanged. This release candidate does not certify every operation, drawing quality or PDF output. The Shell Client does not submit plot jobs.
