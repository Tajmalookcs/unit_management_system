# Changelog

## 21 Dec 2026

### Tax Liability: arrear lists (approved plan)
- **Import arrear list** (Tax Liability): reads a unit arrear list such as `Unit-5ST Arrear.xlsx` (Sheet1) as it is.
  Each row becomes a **Sales Tax liability** of a taxpayer **already in the unit**, found by STRN (13 digits) or NTN (7–9 digits).
  No taxpayers are added: rows whose taxpayer is not in the unit are skipped and listed in the preview.
- Lost leading zeros are put back (12-digit STRNs); "194/2022 17-May-22" gives order no., tax year and order date;
  Amount Recovered is saved as a payment; the total row at the bottom is not read.
- Preview before saving: new liabilities, demand total, taxpayers not found, duplicate rows, problems, rows to check
  (other name, balance that doesn't add up, annulled / void orders), corrected numbers; update or skip liabilities already in the unit.
  Saved in one go and written in the audit log.
- **Arrear template** saves `Documents\UMS Templates\Arrear list import template.xlsx` with the same columns and instructions.
- Liability: new fields **Appellate status**, **Stayed** and **Recoverable / Disputed / Irrecoverable** (form and liability page).
  The recovery stage is worked out from the remarks on import.
- New report **Arrear list**: outstanding demands in the arrear list layout, with a total; PDF / Excel.

## 18 Dec 2026

### Taxpayers: businesses (STRN) and import from Excel (approved plan)
- A **taxpayer** is one NTN (CNIC, NTN, name, **category**, **cell no**, address, status). A taxpayer can have **several
  businesses**, each with exactly **one STRN** (business name, address, principal activity, registered on).
- New **Taxpayer** screen: details, its businesses with **+ Add business**, Edit taxpayer, Liabilities.
- Old taxpayers are moved over once on start: their STRN / business name / address become one business.
- **Liability** form: optional **Business (STRN)**, or "Taxpayer as a whole" (income tax). Files stay linked to the taxpayer.
- **Download template** saves `Documents\UMS Templates\Taxpayers import template.xlsx` (same columns as the FBR list:
  Registration No, NTN, STRN, Category, Registered On, Name, Business Name, Cell No, Principal Activity, Address, Zone, Unit).
- **Import from Excel**: headers checked; preview of duplicates and problems; choose update or skip for STRNs already
  in the unit; saved in one go and written in the audit log. A row without an STRN adds only the taxpayer.

## 11 Dec 2026

### DAK: plain numbers and new list lines (approved plan)
- Diary no. and despatch no. are **plain numbers** (1, 2 … 332), still starting again from 1 every 1 January, own count per unit and register.
  The number box accepts digits only.
- Old numbers like Unit-05-12 are changed to 12 once when the app starts (left as they are if 12 is already used that year).
- Receipt and despatch lists show **"332 - 11-Nov-26, M/S Hajvery"** (number - date, from / to); the subject is on the second line.
- New receipt form opens with the cursor in **From**; new despatch form in **To**, with Mode set to **Courier**.
- **Enter** in any text box of a receipt / despatch form saves it.
- After a new receipt / despatch is saved, a **Saved** screen shows its number in large type (to write on the letter),
  with **New receipt / New despatch** (fresh form, next number) and **Close** (back to the register).

### DAK: despatch list for the courier (approved plan)
- **Despatch list** button in DAK: choose the date (today by default), optionally Courier only, tick the letters.
- **Save Excel / Save PDF** to `Documents\UMS Reports`, opened automatically. Heading: unit name, Formation (Settings);
  office name in italics; table Sr. · Desp. No · Particulars (to whom). Written in the audit log.
- Reports (step 5, 9 Dec) added to main together with this.

### Build on the user's PC
- `build.bat` in the project folder: checks the app is closed, gets the latest `main` from GitHub and builds into
  `UMS-desktop-preview` (no backup copies). Needs the .NET 10 SDK and the `maui-windows` workload (installed once).

## 9 Dec 2026

### Step 5: Reports (approved plan)
- **Reports** for Admin and Officers: in the Admin menu, in an Officer's unit menu, and a Reports button on the unit dashboard.
- Unit reports: DAK receipt register, pending letters, despatch register; Record files register, files out now;
  Tax Liability liability register, outstanding by taxpayer, payments received. Admin: office summary of all units.
- Each report: options (date range / filters) → preview on screen → Save PDF or Save Excel to `Documents\UMS Reports`, opened automatically.
- PDF: office, unit, title, period, summary, header row on every page, totals, printed by / when, page x of y.
- New libraries: PDFsharp-MigraDoc 6.2.4 and ClosedXML 0.105.1 (both MIT). Saved reports are written in the audit log.

## 8 Dec 2026

### Step 3: Tax Liability (approved plan)
- **Liability** per taxpayer of the unit: tax year, tax type, order no. and date, section, amount of demand, recovery stage, remarks.
- **Payments:** CPR no. (unique in the unit), date, amount, remarks. Balance worked out automatically; "Fully paid" at 0.
- **Tax Liability home:** total demand, paid, balance, outstanding; search; filters by status, tax year, tax type and stage.
- **Liability page:** details, totals, payments list, + Payment, Edit.
- Taxpayer form: liabilities summary and a Liabilities button. A taxpayer with liabilities can't be deleted.
- Unit dashboard: Tax Liability tile shows outstanding count and balance. Same rights; everything audited.
- DAK tested by the user and marked Done.

## 7 Dec 2026

### DAK: receipt and despatch registers (approved plan, built before Tax Liability)
- **Numbering** Unit-05-1, Unit-05-2… for both registers (own count each), starting again from 1 every 1 January; unique within the year.
  The form fills in the next number; it can be changed.
- **Receipt:** diary no., date received, from, letter no. and date, subject, taxpayer (optional), marked to (unit staff or typed),
  status Pending / Disposed, remarks, scanned copy (PDF / picture copied into the app's `scans` folder, opened with the PC's viewer).
- **Despatch:** despatch no., date, to, subject, mode, taxpayer (optional), reply to a receipt (can mark it Disposed), remarks, scanned copy.
- **DAK home:** counts (received today, pending, sent today, received this year), + Receipt / + Despatch, register switch, search, filters.
- **Receipt page:** details, Open scanned copy, Edit, replies sent and + Reply.
- Unit dashboard: DAK tile shows pending letters. Backup also copies scanned copies to `UMS Backups\scans`.
- Same rights as Record (Clerk edits only own entries); deletes are soft and audited.

### Step 2: Taxpayers and Record (approved plan)
- **Taxpayers** per unit (shared by Record and Tax Liability): CNIC, NTN, STRN (one required; CNIC/STRN 13 digits, NTN 7-9),
  name, business name, address, taxpayer status. Search; "save anyway?" warning for a duplicate CNIC / NTN / STRN.
- **Record:** files register with **Taxpayer file** (pick a taxpayer or add a new one in the same form, short file status)
  and **Misc. file** (title, status). File number unique in the unit. Search and filter (all / misc / taxpayer / out now).
- **File page:** details, where the file is now, **Give file / Return file** with dates and remarks, full movement history.
- **Rights:** a Clerk edits / deletes only their own taxpayers and files; Officer and Admin all. Deletes are soft and audited.
- Unit dashboard: Record tile shows files, files out and taxpayers. Tax Liability opens the taxpayer list.

### Step 1: units with apps (approved plan)
- Units are the office's units (Unit-05, Unit-06…). DAK, Record and Tax Liability are **apps inside each unit**.
- Manage Units: name, short code, officer in charge, description, and **tick-boxes for the unit's apps**. "Type of work" removed.
- Unit dashboard: details, a **tile for each app**, and staff. Officers and clerks get Unit Dashboard + the unit's apps in the menu.
- Each app has its screen with what it will hold (built in steps 2–4).
- Every record now stores **who created it** (for Officer / Clerk rights).
- Final plan written into `docs/PROJECT.md` (taxpayers per unit shared by Record and Tax Liability, file types, liability and DAK fields, rights).

### Units, users and login flow (approved plan)
- No ready-made units: the Admin creates every unit in Manage Units.
- A user can have several units: tick-boxes in Add / Edit User (new `UserUnits` table; old single unit moved over on start).
- After login: one unit → straight to that unit's dashboard; several → "Choose your unit", with **Switch unit** in the menu; none → ask the Admin.
- Inside a unit the menu shows only that unit. The Admin keeps the office dashboard, all units and System.

### Phase 1: Core (approved plan)
- New solution like retail_shop: `Ums.Core` (models), `Ums.Data` (EF Core + SQLite), `Ums.App` (.NET MAUI, Windows).
- First start: enter office details and create the Admin login.
- Login with "Remember me on this PC", change password, log out.
- Units: DAK, Record and Tax Liability are created on first start; the Admin can add, change, switch off or delete units.
- Each unit has its own menu item and screen (details, staff; its registers come in the next phases).
- Users: name, designation, role (Admin / Officer / Clerk) and unit. Officers and clerks see only their own unit.
- Dashboard: counts (units, users, logins and changes today) and the units.
- Audit log: every login and every change to units, users and settings, with search.
- Backup: one click saves a full copy to `Documents\UMS Backups`.
- GitHub Actions: build check on branches; `main` publishes "Desktop preview (latest)".

### Decisions
- Units: DAK (receipt / despatch), Record (files), Tax Liability (FBR field formation).
- Technology: same as retail_shop. One PC with SQLite for now; LAN (SQL Server Express on a main PC) later when the user says so.
