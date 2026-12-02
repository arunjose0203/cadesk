using CaDesk.Domain.Common;

namespace CaDesk.Domain.Privacy;

/// <summary>
/// A DPDP Act 2023 rights request from a data principal (usually a client of the firm): see, correct or erase
/// their personal data, nominate someone, or raise a grievance (Sprint 77.2). The firm is the data fiduciary.
/// </summary>
public class DataPrincipalRequest : Entity, ITenantOwned
{
    public Guid FirmId { get; set; }
    public Guid? ClientId { get; set; }
    public Guid? PortalUserId { get; set; }
    public string Kind { get; set; } = DataRequestKinds.Access;
    public string Status { get; set; } = DataRequestStatuses.Open;
    public string Source { get; set; } = DataRequestSources.Staff;
    public string RequesterName { get; set; } = "";
    public string? RequesterEmail { get; set; }
    public string? RequesterPhone { get; set; }
    public string Details { get; set; } = "";
    public string? Resolution { get; set; }
    public DateTime DueAt { get; set; }
    public DateTime? CompletedAt { get; set; }
    public Guid? HandledBy { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime? UpdatedAt { get; set; }
}

public static class DataRequestKinds
{
    public const string Access = "access";
    public const string Correction = "correction";
    public const string Erasure = "erasure";
    public const string Grievance = "grievance";
    public const string Nomination = "nomination";
    public static readonly string[] All = [Access, Correction, Erasure, Grievance, Nomination];
}

public static class DataRequestStatuses
{
    public const string Open = "open";
    public const string InProgress = "in_progress";
    public const string Completed = "completed";
    public const string Rejected = "rejected";
    public static readonly string[] All = [Open, InProgress, Completed, Rejected];
    public static bool IsClosed(string status) => status is Completed or Rejected;
}

public static class DataRequestSources
{
    public const string Portal = "portal";
    public const string Staff = "staff";
}
