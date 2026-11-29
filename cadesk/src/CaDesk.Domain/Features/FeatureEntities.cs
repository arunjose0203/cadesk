using CaDesk.Domain.Common;

namespace CaDesk.Domain.Features;

public class FirmFeature : Entity, ITenantOwned
{
    public Guid FirmId { get; set; }
    public string FeatureKey { get; set; } = string.Empty;
    public bool IsEnabled { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
}

public static class FeatureKeys
{
    public const string ConnectedBanking = "connected-banking";
    public const string Banking = "banking";
    public const string EInvoicing = "einvoicing";
    public const string TaxCopilot = "tax-copilot";
    public const string UaeCorporateTax = "uae-tax";
    public const string PracticeHealth = "practice-health";
    public const string LedgerSync = "ledger-sync";
    public const string TaxLitigation = "tax-litigation";
    public const string EsgCsr = "esg-csr";
    public const string IbcCirp = "ibc-cirp";
    public const string Sa505Public = "sa505-public";
    public const string WhatsAppWebhook = "whatsapp-webhook";
    public const string PortalOtp = "portal-otp";

    public static readonly string[] DisabledByDefault =
    [
        ConnectedBanking,
        Banking,
        EInvoicing,
        TaxCopilot,
        UaeCorporateTax,
        PracticeHealth,
        LedgerSync,
        TaxLitigation,
        EsgCsr,
        IbcCirp,
        Sa505Public,
        WhatsAppWebhook,
        PortalOtp
    ];

    /// <summary>H1/H3 pilot gate: switched off by default for every firm (including DEMO/DEV/INTERNAL).</summary>
    public static readonly string[] PilotDisabled =
    [
        Sa505Public,
        LedgerSync,
        ConnectedBanking,
        Banking,
        EInvoicing,
        WhatsAppWebhook,
        PortalOtp
    ];

    public static readonly string[] AllConfigurable =
    [
        ConnectedBanking,
        EInvoicing,
        TaxCopilot,
        UaeCorporateTax,
        PracticeHealth,
        LedgerSync,
        TaxLitigation,
        EsgCsr,
        IbcCirp,
        Sa505Public,
        WhatsAppWebhook,
        PortalOtp
    ];
}
