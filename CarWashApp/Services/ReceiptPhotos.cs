using CarWashApp.Models;

namespace CarWashApp.Services
{
    /// <summary>The scanned receipt picture belonging to a sale.</summary>
    public record ReceiptPhoto(string FileName, bool MatchedByTime)
    {
        public string Url => "/invoices/" + Uri.EscapeDataString(FileName);
    }

    public static class ReceiptPhotos
    {
        // A card sale is saved straight after its receipt is scanned.
        private static readonly TimeSpan ScannedAtMostBefore = TimeSpan.FromSeconds(30);
        private static readonly TimeSpan ClockSlack = TimeSpan.FromSeconds(2);

        /// <summary>
        /// New sales remember their picture's name. Sales made before that are matched by time:
        /// the picture saved just before the sale. Only card and split payments are scanned.
        /// </summary>
        public static ReceiptPhoto? Find(string folder, string? savedName, DateTime saleUtc, PaymentMethod method)
        {
            if (string.IsNullOrWhiteSpace(folder) || !Directory.Exists(folder))
                return null;

            if (!string.IsNullOrWhiteSpace(savedName))
            {
                var name = Path.GetFileName(savedName);
                return File.Exists(Path.Combine(folder, name)) ? new ReceiptPhoto(name, false) : null;
            }

            if (method != PaymentMethod.Card && method != PaymentMethod.Split)
                return null;

            var sale = DateTime.SpecifyKind(saleUtc, DateTimeKind.Utc);
            var match = new DirectoryInfo(folder)
                .EnumerateFiles("INV-*.png")
                .Where(f => f.LastWriteTimeUtc >= sale - ScannedAtMostBefore && f.LastWriteTimeUtc <= sale + ClockSlack)
                .OrderByDescending(f => f.LastWriteTimeUtc)
                .FirstOrDefault();

            return match == null ? null : new ReceiptPhoto(match.Name, true);
        }
    }
}
