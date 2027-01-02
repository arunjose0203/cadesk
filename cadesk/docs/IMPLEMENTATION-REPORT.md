# Implementation report: independent verification

Date: 2 January 2027. This covers the changes after commit `d5a7946`. The screens are listed in `FUNCTIONALITY-INVENTORY.md`. Both documents are new; the repository had neither before.

"Passed" below means a test was run on this code and passed. It does not mean a chartered accountant or a government tool has accepted the output.

## Results of the final run

| Check | Result |
|---|---|
| Unit tests | 1,061 of 1,061 passed |
| Integration tests, real API on PostgreSQL | 289 of 289 passed |
| Web unit tests, type check, ESLint | 152 of 152 passed, no errors or warnings |
| Playwright browser tests (Chrome) | 72 of 72 passed |
| Income tax worked out again in separate Python code | 900 of 900 figures within Rs 10 (FY 2024-25 to 2026-27, both regimes, three age groups, income from other sources only) |
| Section 234C interest worked out again the same way | 5 of 5 plans matched |

The integration tests ran in three parallel parts on one database.

## The 11 points checked

| # | Point | Finding |
|---|---|---|
| 1 | Screens use a real backend | 804 web calls compared with 840 server routes; none leads nowhere. All 50 screens open with no crash or refused call. |
| 2 | API endpoints | Partner desk and AQMM routes had no permission check. Fixed. |
| 3 | Database operations | AQMM evidence was never saved and re-import doubled advance tax. Fixed. Migrations 0093 and 0094 correct existing records. |
| 4 | Mock or hardcoded values | Invented audit results, marks and report text removed (below). |
| 5 | Validation | Checks added to fixed assets, FEMA, cost audit, practice health, and the audit and alert status lists. |
| 6 | Authorization and tenant isolation | A record could be filed under another firm's client. Blocked centrally on every save. A test now lists every data-changing route that lacks a permission. |
| 7 | Errors and boundary cases | Certified audits, paid invoices and repeated imports are covered by tests. |
| 8 | Unit and integration tests | Passed, as above. |
| 9 | Browser tests | Passed, as above. |
| 10 | Regressions | All suites were run in full after the last code change. |
| 11 | Statutory calculations and formats | Income tax and 234C checked separately. ITR files are checked against the published schemas in the code. Other calculations rest on the project's own tests. |

## Defects fixed

- **Secretarial and cost audits** began with every item "complied" and ready-made remarks. They now begin "Not reviewed", have no score or opinion, and can't be certified until all items are reviewed.
- **AQMM** auto-scoring gave marks nobody had checked. It now adds counts from CaDesk as evidence and gives no marks. Changing a certified score removes the certificate.
- **Related parties:** deals with no benchmark price were called arm's length. Editing a deal counted it twice against its omnibus limit.
- **Partner desk:** any staff member could approve invoices, time and forensic alerts, and see fees. A paid invoice could be reopened.
- **AIS import:** deposits and card payments were counted as income, and a cost was assumed for share sales.
- **Advance tax:** re-import doubled payments, late payments were credited to the wrong instalment, a new plan showed no 234C interest, and 234A/B/C ignored the Rs 100 rounding (Rule 119A).
- **ITR files:** placeholder dates, challans and home loan details now carry a warning.
- **FEMA:** a filing with no fair value passed the price check.
- **Fixed assets:** blank, negative or wrongly dated entries were accepted, and repeat verifications were counted twice.
- **Reports:** year ends printed as "26" instead of "2026"; an invented place and office address are gone.

## Remaining limitations

- No output file has been accepted by an official tool (ITR, TDS, GST, MCA), and no chartered accountant has reviewed the calculations.
- Statutory calculations other than income tax and 234C were not recalculated separately. Salary, capital gains and business income were not part of the 900 figures.
- 13 screens have no browser test beyond the one that opens every screen.
- Migration 0093 finds untouched items by a blank "updated" date. Certified audits are left as they were, even if they were certified under the old defaults.
- 234C counts an instalment paid partly late as wholly late when imported from the AIS, and adds a note to check it.
- Some return files still use placeholders when details are missing, such as the TAN. They carry warnings and must be completed before upload.
- The audit report's default place is "Mumbai", and some entries start as passed, such as sanctions and adverse media checks. These were seen but not changed.
- GitHub's own test results were not seen from this computer.
- Still to do outside the code: live servers, restore drills, Razorpay live keys, legal pages and pilot firms. See `ROADMAP-PRODUCTION.md`.

## Changed files

- `docs/FUNCTIONALITY-INVENTORY.md`
- `docs/IMPLEMENTATION-REPORT.md`
- `src/CaDesk.Api/Endpoints/AqmmEndpoints.cs`
- `src/CaDesk.Api/Endpoints/PartnerCompanionEndpoints.cs`
- `src/CaDesk.Application/AdvanceTax/AdvanceTaxService.cs`
- `src/CaDesk.Application/Aqmm/AqmmService.cs`
- `src/CaDesk.Application/BankFeeds/BankFeedService.cs`
- `src/CaDesk.Application/CostAudit/CostAuditService.cs`
- `src/CaDesk.Application/FixedAssets/FixedAssetService.cs`
- `src/CaDesk.Application/ForeignRemittance/ForeignRemittanceService.cs`
- `src/CaDesk.Application/PartnerCompanion/PartnerCompanionModels.cs`
- `src/CaDesk.Application/PartnerCompanion/PartnerCompanionService.cs`
- `src/CaDesk.Application/PracticeHealth/PracticeHealthService.cs`
- `src/CaDesk.Application/RelatedParty/RelatedPartyService.cs`
- `src/CaDesk.Application/SecretarialAudit/SecretarialAuditService.cs`
- `src/CaDesk.Application/Tax/AnnualInformationStatementParser.cs`
- `src/CaDesk.Application/Tax/BusinessItrJsonHelper.cs`
- `src/CaDesk.Application/Tax/Itr2JsonBuilder.cs`
- `src/CaDesk.Application/Tax/Itr3JsonBuilder.cs`
- `src/CaDesk.Application/Tax/Itr5JsonBuilder.cs`
- `src/CaDesk.Application/Tax/Itr6JsonBuilder.cs`
- `src/CaDesk.Application/Tax/PersonalItrJsonHelper.cs`
- `src/CaDesk.Application/Tax/TaxComputationService.cs`
- `src/CaDesk.Domain/AdvanceTax/AdvanceTaxEntities.cs`
- `src/CaDesk.Domain/Audit/AuditorReportEntities.cs`
- `src/CaDesk.Domain/Caro/CaroEntities.cs`
- `src/CaDesk.Domain/Common/FinancialYearText.cs`
- `src/CaDesk.Domain/CostAudit/CostAuditEntities.cs`
- `src/CaDesk.Domain/EsgCsr/EsgCsrEntities.cs`
- `src/CaDesk.Domain/RelatedParty/RelatedPartyEntities.cs`
- `src/CaDesk.Domain/SecretarialAudit/SecretarialAuditEntities.cs`
- `src/CaDesk.Infrastructure/Persistence/AppDbContext.cs`
- `src/CaDesk.Infrastructure/Persistence/Migrations/0093_no_unproven_audit_claims.sql`
- `src/CaDesk.Infrastructure/Persistence/Migrations/0094_no_assumed_ecb_answer.sql`
- `tests/CaDesk.IntegrationTests/CostAuditTests.cs`
- `tests/CaDesk.IntegrationTests/NoInventedIdentifiersTests.cs`
- `tests/CaDesk.IntegrationTests/NoUnprovenClaimsTests.cs`
- `tests/CaDesk.IntegrationTests/SecretarialAuditTests.cs`
- `tests/CaDesk.IntegrationTests/Sprint62SecurityIntegrationTests.cs`
- `tests/CaDesk.IntegrationTests/StaffAccessTests.cs`
- `tests/CaDesk.UnitTests/AdvanceTaxUnitTests.cs`
- `tests/CaDesk.UnitTests/GstAndAisImportUnitTests.cs`
- `tests/CaDesk.UnitTests/NoUnprovenClaimsUnitTests.cs`
- `web/e2e/19-desk-saves.spec.ts`
- `web/e2e/22-unproven-claims.spec.ts`
- `web/e2e/23-every-screen.spec.ts`
- `web/src/AdvanceTaxPage.tsx`
- `web/src/api/platform.ts`
- `web/src/App.tsx`
- `web/src/AqmmDeskPage.tsx`
- `web/src/CostAuditPage.tsx`
- `web/src/PartnerMobileDeskPage.tsx`
- `web/src/PracticeHealthDeskPage.tsx`
- `web/src/RelatedPartyPage.tsx`
- `web/src/SecretarialAuditPage.tsx`
- `web/src/shell/nav.ts`
- `web/src/TaxPage.tsx`
