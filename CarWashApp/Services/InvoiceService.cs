using System.Globalization;
using QuestPDF.Fluent;
using QuestPDF.Infrastructure;

namespace CarWashApp.Services
{
    /// <summary>One line of the receipt. Kind is: rule, centre, left, pair (left + right) or blank.</summary>
    public record ReceiptLine(string Kind, string Text = "", string Right = "", bool Bold = false);

    public record ReceiptPayload(List<ReceiptLine> Lines);

    /// <summary>The receipt as plain text plus the numbers of the lines that are printed in bold.</summary>
    public record PlainReceipt(string Text, List<int> BoldLines);

    /// <summary>
    /// The customer receipt, laid out like a card-terminal slip: "=" rules, centred headings, amounts written as
    /// "8.00 GBP", short centred notes and a THANK YOU footer. The layout is described once (BuildLines) and drawn
    /// both on the receipt printer (by the helper on the shop PC) and in the PDF.
    /// Optional appsettings:
    ///   "Receipt": { "WidthMm": 80, "Columns": 48, "Name": "DR. WASH", "AddressLine1": "GLASGOW",
    ///                "Country": "UNITED KINGDOM", "AddressLine2": "G42 7BH 142 CATHCART ROAD", "Footer": "THANK YOU!" }
    /// </summary>
    public class InvoiceService(IConfiguration configuration)
    {
        private const string FontFamily = "Courier New";
        private const float Margin = 8;

        public Task<byte[]> GenerateInvoice(InvoiceDto invoiceDto)
        {
            QuestPDF.Settings.License = LicenseType.Community;
            return Task.FromResult(CreateDocument(invoiceDto).GeneratePdf());
        }

        /// <summary>The receipt contents for the helper on the shop PC to print directly on the receipt printer.</summary>
        public ReceiptPayload BuildReceiptData(InvoiceDto invoice) => new(BuildLines(invoice));

        private static string Up(string? s) => (s ?? "").Trim().ToUpperInvariant();

        private static string Money(decimal amount) =>
            amount.ToString("0.00", CultureInfo.InvariantCulture) + " GBP";

        /// <summary>The receipt, line by line, in the order and spacing of the card-terminal slip.</summary>
        public List<ReceiptLine> BuildLines(InvoiceDto invoice)
        {
            var name = configuration["Receipt:Name"] ?? "DR. WASH";
            var address1 = configuration["Receipt:AddressLine1"] ?? "GLASGOW";
            var country = configuration["Receipt:Country"] ?? "UNITED KINGDOM";
            var address2 = configuration["Receipt:AddressLine2"] ?? "G42 7BH 142 CATHCART ROAD";
            var footer = configuration["Receipt:Footer"] ?? "THANK YOU!";
            var when = invoice.InvoiceDate == default ? ShopClock.Now : invoice.InvoiceDate;

            var lines = new List<ReceiptLine>
            {
                new("rule"),
                new("centre", Up(name), Bold: true),
                new("rule"),
                new("pair", Up(address1), Up(country)),
                new("left", Up(address2)),
                new("left", $"INVOICE: {Up(invoice.InvoiceNumber)}"),
                new("pair", $"DATE: {when:dd/MM/yy}", $"TIME: {when:HH:mm:ss}"),
                new("blank")
            };

            if (!string.IsNullOrWhiteSpace(invoice.VehicleType))
                lines.Add(new("centre", Up(invoice.VehicleType), Bold: true));
            if (!string.IsNullOrWhiteSpace(invoice.LicensePlate))
                lines.Add(new("left", $"PLATE: {Up(invoice.LicensePlate)}"));
            lines.Add(new("blank"));

            lines.Add(new("centre", "SERVICE", Bold: true));
            foreach (var item in invoice.ServiceItems)
            {
                if (item.TotalPrice == 0m)
                    lines.Add(new("left", "  " + Up(item.Description)));          // included extras: no price
                else
                    lines.Add(new("pair", Up(item.Description), Money(item.TotalPrice)));
            }
            lines.Add(new("blank"));

            lines.Add(new("centre", "PAYMENT", Bold: true));
            lines.Add(new("pair", "TOTAL", Money(invoice.TotalAmount), Bold: true));
            lines.Add(new("left", $"PAID BY: {Up(invoice.PaymentMethod)}"));
            lines.Add(new("blank"));

            lines.Add(new("centre", "RETAIN RECEIPT", Bold: true));
            lines.Add(new("blank"));
            lines.Add(new("centre", "CUSTOMER COPY", Bold: true));
            lines.Add(new("rule"));
            lines.Add(new("centre", Up(footer), Bold: true));
            lines.Add(new("rule"));
            return lines;
        }

        /// <summary>
        /// The receipt as plain monospaced text, "columns" characters wide, for the browser print window.
        /// Same lines and spacing as the printer slip.
        /// </summary>
        public PlainReceipt RenderPlainText(InvoiceDto invoice, int columns)
        {
            var sb = new System.Text.StringBuilder();
            var boldLines = new List<int>();
            var count = 0;
            var currentBold = false;

            // Every text line goes through here so we know which output lines are bold.
            void Add(string text)
            {
                sb.AppendLine(text);
                if (currentBold) boldLines.Add(count);
                count++;
            }

            // Cuts text into pieces of at most "width" characters, breaking between words where possible.
            static List<string> Wrap(string text, int width)
            {
                var parts = new List<string>();
                text = text.TrimEnd();
                do
                {
                    var take = Math.Min(text.Length, width);
                    if (take < text.Length)
                    {
                        var space = text[..take].LastIndexOf(' ');
                        if (space > 0) take = space;
                    }
                    parts.Add(text[..take].TrimEnd());
                    text = text[take..].TrimStart();
                } while (text.Length > 0);
                return parts;
            }

            foreach (var line in BuildLines(invoice))
            {
                currentBold = line.Bold;
                switch (line.Kind)
                {
                    case "rule":
                        Add(new string('=', columns));
                        break;
                    case "blank":
                        Add("");
                        break;
                    case "centre":
                        foreach (var part in Wrap(line.Text.Trim(), columns))
                            Add(new string(' ', Math.Max(0, (columns - part.Length) / 2)) + part);
                        break;
                    case "pair":
                    {
                        var right = line.Right.Trim();
                        var room = columns - right.Length - 1;
                        if (room < 8) room = columns - 1;
                        var parts = Wrap(line.Text.Trim(), room);
                        Add(parts[0] + new string(' ', Math.Max(1, columns - parts[0].Length - right.Length)) + right);
                        foreach (var more in parts.Skip(1))
                            Add("  " + more);
                        break;
                    }
                    default:
                        foreach (var part in Wrap(line.Text, columns))
                            Add(part);
                        break;
                }
            }

            return new PlainReceipt(sb.ToString(), boldLines);
        }

        public IDocument CreateDocument(InvoiceDto invoice)
        {
            var widthMm = configuration.GetValue("Receipt:WidthMm", 80);
            var columns = configuration.GetValue("Receipt:Columns", 48);
            var widthPt = widthMm * 72f / 25.4f;

            // Pick the font size so exactly "columns" characters fit across the page (Courier is 0.6 of its size wide).
            // (A little smaller than the exact fit so a full line of "=" never wraps.)
            var fontSize = (widthPt - 2 * Margin) / (columns * 0.6f) * 0.97f;
            var lineHeight = fontSize * 1.25f;
            var lines = BuildLines(invoice);

            return Document.Create(container =>
            {
                container.Page(page =>
                {
                    page.ContinuousSize(widthPt);
                    page.Margin(Margin);
                    page.DefaultTextStyle(x => x.FontFamily(FontFamily).FontSize(fontSize));

                    page.Content().Column(col =>
                    {
                        foreach (var line in lines)
                        {
                            var bold = line.Bold;
                            switch (line.Kind)
                            {
                                case "rule":
                                    col.Item().Text(new string('=', columns));
                                    break;
                                case "centre":
                                    col.Item().AlignCenter().Text(t => { var s = t.Span(line.Text); if (bold) s.Bold(); });
                                    break;
                                case "pair":
                                    col.Item().Row(row =>
                                    {
                                        row.RelativeItem().Text(t => { var s = t.Span(line.Text); if (bold) s.Bold(); });
                                        row.AutoItem().PaddingLeft(fontSize * 0.6f).Text(t => { var s = t.Span(line.Right); if (bold) s.Bold(); });
                                    });
                                    break;
                                case "blank":
                                    col.Item().Height(lineHeight);
                                    break;
                                default:
                                    col.Item().Text(t => { var s = t.Span(line.Text); if (bold) s.Bold(); });
                                    break;
                            }
                        }
                    });
                });
            });
        }
    }

    public class InvoiceDto
    {
        public string CustomerName { get; set; } = "";
        public string CustomerEmail { get; set; } = "";
        public string CustomerPhone { get; set; } = "";
        public string VehicleType { get; set; } = "";
        public string LicensePlate { get; set; } = "";
        public string InvoiceNumber { get; set; } = "";
        public DateTime InvoiceDate { get; set; }
        public List<ServiceItem> ServiceItems { get; set; } = new List<ServiceItem>();
        public decimal Subtotal { get; set; }
        public decimal TaxRate { get; set; } = 0.20m; // 20% VAT
        public decimal TaxAmount { get; set; }
        public decimal TotalAmount { get; set; }
        public string PaymentMethod { get; set; } = "";
        public string Notes { get; set; } = "";
    }

    public class ServiceItem
    {
        public string Description { get; set; } = "";
        public int Quantity { get; set; }
        public decimal UnitPrice { get; set; }
        public decimal TotalPrice { get; set; }
    }
}
