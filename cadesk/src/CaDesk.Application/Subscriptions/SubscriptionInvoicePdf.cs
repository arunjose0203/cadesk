using System.Globalization;
using System.Text;
using CaDesk.Application.Billing;
using CaDesk.Domain.Subscriptions;

namespace CaDesk.Application.Subscriptions;

/// <summary>
/// Generates an official Rule 46 GST Tax Invoice PDF (A4, SAC 998311) for CaDesk's own platform subscription fees
/// using pure WinAnsi Type-1 Helvetica PDF synthesis with no external library dependencies.
/// </summary>
public static class SubscriptionInvoicePdf
{
    public static string FileName(string invoiceNumber)
    {
        var safe = new string(invoiceNumber.Select(c => char.IsLetterOrDigit(c) ? c : '-').ToArray()).Trim('-');
        return $"CaDesk-Tax-Invoice-{safe}.pdf";
    }

    /// <summary>Only a paid invoice from a supplier with real details is a tax invoice; anything else is a pro-forma.</summary>
    public static bool IsTaxInvoice(SubscriptionInvoice invoice, SubscriptionBillingOptions supplier) =>
        invoice.PaymentStatus == "Paid" && supplier.HasSupplierDetails;

    public static string FileName(SubscriptionInvoice invoice, SubscriptionBillingOptions supplier) =>
        IsTaxInvoice(invoice, supplier) ? FileName(invoice.InvoiceNumber)
            : FileName(invoice.InvoiceNumber).Replace("Tax-Invoice", "Pro-forma", StringComparison.Ordinal);

    public static byte[] Render(SubscriptionInvoice invoice, string firmName, SubscriptionBillingOptions supplier)
    {
        var supplierStateCode = string.IsNullOrWhiteSpace(invoice.SupplierStateCode)
            ? GstInvoiceEngine.ExtractStateCode(supplier.SupplierGstin, "32")
            : invoice.SupplierStateCode;
        var recipientStateCode = string.IsNullOrWhiteSpace(invoice.RecipientStateCode)
            ? GstInvoiceEngine.ExtractStateCode(invoice.FirmGstin, supplierStateCode)
            : invoice.RecipientStateCode;
        var supplierStateName = GstInvoiceEngine.GetStateName(supplierStateCode);
        var recipientStateName = GstInvoiceEngine.GetStateName(recipientStateCode);
        var planDef = SubscriptionEngine.GetPlan(invoice.PlanTier);

        var isTax = IsTaxInvoice(invoice, supplier);
        var ops = new StringBuilder();
        void Line(float x1, float y1, float x2, float y2, float width = 0.6f) =>
            ops.Append(CultureInfo.InvariantCulture, $"{width:0.##} w {x1:0.##} {y1:0.##} m {x2:0.##} {y2:0.##} l S\n");

        void Rect(float x, float y, float w, float h, string fillRgb)
        {
            ops.Append(CultureInfo.InvariantCulture, $"q {fillRgb} rg {x:0.##} {y:0.##} {w:0.##} {h:0.##} re f Q\n");
        }

        void Text(string font, int size, float x, float y, string text, string rgb = "0.08 0.11 0.18")
        {
            ops.Append(CultureInfo.InvariantCulture, $"BT /{font} {size} Tf {rgb} rg {x:0.##} {y:0.##} Td ({EscapePdf(text)}) Tj ET\n");
        }

        // Page dimensions: A4 (595 x 842 pt)
        Rect(40, 735, 515, 62, "0.06 0.13 0.28");
        Text("F2", 18, 56, 772, isTax ? "TAX INVOICE" : "PRO-FORMA INVOICE", "1 1 1");
        Text("F1", 10, 56, 754, isTax ? "Issued under Section 31 of CGST Act, 2017 & Rule 46 of CGST Rules, 2017" : "Not a tax invoice. Input tax credit cannot be claimed on it.", "0.80 0.88 1.00");
        Text("F2", 11, 410, 772, invoice.InvoiceNumber, "1 1 1");
        Text("F1", 9, 410, 754, $"Status: {invoice.PaymentStatus.ToUpperInvariant()}", "0.70 0.96 0.80");

        // Supplier vs Recipient blocks
        Text("F2", 9, 40, 712, "SUPPLIER (CADESK)", "0.35 0.42 0.54");
        Text("F2", 11, 40, 696, string.IsNullOrWhiteSpace(supplier.SupplierName) ? "CaDesk" : supplier.SupplierName);
        Text("F1", 9, 40, 682, $"GSTIN: {(string.IsNullOrWhiteSpace(supplier.SupplierGstin) ? "not set" : supplier.SupplierGstin)}");
        Text("F1", 9, 40, 668, $"State: {supplierStateName} ({supplierStateCode})");
        Text("F1", 9, 40, 654, TrimText(supplier.SupplierAddress, 55));

        Text("F2", 9, 315, 712, "BILLED TO (CUSTOMER FIRM)", "0.35 0.42 0.54");
        Text("F2", 11, 315, 696, TrimText(firmName, 44));
        Text("F1", 9, 315, 682, $"Firm GSTIN: {(string.IsNullOrWhiteSpace(invoice.FirmGstin) ? "Unregistered" : invoice.FirmGstin)}");
        Text("F1", 9, 315, 668, $"Place of Supply: {recipientStateName} ({recipientStateCode})");
        Text("F1", 9, 315, 654, $"Supply Type: {(invoice.IsInterState ? "Inter-State (IGST)" : "Intra-State (CGST + SGST)")}");

        Line(40, 638, 555, 638);

        // Invoice metadata strip
        Text("F1", 9, 40, 620, $"Invoice Date: {invoice.InvoiceDate:dd MMM yyyy}");
        Text("F1", 9, 200, 620, $"SAC Code: {invoice.SacCode} (SaaS)");
        Text("F1", 9, 360, 620, $"Method: {invoice.PaymentMethod}");
        if (!string.IsNullOrWhiteSpace(invoice.TransactionReference))
            Text("F1", 9, 40, 604, $"Reference: {invoice.TransactionReference}");
        if (!string.IsNullOrWhiteSpace(invoice.RazorpayPaymentId))
            Text("F1", 9, 260, 604, $"Gateway Payment ID: {invoice.RazorpayPaymentId}");

        // Line items header
        Rect(40, 560, 515, 22, "0.94 0.96 0.99");
        Line(40, 582, 555, 582);
        Line(40, 560, 555, 560);
        Text("F2", 9, 46, 567, "Description");
        Text("F2", 9, 290, 567, "SAC");
        Text("F2", 9, 350, 567, "Taxable (INR)");
        Text("F2", 9, 435, 567, "Tax");
        Text("F2", 9, 495, 567, "Total (INR)");

        var desc = $"CaDesk {planDef.DisplayName} - {invoice.BillingInterval} Plan";
        var taxTotal = invoice.CgstAmount + invoice.SgstAmount + invoice.IgstAmount;
        Text("F1", 9, 46, 540, TrimText(desc, 48));
        Text("F1", 9, 290, 540, invoice.SacCode);
        Text("F1", 9, 350, 540, FormatAmt(invoice.BaseAmount));
        Text("F1", 9, 435, 540, FormatAmt(taxTotal));
        Text("F1", 9, 495, 540, FormatAmt(invoice.TotalAmount));
        Line(40, 526, 555, 526, 0.4f);

        // Tax breakdown summary box
        var y = 496;
        Text("F1", 9, 340, y, "Taxable Value:");
        Text("F1", 9, 475, y, $"INR {FormatAmt(invoice.BaseAmount)}");
        y -= 16;

        if (invoice.IsInterState)
        {
            Text("F1", 9, 340, y, "IGST @ 18%:");
            Text("F1", 9, 475, y, $"INR {FormatAmt(invoice.IgstAmount)}");
            y -= 16;
        }
        else
        {
            Text("F1", 9, 340, y, "CGST @ 9%:");
            Text("F1", 9, 475, y, $"INR {FormatAmt(invoice.CgstAmount)}");
            y -= 16;
            Text("F1", 9, 340, y, "SGST @ 9%:");
            Text("F1", 9, 475, y, $"INR {FormatAmt(invoice.SgstAmount)}");
            y -= 16;
        }

        Line(340, y + 6, 555, y + 6, 0.8f);
        Text("F2", 11, 340, y - 10, "Invoice Total:");
        Text("F2", 11, 465, y - 10, $"INR {FormatAmt(invoice.TotalAmount)}");

        y -= 42;
        Text("F1", 9, 40, y, $"Reverse Charge Applicable: No   |   Currency: {invoice.Currency}");
        if (invoice.PaidAt is { } paidAt)
            Text("F1", 9, 40, y - 16, $"Settled At: {paidAt:dd MMM yyyy HH:mm} UTC");

        Text("F1", 8, 40, 52, $"This is a computer-generated {(isTax ? "GST tax" : "pro-forma")} invoice for CaDesk software subscription services.", "0.45 0.50 0.60");

        return AssembleSinglePagePdf(ops.ToString());
    }

    private static string FormatAmt(decimal value) => value.ToString("0.00", CultureInfo.InvariantCulture);

    private static string TrimText(string? value, int max)
    {
        var s = (value ?? "").Trim();
        return s.Length <= max ? s : s[..(max - 3)] + "...";
    }

    private static string EscapePdf(string value)
    {
        var sb = new StringBuilder(value.Length + 8);
        foreach (var ch in value)
        {
            if (ch is '\\' or '(' or ')') sb.Append('\\').Append(ch);
            else if (ch >= 32 && ch <= 126) sb.Append(ch);
            else sb.Append(' ');
        }
        return sb.ToString();
    }

    private static byte[] AssembleSinglePagePdf(string streamText)
    {
        var streamBytes = Encoding.ASCII.GetBytes(streamText);
        var objects = new List<byte[]>
        {
            Encoding.ASCII.GetBytes("1 0 obj\n<< /Type /Catalog /Pages 2 0 R >>\nendobj\n"),
            Encoding.ASCII.GetBytes("2 0 obj\n<< /Type /Pages /Kids [3 0 R] /Count 1 >>\nendobj\n"),
            Encoding.ASCII.GetBytes("3 0 obj\n<< /Type /Page /Parent 2 0 R /MediaBox [0 0 595 842] /Resources << /Font << /F1 4 0 R /F2 5 0 R >> >> /Contents 6 0 R >>\nendobj\n"),
            Encoding.ASCII.GetBytes("4 0 obj\n<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica >>\nendobj\n"),
            Encoding.ASCII.GetBytes("5 0 obj\n<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica-Bold >>\nendobj\n"),
            Combine(
                Encoding.ASCII.GetBytes($"6 0 obj\n<< /Length {streamBytes.Length} >>\nstream\n"),
                streamBytes,
                Encoding.ASCII.GetBytes("endstream\nendobj\n"))
        };

        using var ms = new MemoryStream();
        var header = Encoding.ASCII.GetBytes("%PDF-1.4\n");
        ms.Write(header);

        var offsets = new List<long> { 0 };
        foreach (var obj in objects)
        {
            offsets.Add(ms.Position);
            ms.Write(obj);
        }

        var xrefStart = ms.Position;
        var xref = new StringBuilder();
        xref.Append(CultureInfo.InvariantCulture, $"xref\n0 {offsets.Count}\n");
        xref.Append("0000000000 65535 f \n");
        for (var i = 1; i < offsets.Count; i++)
            xref.Append(CultureInfo.InvariantCulture, $"{offsets[i]:D10} 00000 n \n");
        xref.Append(CultureInfo.InvariantCulture, $"trailer\n<< /Size {offsets.Count} /Root 1 0 R >>\nstartxref\n{xrefStart}\n%%EOF\n");
        ms.Write(Encoding.ASCII.GetBytes(xref.ToString()));
        return ms.ToArray();
    }

    private static byte[] Combine(byte[] a, byte[] b, byte[] c)
    {
        var result = new byte[a.Length + b.Length + c.Length];
        Buffer.BlockCopy(a, 0, result, 0, a.Length);
        Buffer.BlockCopy(b, 0, result, a.Length, b.Length);
        Buffer.BlockCopy(c, 0, result, a.Length + b.Length, c.Length);
        return result;
    }
}
