using CaDesk.Domain.EInvoicing;

namespace CaDesk.Application.EInvoicing;

/// <summary>A seller, buyer, consignor or consignee. Gstin is "URP" for an unregistered or overseas party.</summary>
public record PartyDetails(
    string Gstin,
    string LegalName,
    string? TradeName,
    string Address1,
    string? Address2,
    string Location,
    int Pincode,
    string StateCode, // two digits; 96 for another country
    string? Phone = null,
    string? Email = null);

public record DocumentItem(
    string Description,
    bool IsService,
    string HsnCode,
    decimal Quantity,
    string? Unit,
    decimal UnitPrice,
    decimal Discount,
    decimal GstRate,
    decimal CessRate = 0m);

public record ExportDetails(string? ShippingBillNumber, DateOnly? ShippingBillDate, string? PortCode, string? CurrencyCode, string? CountryCode);

/// <summary>What the client's document says. Tax and totals are worked out from it, never typed.</summary>
public record PrepareEInvoiceRequest(
    Guid ClientId,
    Guid? InvoiceId,
    EInvoiceDocType DocType,
    string DocNumber,
    DateOnly DocDate,
    EInvoiceSupplyType SupplyType,
    bool ReverseCharge,
    PartyDetails Seller,
    PartyDetails Buyer,
    string PlaceOfSupply,
    List<DocumentItem> Items,
    decimal OtherCharges = 0m,
    decimal RoundOff = 0m,
    string? OriginalDocNumber = null,
    DateOnly? OriginalDocDate = null,
    ExportDetails? Export = null);

public record EInvoiceDto(
    Guid Id,
    Guid ClientId,
    string ClientName,
    string ClientCode,
    Guid? InvoiceId,
    EInvoiceDocType DocType,
    string DocNumber,
    DateOnly DocDate,
    string FinancialYear,
    string SupplierGstin,
    string SupplierTradeName,
    string RecipientGstin,
    string RecipientLegalName,
    EInvoiceSupplyType SupplyType,
    decimal TotalTaxableValue,
    decimal CgstAmount,
    decimal SgstAmount,
    decimal IgstAmount,
    decimal CessAmount,
    decimal TotalInvoiceValue,
    string? Irn,
    string? SignedQrCode,
    string? AckNo,
    DateTimeOffset? AckDate,
    EInvoiceStatus Status,
    string? CancelReason,
    string? CancelRemarks,
    DateTimeOffset? CancelledAt,
    DateTime CreatedAt,
    /// <summary>False for records made before addresses and items were kept: they must be edited before upload.</summary>
    bool HasDetails);

public record EWayBillDto(
    Guid Id,
    Guid ClientId,
    string ClientName,
    string ClientCode,
    Guid? EInvoiceId,
    string? EwbNumber,
    DateTimeOffset? EwbDate,
    DateTimeOffset? ValidUntil,
    int RemainingHours,
    EwbSupplyType SupplyType,
    EwbSubSupplyType SubSupplyType,
    string DocType,
    string DocNumber,
    DateOnly DocDate,
    string FromGstin,
    string FromTradeName,
    string FromPincode,
    int FromStateCode,
    string ToGstin,
    string ToTradeName,
    string ToPincode,
    int ToStateCode,
    decimal TotalValue,
    string HsnCode,
    int DistanceKm,
    EwbTransportMode TransportMode,
    EwbVehicleType VehicleType,
    string? VehicleNumber,
    string? TransporterId,
    string? TransporterName,
    EwbStatus Status,
    string? CancelReason,
    DateTimeOffset? CancelledAt,
    DateTime CreatedAt,
    bool HasDetails);

public record EInvoicingSummaryDto(
    int DraftEInvoices,
    int ActiveIrnCount,
    int CancelledIrnCount,
    decimal TotalEInvoicedValue,
    int DraftEWayBills,
    int ActiveEWayBills,
    int ExpiringSoonEwbCount,
    decimal TotalEwbValue);

public record PrepareEWayBillRequest(
    Guid ClientId,
    Guid? EInvoiceId,
    EwbSupplyType SupplyType,
    EwbSubSupplyType SubSupplyType,
    string? SubSupplyDescription,
    string DocType, // INV, BIL, BOE, CHL, OTH
    string DocNumber,
    DateOnly DocDate,
    PartyDetails From,
    PartyDetails To,
    /// <summary>State the goods leave from, when it is not the consignor's own state.</summary>
    string? DispatchStateCode,
    /// <summary>State the goods go to, when it is not the consignee's own state.</summary>
    string? ShipToStateCode,
    /// <summary>Null: IGST when the two states differ. True for SEZ supplies.</summary>
    bool? UseIgst,
    List<DocumentItem> Items,
    decimal OtherCharges,
    int DistanceKm, // 0: the portal works it out from the PIN codes
    EwbTransportMode TransportMode,
    EwbVehicleType VehicleType,
    string? VehicleNumber,
    string? TransporterId,
    string? TransporterName,
    string? TransportDocNumber,
    DateOnly? TransportDocDate);

public record UploadFileRequest(List<Guid> Ids);
public record UploadFileDto(string FileName, string Content, int Count);

/// <summary>What the Invoice Registration Portal gave for one document.</summary>
public record RecordIrnRequest(string Irn, string AckNo, DateTimeOffset AckDate, string? SignedQrCode);
/// <summary>The portal's response JSON, pasted or uploaded as it is.</summary>
public record ImportIrpResponseRequest(string Json);
public record IrpResponseResult(string? DocNumber, string? Irn, bool Recorded, string Message);

/// <summary>Records a cancellation already made on the portal.</summary>
public record CancelEInvoiceRequest(string Reason, string? Remarks, DateTimeOffset? CancelledAt = null);

public record RecordEwbNumberRequest(string EwbNumber, DateTimeOffset EwbDate, DateTimeOffset? ValidUntil);

public record UpdateEWayBillPartBRequest(
    string VehicleNumber,
    string? TransporterId,
    string? TransporterName,
    string Reason,
    DateTimeOffset? ValidUntil = null);

public record CancelEWayBillRequest(string Reason, DateTimeOffset? CancelledAt = null);
