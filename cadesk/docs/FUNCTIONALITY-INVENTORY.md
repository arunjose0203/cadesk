# Functionality inventory

Made on 2 January 2027 by reading the source code: the menu (`web/src/shell/nav.ts`), each screen, the API calls it makes, and the tests that use those APIs.

What the columns mean:

- **API**: the server addresses the screen calls. None of them is a mock. Shared calls such as clients and sign-in are left out.
- **Menu permission**: what a person needs to see the screen. The server checks its own permissions separately.
- **API test files**: how many integration test files call those APIs on a real PostgreSQL database. It counts files, not how much of the screen they cover.
- **Own browser test**: the Playwright files that open the screen by name, other than `23-every-screen`, which opens all of them and fails on any crash or refused call.

A row here means the screen works and is tested to that extent. It does **not** mean a chartered accountant or a government tool has accepted its output; see `IMPLEMENTATION-REPORT.md`.

| Screen | Source | API | Menu permission | API test files | Own browser test |
|---|---|---|---|---|---|
| Tasks | `TasksPage.tsx` | /api/documents, /api/tasks | tasks.read | 3 | 03, 08 |
| Deadlines | `DeadlinesPage.tsx` | /api/compliance-types, /api/deadlines | compliance.read | 3 | — |
| Clients | `ClientsPage.tsx` | /api/client-groups, /api/deadlines, /api/documents, /api/upload-links | any member | 4 | 02, 05, 14, 17 |
| Billing & Time | `BillingPage.tsx` | /api/invoices, /api/timesheets | any member | 6 | 04 |
| Trial Balance Hub | `TrialBalancePage.tsx` | /api/trial-balance | trialbalance.read | 2 | 17, 21 |
| Tax Desk | `TaxPage.tsx` | /api/mca, /api/tax, /api/tds | computations.run | 8 | 10, 11, 12, 13 |
| TDS Desk | `TdsPage.tsx` | /api/mca, /api/tax, /api/tds | tds.read | 8 | 09, 21 |
| GSTR-1 & 3B | `Gstr1ExportPage.tsx` | /api/gst | gst.read | 2 | 06, 17 |
| Tax Audit (3CD) | `TaxAuditDeskPage.tsx` | /api/taxaudit | taxaudit.read | 3 | 10 |
| MCA / ROC | `McaCompliancePage.tsx` | /api/mca, /api/tax, /api/tds | mca.read | 8 | — |
| Advance Tax & 234 | `AdvanceTaxPage.tsx` | /api/advance-tax | advancetax.read | 3 | 17, 19, 21 |
| Presumptive Tax (44AD) | `PresumptiveTaxPage.tsx` | /api/presumptive | presumptive.read | 2 | 10 |
| Tax Notices & Scrutiny | `TaxNoticesPage.tsx` | /api/tax-copilot, /api/tax-notices | notices.read | 4 | 19, 21 |
| GST 2B Match | `GstReconciliationPage.tsx` | /api/gst | gst.read | 2 | — |
| GSTR-9 / 9C Desk | `Gstr9Page.tsx` | /api/gstr9 | gstr9.read | 2 | 19, 21 |
| Fixed Assets & Depr | `FixedAssetsPage.tsx` | /api/fixed-assets | assets.read | 3 | 19, 21 |
| Audit Workspace | `AuditWorkspacePage.tsx` | /api/audit | audit.read | 5 | — |
| AQMM Desk (ICAI) | `AqmmDeskPage.tsx` | /api/aqmm | aqmm.read | 4 | 14, 17, 22 |
| CARO 2020 Desk | `CaroAuditDeskPage.tsx` | /api/caro | caro.read | 2 | 07, 21 |
| Schedule III Desk | `Schedule3DeskPage.tsx` | /api/schedule3 | schedule3.read | 2 | 13, 17, 21 |
| Branch Audit (SA 600) | `BranchAuditDeskPage.tsx` | /api/branchaudit | branchaudit.read | 1 | 21 |
| Audit Committee (SA 260) | `AuditCommitteeDeskPage.tsx` | /api/auditcommittee | auditcommittee.read | 1 | 21 |
| Internal Audit (RCM & IFC) | `InternalAuditPage.tsx` | /api/internal-audit | internalaudit.read | 1 | 21 |
| Secretarial Audit (Sec 204) | `SecretarialAuditPage.tsx` | /api/secretarial-audit | secretarialaudit.read | 3 | 21, 22 |
| Cost Audit (CRA 1-4) | `CostAuditPage.tsx` | /api/cost-audit | costaudit.read | 3 | 21 |
| Transfer Pricing (Form 3CEB) | `TransferPricingPage.tsx` | /api/transfer-pricing | transferpricing.read | 2 | — |
| Anti-Profiteering (Sec 171) | `AntiProfiteeringPage.tsx` | /api/anti-profiteering | antiprofiteering.read | 2 | 21 |
| Foreign Remittance (15CA/CB) | `ForeignRemittancePage.tsx` | /api/foreign-remittance | foreignremittance.read | 2 | 19, 21 |
| Related Party (Sec 188) | `RelatedPartyPage.tsx` | /api/related-party | relatedparty.read | 3 | 21, 22 |
| Engagements & KYC | `EngagementKycPage.tsx` | /api/engagements, /api/kyc | engagement.read | 1 | — |
| DSC Custody | `DscPage.tsx` | /api/dsc | dsc.read | 1 | — |
| Payroll & PF/ESI | `PayrollPage.tsx` | /api/payroll | payroll.read | 1 | 19 |
| MIS & Reports | `ReportsPage.tsx` | /api/reports | reports.read | 1 | — |
| Client Desk | `PortalPage.tsx` | /api/portal, /api/service-requests | portal.read | 5 | — |
| Partner mobile desk | `PartnerMobileDeskPage.tsx` | /api/partner-companion | any member | 3 | — |
| Communications | `CommunicationsGatewayPage.tsx` | /api/communications | settings.manage | 4 | 21 |
| Audit Log | `AuditPage.tsx` | /api/audit-logs | audit.read | 3 | — |
| Bank Statements & BRS | `BankFeedsPage.tsx` | /api/bank, /api/connected-banking | bank.read | 5 | 17, 18 |
| Tally XML Bridge | `LedgerSyncDeskPage.tsx` | /api/bank, /api/ledger-sync | ledgersync.read, bank.read, ledger-sync | 7 | 13, 19 |
| E-Invoices & E-Way Bills | `EInvoicingPage.tsx` | /api/einvoicing | einvoice.read, einvoicing | 2 | 17, 18 |
| ITAT & HC Appeals | `TaxLitigationDeskPage.tsx` | /api/tax-litigation | taxlitigation.read, notices.read, tax-litigation | 2 | 19 |
| ESG & CSR Audit | `EsgCsrDeskPage.tsx` | /api/esg-csr | esgcsr.read, caro.read, audit.read, esg-csr | 2 | 19 |
| UAE Corporate Tax | `UaeCorporateTaxDesk.tsx` | /api/uae-tax | uaecorporatetax.read, uae-tax | 3 | 19 |
| IBC & CIRP Desk | `IbcCirpDeskPage.tsx` | /api/ibc-cirp | ibccirp.read, audit.read, ibc-cirp | 2 | 19 |
| Valuation & Health | `PracticeHealthDeskPage.tsx` | /api/practice-health | practicehealth.read, practice-health | 3 | 17, 19 |
| Security & Trust Vault | `SecurityComplianceVaultPage.tsx` | /api/security-compliance | settings.manage, security-compliance | 2 | 14, 20 |
| Team | `UsersPage.tsx` | /api/invitations, /api/permissions, /api/roles | users.read | 6 | 07, 14 |
| Plan & Billing | `SubscriptionsPage.tsx` | /api/subscriptions | settings.manage | 4 | 16 |
| Settings | `SettingsPage.tsx` | /api/custom-fields, /api/data-requests, /api/documents, /api/firm, /api/holidays, /api/notification-templates, /api/notifications, /api/reminders, /api/settings, /api/task-templates | settings.manage | 14 | — |
| My Account | `SecurityPage.tsx` | /api/auth, /api/me | any member | 11 | — |

50 screens. 13 have no browser test of their own beyond the one that opens every screen.
