using CaDesk.Domain.EInvoicing;

namespace CaDesk.Application.EInvoicing;

/// <summary>
/// Prepares files for the government portals and records what the portals return.
/// CaDesk never makes up an IRN acknowledgement, signed QR code or e-way bill number.
/// </summary>
public interface IEInvoicingService
{
    Task<List<EInvoiceDto>> GetEInvoicesAsync(Guid? clientId, EInvoiceStatus? status, CancellationToken ct = default);
    Task<EInvoiceDto?> GetEInvoiceByIdAsync(Guid id, CancellationToken ct = default);
    Task<PrepareEInvoiceRequest?> GetEInvoiceDetailsAsync(Guid id, CancellationToken ct = default);
    Task<EInvoiceDto> PrepareEInvoiceAsync(PrepareEInvoiceRequest req, CancellationToken ct = default);
    Task<EInvoiceDto> UpdateEInvoiceAsync(Guid id, PrepareEInvoiceRequest req, CancellationToken ct = default);
    Task DiscardEInvoiceAsync(Guid id, CancellationToken ct = default);
    Task<UploadFileDto> BuildEInvoiceFileAsync(UploadFileRequest req, CancellationToken ct = default);
    Task<EInvoiceDto> RecordIrnAsync(Guid id, RecordIrnRequest req, CancellationToken ct = default);
    Task<List<IrpResponseResult>> ImportIrpResponseAsync(ImportIrpResponseRequest req, CancellationToken ct = default);
    Task<EInvoiceDto> CancelEInvoiceAsync(Guid id, CancelEInvoiceRequest req, CancellationToken ct = default);

    Task<List<EWayBillDto>> GetEWayBillsAsync(Guid? clientId, EwbStatus? status, CancellationToken ct = default);
    Task<EWayBillDto?> GetEWayBillByIdAsync(Guid id, CancellationToken ct = default);
    Task<PrepareEWayBillRequest?> GetEWayBillDetailsAsync(Guid id, CancellationToken ct = default);
    Task<EWayBillDto> PrepareEWayBillAsync(PrepareEWayBillRequest req, CancellationToken ct = default);
    Task<EWayBillDto> UpdateEWayBillAsync(Guid id, PrepareEWayBillRequest req, CancellationToken ct = default);
    Task DiscardEWayBillAsync(Guid id, CancellationToken ct = default);
    Task<UploadFileDto> BuildEWayBillFileAsync(UploadFileRequest req, CancellationToken ct = default);
    Task<EWayBillDto> RecordEwbNumberAsync(Guid id, RecordEwbNumberRequest req, CancellationToken ct = default);
    Task<EWayBillDto> UpdateEWayBillPartBAsync(Guid id, UpdateEWayBillPartBRequest req, CancellationToken ct = default);
    Task<EWayBillDto> CancelEWayBillAsync(Guid id, CancelEWayBillRequest req, CancellationToken ct = default);

    Task<EInvoicingSummaryDto> GetSummaryAsync(Guid? clientId, CancellationToken ct = default);
}
