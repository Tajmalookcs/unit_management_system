# Unit Management System

A Windows desktop app for the units (sections) of a government office: **DAK** (receipt / despatch),
**Record** (files) and **Tax Liability** (taxpayers of an FBR field formation). Built with the same
technology as [retail_shop](https://github.com/Tajmalookcs/retail_shop).

**Stack:** C# (.NET 10) + .NET MAUI (Windows desktop), SQLite + EF Core (data).

## Docs
- [Project document: all decisions](docs/PROJECT.md)
- [Changelog](docs/CHANGELOG.md)
- [Handover summary](docs/HANDOVER.md)

## Try it
Repo → **Releases → "Desktop preview (latest)"** → download `UMS-desktop-preview.zip` → unzip → run `Ums.App.exe`.

## Build it yourself (Windows)
1. Install [Visual Studio 2026](https://visualstudio.microsoft.com/) with the **.NET Multi-platform App UI development** workload.
2. Open `UnitManagementSystem.sln` and run **Ums.App** on **Windows Machine**.

## Structure
```
docs/            decisions and change log
src/Ums.Core/    models (units, users, audit log)
src/Ums.Data/    EF Core + SQLite database
src/Ums.App/     MAUI app (Windows)
```
