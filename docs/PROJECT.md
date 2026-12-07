# Unit Management System — Project Document

This file is the single place where we record **what we decided and why**.
Every change to the plan gets a dated entry in [`CHANGELOG.md`](CHANGELOG.md).

---

## 1. Goal

A desktop app for the units (sections) of a government office (an FBR field formation).
Each unit has its own screens; the Admin sees all units, staff see only their own unit.

Units agreed so far (7 Dec 2026):
| Unit | Work |
|---|---|
| **DAK** | Receipt and despatch of letters |
| **Record** | Office files: where each file is and who has it |
| **Tax Liability** | Tax liabilities of the formation's taxpayers, payments and recovery |

**Only the Admin creates units** (Manage Units); a new install starts with no units.
Each unit has a type (DAK, Record, Tax Liability, Other) so the right screens attach to it.

## 2. Technology (agreed 7 Dec 2026: same as retail_shop)

| Part | Choice | Notes |
|---|---|---|
| Language | C# (.NET 10 LTS) | |
| UI | .NET MAUI, Windows desktop, UI written in C# | Same look ("Spatial UI") and building blocks as retail_shop |
| Database | SQLite via EF Core | One `ums.db` on the PC; `SchemaUpgrade` adds new tables/columns on start |
| Builds | GitHub Actions | Branches: build check. `main`: "Desktop preview (latest)" release |

## 3. Phases

### Phase 1 — one PC (current)
- SQLite on one PC, works offline.
- Core: first-run office setup, login, units, users per unit, roles, dashboard, audit log, backup.

### Later — several PCs over the LAN (when the user says so)
- Every unit's PC shares **SQL Server Express** on one main office PC. Only the database provider changes.

## 4. Rules we build in from day one (so the LAN step is easy)
1. **GUID primary keys** on every table.
2. Every record has `CreatedAt`, `UpdatedAt` (UTC), `DeviceId` and `IsDeleted` (soft delete; nothing is hard-deleted).
3. Data access only through **EF Core** (no SQLite-specific SQL, except the backup command).
4. Every change is written to the **audit log** automatically (who, what, when).

## 5. Roles
| Role | Can do |
|---|---|
| Admin | Everything: all units, Manage Units, Users, Audit Log, Office Settings, Backup |
| Officer | The units ticked for them (approvals in later phases) |
| Clerk | The units ticked for them (data entry in later phases) |

One person can be in charge of **several units**.

### After login (agreed 7 Dec 2026)
- **Admin:** office Dashboard with all units; can open any unit and all System pages.
- **One unit:** goes straight to that unit's dashboard.
- **Several units:** "Choose your unit" screen first, then that unit's dashboard; **Switch unit** in the menu.
- **No unit:** a note to ask the Admin.
- Inside a unit the menu shows only that unit's options.

## 6. Build plan
| Step | What | Status |
|---|---|---|
| 1 | Core: setup, login, units, users, roles, dashboard, audit log, backup | **Done – in review** |
| 2 | DAK: receipt and despatch registers | Next (plan first) |
| 3 | Record: files register and file movement | Planned |
| 4 | Tax Liability: taxpayers, liabilities, payments, recovery | Planned |
| 5 | Reports (PDF / Excel) | Planned |

## 7. Working rules
- **Before any change, Claude writes a plan and waits for approval.**
- Decisions go in this file; every change gets a dated entry in `CHANGELOG.md`.
