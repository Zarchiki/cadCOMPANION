# cadCOMPANION .NET

Supported by **[Based on True Scale](https://www.facebook.com/BasedOnTrueScale)** (Facebook Page)

[ภาษาไทย](README.th.md) · [Development guide](dotnet/query-dev/README.md) · [Earlier release guide](dotnet/README.md)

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
