using CaDesk.Domain.Common;

namespace CaDesk.Domain.SecurityCompliance;

public static class SecurityFrameworks
{
    public const string Iso27001_2022 = "Controls aligned to ISO/IEC 27001:2022";
    public const string Soc2_TypeII = "Controls aligned to SOC 2 Criteria";
    public const string DpdpAct2023 = "Digital Personal Data Protection Act 2023";
}

public static class SecurityControlCategory
{
    public const string AccessControl = "Access Control & Tenant Isolation"; // ISO A.5, A.9; SOC 2 CC6.1-CC6.3
    public const string Cryptography = "Cryptography & Key Management";        // ISO A.8.24, A.10; SOC 2 CC6.6-CC6.7
    public const string OperationsSecurity = "Operations & Vulnerability Defense"; // ISO A.8.7-A.8.23, A.12; SOC 2 CC7.1-CC7.4
    public const string PhysicalAndCloud = "Physical & Cloud Infrastructure";  // ISO A.7, A.11; SOC 2 CC6.4-CC6.5
    public const string DataPrivacyAndGovernance = "Privacy, DPDP & Data Governance"; // SOC 2 Privacy, DPDP 2023
}

public static class SecurityControlStatus
{
    public const string Compliant = "Compliant";
    public const string PartiallyCompliant = "PartiallyCompliant";
    public const string UnderReview = "UnderReview";
    public const string NotApplicable = "NotApplicable";
}

public class SecurityAssessment : TenantEntity
{
    public string AssessmentPeriod { get; set; } = "2024-25";
    public string Status { get; set; } = "Active"; // Active, Certified, Published

    public int OverallScorePercentage { get; set; }
    public int TotalControlsCount { get; set; }
    public int CompliantControlsCount { get; set; }
    public int PartiallyCompliantCount { get; set; }

    // Pillar Scores (Percentage 0-100)
    public int AccessControlScore { get; set; }
    public int CryptographyScore { get; set; }
    public int OperationsScore { get; set; }
    public int PhysicalScore { get; set; }
    public int PrivacyScore { get; set; }

    public string? CertifiedByPartner { get; set; }
    public string? PartnerMembershipNo { get; set; }
    public DateTime? LastEvaluatedAt { get; set; }
    public DateTime? CertifiedAt { get; set; }
}

public class SecurityControlEvidence : TenantEntity
{
    public Guid AssessmentId { get; set; }
    public string ControlCode { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public string Category { get; set; } = SecurityControlCategory.AccessControl;
    public string FrameworkMapping { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public string VerificationMethod { get; set; } = string.Empty;

    public string Status { get; set; } = SecurityControlStatus.UnderReview;
    public bool IsAutomatedTelemetry { get; set; }
    public string? TelemetrySignal { get; set; }
    public string? EvidenceNotes { get; set; }
    public DateTime? LastTestedAt { get; set; }
}

public sealed record SecurityControlDef(
    string Code,
    string Title,
    string Category,
    string FrameworkMapping,
    string Description,
    string VerificationMethod
);

public static class StandardSecurityControls
{
    public static readonly IReadOnlyList<SecurityControlDef> All =
    [
        // Pillar 1: Access Control & Tenant Isolation
        new(
            "AC-01",
            "Two-Lock Multi-Tenant Data Isolation & RLS",
            SecurityControlCategory.AccessControl,
            "ISO 27001 A.5.15 / SOC 2 CC6.1, CC6.3",
            "Mandatory dual-layer isolation: ASP.NET Core middleware validates tenant token claims and PostgreSQL Row-Level Security (RLS) dynamically filters queries using current_setting('app.current_firm'). Cross-firm leakage is physically barred at the database engine level.",
            "Automated SQL RLS policy verification & cross-tenant query unit test suite."
        ),
        new(
            "AC-02",
            "Role-Based Access Control (RBAC) & Separation of Duties",
            SecurityControlCategory.AccessControl,
            "ISO 27001 A.5.18 / SOC 2 CC6.2, CC6.3",
            "Granular permission matrix with strict separation of duties: Staff preparers cannot approve their own working papers; manager review required before partner sign-off; billing permissions isolated.",
            "Automated role permission mapping & maker-checker workflow gates."
        ),
        new(
            "AC-03",
            "Mandatory Multi-Factor Authentication (MFA / RFC 6238 TOTP)",
            SecurityControlCategory.AccessControl,
            "ISO 27001 A.8.5 / SOC 2 CC6.1",
            "Time-based one-time passwords (TOTP) compliant with RFC 6238. MfaSetupGate blocks unverified sessions from accessing tenant workspace until authenticated.",
            "Telemetry scan of user mfa_enabled status across firm roles."
        ),
        new(
            "AC-04",
            "Automated Session Timeout & Inactivity Lockout",
            SecurityControlCategory.AccessControl,
            "ISO 27001 A.5.17, A.8.1 / SOC 2 CC6.1",
            "Client and server-side inactivity timeout (configurable 15 minutes). Browser event listeners clear active access tokens and force refresh re-authentication.",
            "Client event tracking & token expiration inspection."
        ),

        // Pillar 2: Cryptography & Key Management
        new(
            "CR-01",
            "AES-256 Data Encryption at Rest & Daily Encrypted Backups",
            SecurityControlCategory.Cryptography,
            "ISO 27001 A.8.24 / SOC 2 CC6.6, CC6.7",
            "Database storage, settings secrets (ISecretStore), and daily automated PostgreSQL pg_dump archives are encrypted with AES-256-CBC with HMAC integrity validation.",
            "Backup script inspection and AES-256 key store verification."
        ),
        new(
            "CR-02",
            "TLS 1.3 Transport Encryption & HSTS Preload",
            SecurityControlCategory.Cryptography,
            "ISO 27001 A.8.20 / SOC 2 CC6.6",
            "All network traffic is encrypted with TLS 1.3 via Caddy reverse proxy with automated Let's Encrypt certificates. HTTP Strict Transport Security (HSTS) with max-age=31536000 and preload.",
            "Caddy reverse proxy SSL configuration check & TLS cipher evaluation."
        ),
        new(
            "CR-03",
            "Immutable Audit Trail & SHA-256 Workpaper Hashing",
            SecurityControlCategory.Cryptography,
            "ISO 27001 A.8.15 / SOC 2 CC7.2, PI1.1",
            "Every create, update, and delete operation is appended to an immutable, monthly-partitioned audit table. Completed SA 230 audit workpapers receive a cryptographic SHA-256 seal.",
            "AuditLog table partition check and SHA-256 hash validator."
        ),
        new(
            "CR-04",
            "Hardware USB DSC Token & Signer PAN Custody Registry",
            SecurityControlCategory.Cryptography,
            "ISO 27001 A.8.24 / SOC 2 CC6.1",
            "Class 3 Digital Signature Certificate tracking with signer PAN cross-validation, expiry countdowns, and complete custody movement audit trails (Vault, Staff, Client, Transit).",
            "DSC token master status inspection and custody log check."
        ),

        // Pillar 3: Operations & Vulnerability Defense
        new(
            "OP-01",
            "ClamAV Antivirus & Real-Time Malware Scanning",
            SecurityControlCategory.OperationsSecurity,
            "ISO 27001 A.8.7 / SOC 2 CC7.1",
            "All client and staff file uploads to the Document Vault undergo real-time ClamAV antivirus stream scanning. Infected files are blocked and quarantined immediately.",
            "DocumentService ClamAV daemon connectivity & scan status check."
        ),
        new(
            "OP-02",
            "Grandfather-Father-Son (GFS) Backup Rotation & Restore Testing",
            SecurityControlCategory.OperationsSecurity,
            "ISO 27001 A.8.13 / SOC 2 A1.2, A1.3",
            "Automated backup engine maintains 7 daily, 4 weekly, and 12 monthly snapshots. Automated restore scripts verify point-in-time recovery without production downtime.",
            "Backup log rotation evaluation & restore script dry run."
        ),
        new(
            "OP-03",
            "Prometheus Metrics & Structured JSON Telemetry Logging",
            SecurityControlCategory.OperationsSecurity,
            "ISO 27001 A.8.16 / SOC 2 CC7.2, CC7.3",
            "Telemetry middleware logs structured JSON entries with request latency, firm ID, and HTTP status codes. Metrics exported via /metrics for continuous monitoring.",
            "Prometheus endpoint inspection and Serilog JSON stream check."
        ),
        new(
            "OP-04",
            "Sliding-Window Rate Limiting & Anti-Brute Force Protection",
            SecurityControlCategory.OperationsSecurity,
            "ISO 27001 A.8.5, A.8.20 / SOC 2 CC6.1",
            "ASP.NET Core RateLimiter middleware enforces sliding-window quotas on login, public external confirmation links, and client portal endpoints to mitigate credential stuffing.",
            "Rate limiter policy inspection."
        ),

        // Pillar 4: Physical & Cloud Infrastructure
        new(
            "PE-01",
            "Hardened Multi-Stage Docker Containers & Non-Root Execution",
            SecurityControlCategory.PhysicalAndCloud,
            "ISO 27001 A.8.8 / SOC 2 CC6.4",
            "Container images built using multi-stage Dockerfiles. Web API and SPA execute under unprivileged user 'appuser' (UID 10001) with read-only root system protections.",
            "Dockerfile security audit and container user inspection."
        ),
        new(
            "PE-02",
            "Tier-IV Cloud Datacenter Physical Security & Redundancy",
            SecurityControlCategory.PhysicalAndCloud,
            "ISO 27001 A.7.1-A.7.4 / SOC 2 CC6.4, CC6.5",
            "Infrastructure hosted in Tier-IV hyperscale cloud facilities certified under ISO 27001, SOC 1/2/3, with biometric access, 24/7 CCTV, and N+2 redundant power.",
            "Cloud provider SOC 2 Type II audit report attestation review."
        ),
        new(
            "PE-03",
            "Data Sovereignty & Local Jurisdictional Residency (India)",
            SecurityControlCategory.PhysicalAndCloud,
            "ISO 27001 A.5.31 / SOC 2 Privacy P1.1",
            "All firm financial records, tax returns, and client workpapers are stored exclusively in cloud regions within the Republic of India (Mumbai / Pune) compliant with RBI & DPDP Act.",
            "Cloud region configuration audit."
        ),

        // Pillar 5: Privacy, DPDP & Data Governance
        new(
            "PR-01",
            "Purpose Limitation, DPDP 2023 Consent & Two-Lock Data Purge",
            SecurityControlCategory.DataPrivacyAndGovernance,
            "ISO 27001 A.5.34 / SOC 2 Privacy P3.1, P4.1",
            "Digital Engagement letters (SA 210) capture statutory audit mandate and client data consent. Tenant-level cascading purge enables instant zeroization upon contract termination.",
            "Engagement letter consent registry & tenant purge verification."
        ),
        new(
            "PR-02",
            "Sub-Processor Governance & Zero External Model Training",
            SecurityControlCategory.DataPrivacyAndGovernance,
            "ISO 27001 A.5.19-A.5.23 / SOC 2 CC9.2",
            "Documented sub-processor list. Client accounting books, financial ledgers, and PAN/GSTIN records are never fed to external LLMs or public model training queues.",
            "Sub-processor data flow audit and vendor risk assessment checklist."
        ),
        new(
            "PR-03",
            "Client Confidentiality, Non-Disclosure & ICAI Code of Ethics (Clause 1)",
            SecurityControlCategory.DataPrivacyAndGovernance,
            "ISO 27001 A.5.24 / ICAI Code of Ethics / DPDP Sec 8",
            "Firm partners and staff execute mandatory annual Non-Disclosure Agreements (NDAs) and independence declarations. ICAI Code of Ethics Clause 1 confidentiality enforced across all audit and tax documentation.",
            "Annual staff independence affirmation registry & NDA tracker."
        )
    ];
}
