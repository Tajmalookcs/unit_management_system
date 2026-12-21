# Unit Management System — Handover Summary (for a new chat)

_Last updated: 21 Dec 2026 (core, units, Record, DAK, Tax Liability, Reports and arrear list import built)._ Full decisions are in `docs/PROJECT.md`, change history in `docs/CHANGELOG.md`.

## 1. What we are building
A Windows desktop app for the units of a government office (FBR field formation): DAK, Record, Tax Liability.
- Repo: **https://github.com/Tajmalookcs/unit_management_system** (branch `main`).
- Local folder on the user's PC: `D:\Claude_Projects\unit_management_system`.
- Technology copied from **https://github.com/Tajmalookcs/retail_shop**.

## 2. Working rules (always follow)
1. **Plan first, wait for approval, then build.** Never change code without an approved plan.
2. Keep decisions in `docs/PROJECT.md`, log every change in `docs/CHANGELOG.md`.
3. Reply in simple, clear English.

## 3. Technology
| Part | Choice |
|---|---|
| Language / UI | C# (.NET 10), .NET MAUI (Windows), UI written in C# (no XAML pages) |
| Database | SQLite + EF Core (`ums.db` in the app data folder). `EnsureCreated` + `SchemaUpgrade` (no migrations). |
| Builds | GitHub Actions (no local .NET SDK in the cloud workspace) |

## 4. Repository layout
```
src/Ums.Core/Models/Entities.cs   Unit (+ Apps ticks), UnitApps, User, UserUnit (user ↔ units), Roles, AuditEntry, Setting
src/Ums.Data/UmsDbContext.cs      soft delete, time stamps, automatic audit log
src/Ums.Data/SchemaUpgrade.cs     adds new tables/columns on start
src/Ums.App/
  App.cs, AppShell.cs (side menu: Dashboard, one item per unit, System), MauiProgram.cs
  Data/   Db, AppSettings, Auth (users/login, CanEdit), OfficeService (units, dashboard, audit, backup),
          RecordService (taxpayers, businesses/STRNs, files, file movement), TaxpayerImport + TaxpayerImportCore (Excel template / check / import), ArrearImport + ArrearImportCore (arrear lists → liabilities), DakService (receipts, despatches, numbering, scans),
          TaxService (liabilities, payments, balance),
          ReportService (report list + builders, save), ReportExport (PDF via MigraDoc, Excel via ClosedXML), Log
  Pages/  Common (BasePage, FormPage, ListPage, HubPage), LoginPage (+ first-run setup),
          UnitPages (Dashboard, UnitPage = unit dashboard with app tiles, AppPage, UnitsPage), ChooseUnitPage, UsersPage,
          RecordPages (TaxpayersPage, TaxpayerPage, RecordPage, FilePage, forms), TaxpayerImportPage (import preview), TaxpayerPicker (search to choose a taxpayer), NoticePages (show cause notices / reminders), DakPages (DakPage, ReceiptPage, forms),
          TaxPages (TaxLiabilityPage, LiabilityPage, forms), ArrearImportPage (arrear import preview),
          ReportPages (ReportsPage, ReportPage with preview / Save PDF / Save Excel), SystemPages (Settings, Audit Log, Backup)
  Login flow: LoginPage.StartPage() — Admin → office shell; 1 unit → unit shell; several/none → ChooseUnitPage
  UI/Ui.cs  colours and building blocks (from retail_shop)
.github/workflows/  build-check (branches), desktop-preview (main → release)
```

## 5. Next
Step 6: LAN (several PCs), when the user says so. Plan first, then build.
