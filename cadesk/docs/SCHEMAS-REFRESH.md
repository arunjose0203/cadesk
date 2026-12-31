# Yearly Statutory Schema & Calendar Refresh Plan (`Sprint 79.5`)

CaDesk bundles official government JSON schemas, TDS return format definitions, GST rules, and compliance due-date calendars. Every Indian assessment year (especially starting **FY 2026-27 / AY 2027-28** under the **Income-tax Act, 2025**) introduces new XML/JSON schemas and utility versions.

## 1. Refresh Schedule & Named Owners

| Schema / Asset | Authority | Current Built-In Version | Refresh Date / Trigger | Owner Role | Target Files |
| --- | --- | --- | --- | --- | --- |
| **ITR-1, ITR-2, ITR-3, ITR-4, ITR-5, ITR-6, ITR-7** | CBDT (`incometax.gov.in`) | AY 2026-27 (ITR-1/4 V1.1, ITR-2 V1.2, ITR-6 V1.0) | **By 15 May** annually (post-Finance Act notifications & CBDT JSON schema release) | Direct Tax Schema Owner | `docs/schemas/itr/`, `IncomeTaxJsonExporter.cs` |
| **Form 3CA / 3CB / 3CD** | CBDT | Schema `V2.5_0` (up to AY 2026-27) | **By 15 July** annually (well ahead of 30 Sep Tax Audit deadline) | Tax Audit Schema Owner | `docs/schemas/3cd/`, `TaxAudit3CdService.cs` |
| **TDS Returns (24Q / 26Q / 27Q → Forms 138/140/144)** | Protean TIN / ITD | `FVU 9.5` / `FVU 1.2` (`2026`) | **Quarterly**: 15 Apr, 15 Jul, 15 Oct, 15 Jan (within 5 days of Protean FVU release) | TDS Compliance Owner | `docs/schemas/tds/`, `TdsRpuExporter.cs`, `web/src/tds/tdsHelpers.ts` |
| **GSTR-1 Offline JSON & GSTR-3B Rules** | GSTN (`gst.gov.in`) | Offline Tool v3.1+ (Post-July 2025 3B Table 3 lock) | **Quarterly** + within 7 days of GST Council / CBIC advisories | GST Compliance Owner | `web/src/gst/gstr1.ts`, `gstr3b.ts` |
| **GSTR-9 / 9C Annual Return** | GSTN | FY 2024-25 / 2025-26 Table Rules | **By 15 October** annually (ahead of 31 Dec annual return due date) | GST Compliance Owner | `web/src/gst/gstr9.ts`, `Gstr9Service.cs` |
| **Compliance Calendar & Gazetted Holidays** | CBDT / CBIC / MCA / States | FY 2026-27 base calendar | **By 20 March** for upcoming FY + same-day check on statutory extension circulars | Compliance Operations Owner | `DueDateRuleSeeder` / `ComplianceService.cs` |

## 2. Income-tax Act, 2025 Transition Checklist (`FY 2026-27 / AY 2027-28`)

1. Track CBDT notification of new ITR forms and updated Form 3CD clause mappings replacing Income-tax Act, 1961 section numbers.
2. Confirm TDS quarter exports transition cleanly to **Forms 138, 140, 143, and 144** for FY 2026-27 transactions and test generated `.txt` files against the matching Protean FVU utility (`FVU 1.2+`) before opening the quarter to paying firms.
3. Update [StatutorySchemaRegistry.cs](file:///c:/cadesk/cadesk/src/CaDesk.Application/Compliance/StatutorySchemaRegistry.cs) (`VerifiedThroughPeriod` and `BuiltInVersion`) only **after** sample files pass the official ITD/GSTN/Protean offline utilities.

## 3. UI Staleness Warnings

`GET /api/system/schemas?period=<AY/FY>` and the `<SchemaNotice />` component on Direct Tax (`TaxPage`), Form 3CD (`TaxAuditDeskPage`), TDS RPU Export (`TdsRpuExportTab`), and GSTR-1/3B/9 (`Gstr1ExportPage`, `Gstr9Page`) automatically display an amber statutory banner whenever a user selects a period or the current Indian assessment year advances beyond `VerifiedThroughPeriod`.

## 4. Verification After Any Schema Update

1. Place official schema JSON/XSD/PDFs under `docs/schemas/{itr|3cd|tds}/`.
2. Update exporter mappings and bump `StatutorySchemaRegistry`.
3. Run `dotnet test CaDesk.slnx` (unit + integration) and `cd web && npm test && npm run e2e`.
4. Smoke-import generated files into the official **ITD JSON utility**, **Protean FVU**, and **GSTN Offline Tool**, recording sign-off in `docs/PILOT.md`.
