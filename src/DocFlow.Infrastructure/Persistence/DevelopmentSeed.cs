using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using DocFlow.Application;
using DocFlow.Domain;

namespace DocFlow.Infrastructure.Persistence;

/// <summary>Fictional sample documents for local runs and screenshots. Not used by the tests.</summary>
public static class DevelopmentSeed
{
    public static async Task RunAsync(DocFlowDbContext db, IFileStore files, TimeProvider time)
    {
        if (await db.Documents.AnyAsync())
        {
            return;
        }

        var now = time.GetUtcNow();

        var invoice = await AddAsync("Invoice 2026-0412 – Northwind Supplies", DocumentCategory.Invoice, "invoice-2026-0412.pdf", "Alex Rivera", now.AddDays(-6));
        var contract = await AddAsync("Cleaning services contract", DocumentCategory.Contract, "cleaning-contract.pdf", "Alex Rivera", now.AddDays(-4));
        var order = await AddAsync("Purchase order PO-7781", DocumentCategory.PurchaseOrder, "po-7781.pdf", "Sam Okafor", now.AddDays(-3));
        var leave = await AddAsync("Leave request – 12 to 16 January", DocumentCategory.LeaveRequest, "leave-request.txt", "Jamie Chen", now.AddDays(-2));
        await AddAsync("Delivery note, warehouse B", DocumentCategory.Other, "delivery-note.pdf", "Sam Okafor", now.AddHours(-5));

        invoice.StartReview("Priya Nair", now.AddDays(-5));
        invoice.Approve("Priya Nair", "Amounts match the purchase order.", now.AddDays(-5).AddHours(2));

        contract.StartReview("Priya Nair", now.AddDays(-3));
        contract.Reject("Priya Nair", "Missing the termination clause. Please resubmit.", now.AddDays(-3).AddHours(4));

        order.StartReview("Priya Nair", now.AddDays(-1));

        await db.SaveChangesAsync();

        async Task<Document> AddAsync(string title, DocumentCategory category, string fileName, string by, DateTimeOffset at)
        {
            var bytes = fileName.EndsWith(".txt", StringComparison.Ordinal)
                ? Encoding.UTF8.GetBytes($"{title}\nSample text file. Fictional data.\n")
                : SamplePdf(title);
            var key = Guid.NewGuid().ToString("N");
            await files.SaveAsync(key, new MemoryStream(bytes), CancellationToken.None);

            var hash = Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
            var contentType = fileName.EndsWith(".txt", StringComparison.Ordinal) ? "text/plain" : "application/pdf";
            var document = new Document(title, category, fileName, contentType, bytes.Length, hash, key, by, at);
            db.Documents.Add(document);
            return document;
        }
    }

    /// <summary>A minimal one-page PDF with a line of text, so the sample downloads open in a viewer.</summary>
    private static byte[] SamplePdf(string title)
    {
        var safe = new string(title.Where(c => c < 127 && c != '(' && c != ')' && c != '\\').ToArray());
        var stream = $"BT /F1 18 Tf 72 720 Td ({safe}) Tj 0 -28 Td (Sample document - fictional data) Tj ET";
        var objects = new[]
        {
            "<< /Type /Catalog /Pages 2 0 R >>",
            "<< /Type /Pages /Kids [3 0 R] /Count 1 >>",
            "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 612 792] /Contents 4 0 R /Resources << /Font << /F1 5 0 R >> >> >>",
            $"<< /Length {stream.Length} >>\nstream\n{stream}\nendstream",
            "<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica >>"
        };

        var pdf = new StringBuilder("%PDF-1.4\n");
        var offsets = new List<int>();
        for (var i = 0; i < objects.Length; i++)
        {
            offsets.Add(pdf.Length);
            pdf.Append($"{i + 1} 0 obj\n{objects[i]}\nendobj\n");
        }

        var xref = pdf.Length;
        pdf.Append($"xref\n0 {objects.Length + 1}\n0000000000 65535 f \n");
        foreach (var offset in offsets)
        {
            pdf.Append($"{offset:D10} 00000 n \n");
        }

        pdf.Append($"trailer\n<< /Size {objects.Length + 1} /Root 1 0 R >>\nstartxref\n{xref}\n%%EOF\n");
        return Encoding.ASCII.GetBytes(pdf.ToString());
    }
}
