# Unit Management System — Project Document

This file is the single place where we record **what we decided and why**.
Every change to the plan gets a dated entry in [`CHANGELOG.md`](CHANGELOG.md).

---

## 1. Goal

A Windows desktop app for an FBR field formation. The office has several **units**
(e.g. **Unit-05, Unit-06**). Each unit works in **apps**: **DAK**, **Record** and **Tax Liability**,
and keeps its own records in each app.

## 2. Technology (agreed 7 Dec 2026: same as retail_shop)

| Part | Choice | Notes |
|---|---|---|
| Language | C# (.NET 10 LTS) | |
| UI | .NET MAUI, Windows desktop, UI written in C# | Same look ("Spatial UI") and building blocks as retail_shop |
| Database | SQLite via EF Core | One `ums.db` on the PC; `SchemaUpgrade` adds new tables/columns on start |
| Builds | GitHub Actions | Branches: build check. `main`: "Desktop preview (latest)" release |

Later, when the user says so: several PCs over the **LAN** sharing SQL Server Express on one main PC
(only the database provider changes).

## 3. Units and apps (agreed 7 Dec 2026)
- **Only the Admin creates units** (Manage Units): name (Unit-05), short code (U05), officer in charge, description.
- The Admin **ticks the apps each unit uses** (all three ticked by default for a new unit).
- Apps for now: **DAK, Record, Tax Liability** (more can be added later).
- Each unit keeps **its own records** in each app.

## 4. People and rights (agreed 7 Dec 2026)
| Role | Can do |
|---|---|
| Admin | Everything in every unit: Manage Units, Users, Audit Log, Office Settings, Backup |
| Officer | Works in the units ticked for them; adds entries, **edits or deletes anyone's entries** in those units, sees their reports |
| Clerk | Works in the units ticked for them; adds entries and **edits only their own** entries |

- One person can be in charge of **several units** (tick-boxes in Users).
- **After login:** Admin → office Dashboard (all units). One unit → straight to that unit's dashboard.
  Several units → "Choose your unit", with **Switch unit** in the menu. No unit → "ask the Admin".
- Inside a unit the menu shows: Unit Dashboard + the unit's apps.
- Every record stores **who created it** (`CreatedBy`), which is how Clerk rights are checked.

## 5. Taxpayers (shared by Record and Tax Liability)
- **Each unit has its own taxpayer list**; Record and Tax Liability use the **same** list (typed once).
- **Taxpayer = one NTN** (one CNIC gives one NTN): **CNIC, NTN** (at least one required), **Name**, **Category** (Ind / AOP / Company),
  **Cell no**, **Address**, **Taxpayer Status** (free text). A warning when the same CNIC or NTN is entered twice in the unit.
- **Business = one STRN** (Sales Tax Registration Number, 13 digits): a taxpayer can have **several businesses**, each with
  **STRN, Business name, Address, Principal activity, Registered on**. An STRN can be used only once in the unit.
  A taxpayer may have no business (units that deal with income tax).
- **Import from Excel** (Taxpayers screen): **Download template** (fixed headers, text columns, Instructions sheet), then
  **Import from Excel**. Headers are checked by name (missing / unknown / repeated column = nothing read). A preview shows
  duplicate STRNs in the file, rows with problems, STRNs already in the unit (update or skip), NTNs with several STRNs,
  and different names / CNICs, before anything is saved. Rows with the same NTN become one taxpayer with several businesses.
- Record files link to the **taxpayer (NTN)**; a liability links to the taxpayer and, optionally, to one **business (STRN)**.

## 6. Apps
### Record (files)
- Every file has a **file number** and is either:
  - **Misc. file:** title / subject, status (free text), or
  - **Taxpayer file:** linked taxpayer (CNIC/NTN/STRN, name, business name, address) and **Short File Status** (free text).
- **File movement:** who took a file and when it came back.

### Tax Liability
- Taxpayers are added here (same list as Record).
- **Liability:** tax year, tax type, order no. and date, section, amount, recovery stage, remarks,
  **appellate status**, **stayed** (yes / no), **Recoverable / Disputed / Irrecoverable** (added 21 Dec 2026 for the arrear lists).
- **Payments:** CPR no. (unique in the unit), date, amount. **Balance** = amount − payments (worked out automatically); 0 or less = "Fully paid".
- **Tax types:** Income Tax, Sales Tax, FED, Withholding, Other.
- **Recovery stages:** Demand raised, Notice issued, Appeal pending, Stay granted, Attachment, Recovered, Written off.
- **Tax Liability home:** total demand, paid, balance, outstanding count; + Liability, Taxpayers; search; filters
  (all / outstanding / fully paid, tax year, tax type, stage). **Liability page:** details, payments, + Payment.
- Taxpayer form shows the taxpayer's liabilities and balance, with a Liabilities button. Unit tile shows outstanding balance.
- **Arrear lists (21 Dec 2026):** the unit sales tax arrear lists (Unit-5ST / Unit-6ST Arrear, Sheet1) are imported with
  **Import arrear list**; **Arrear template** gives an empty sheet with the same columns.
  - Columns: S.No, Name, NTN/STRN, Tax Year/ONO (date), Demand Created, Appellate Status, Whether Stayed or not,
    Amount Recovered, Outstanding Balance, Remarks, Zone, Unit, Recoverable / Disputed / Irrecoverable. Headers are matched
    loosely (spaces, line breaks and case don't matter). The "Arrears" sheet is read, otherwise the first sheet.
  - One row = one **Sales Tax** liability of a taxpayer **already in the unit** (no taxpayers are added). Found by the
    13-digit STRN (the business; a 13-digit CNIC also matches) or the 7–9 digit NTN. A 12- (or 6-) digit number gets its lost leading 0 back.
    Rows whose taxpayer is not found are skipped and listed, so the taxpayer can be added and the file imported again.
  - "194/2022 17-May-22" → order no. 194/2022, tax year 2022, order date 17-May-2022 ("19/2025" has no date).
  - Amount Recovered → one payment (CPR "Arrear list <order no.>"). Outstanding Balance is not saved, only checked.
  - Recovery stage from the remarks: bank attached / sealing → Attachment; STR-16/17, demand notice, ONO, order in original →
    Notice issued; remand / appeal pending → Appeal pending; stayed → Stay granted. "Annulled" / "void" remarks are shown to check.
  - Same taxpayer and order no. already in the unit: update or skip (chosen in the preview). Same number and order on two rows: both skipped.

### DAK
- **Numbering:** both registers use a plain running number, e.g. **1, 2 … 332** (was Unit-05-1 until 11 Dec 2026)
  (no R/D prefix). Each register has its own count, which starts again from 1 every **1 January**. A number is unique within its year.
- **Receipt register:** diary no., date received, from, letter no. and date, subject, taxpayer (optional), marked to
  (unit staff or typed), status **Pending / Disposed**, remarks, scanned copy (PDF or picture, stored by the app, opened with an Open button).
- **Show cause notices:** entered as despatches with Type Show cause notice / Reminder (taxpayer, optional STRN, section, tax period, compliance date, amount, status Open / Replied / Order passed / Closed). Reminders link
  to their notice. The despatch no. is the notice no.; To and Subject are filled in automatically. Notices screen with search and an Overdue filter; the taxpayer screen shows its notices.
- **Despatch register:** despatch no., date, to, subject, mode (By hand, Post, Courier, Email, Other), taxpayer (optional),
  reply to a receipt (optional; can mark that receipt Disposed), remarks, scanned copy.
- **DAK home:** counts, + Receipt / + Despatch, register switch, search, filters (All / Pending / Disposed / This month).
- **Receipt page:** details, scanned copy, replies sent, + Reply. The unit tile shows pending letters. Scans are included in Backup.

## 7. Reports
PDF and Excel per app and unit; an office summary for the Admin. Officers see their units' reports; Clerks don't.
- **DAK:** receipt register (date range), pending letters (days pending), despatch register (date range).
- **Record:** files register (all / Misc. / Taxpayer), files out now (with whom, since, days out).
- **Tax Liability:** liability register (tax year, type, stage; demand, paid, balance), **arrear list** (outstanding demands in the
  layout of the unit arrear lists, largest first, with a total), outstanding by taxpayer, payments received (date range).
- **Office summary (Admin):** per unit: letters received / pending / sent, files / out, taxpayers, demand / paid / balance.
- Options → on-screen preview → **Save PDF** / **Save Excel** into `Documents\UMS Reports` (opens automatically). PDF has office,
  unit, title, period, printed by / when, page x of y, totals. Every saved report is in the audit log.
- Libraries: PDFsharp/MigraDoc (MIT) and ClosedXML (MIT), offline, no fee (see docs/licences).

## 8. Build plan
| Step | What | Status |
|---|---|---|
| 0 | Core: setup, login, users, audit log, backup | **Done** |
| 1 | Units with app ticks, unit dashboard with app tiles, rights groundwork (CreatedBy) | **Done** |
| 2 | Taxpayers + Record (files, file movement) | **Done** |
| 4 | DAK (receipt and despatch registers) — built before step 3 | **Done** |
| 3 | Tax Liability (liabilities, payments, balance) | **Done** |
| 5 | Reports (PDF / Excel) | **Done – in review** |
| 6 | LAN (several PCs) | When the user says so |

## 9. Rules built in from day one
1. **GUID primary keys** on every table.
2. Every record has `CreatedAt`, `UpdatedAt` (UTC), `DeviceId`, `CreatedBy` and `IsDeleted` (soft delete; nothing is hard-deleted).
3. Data access only through **EF Core**.
4. Every change is written to the **audit log** automatically (who, what, when).

## 10. Working rules
- **Before any change, Claude writes a plan and waits for approval.**
- Decisions go in this file; every change gets a dated entry in `CHANGELOG.md`.
