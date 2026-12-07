using System.Drawing.Printing;

namespace ScannerHelper
{
    /// <summary>
    /// Works out how many characters fit across the receipt roll, so nobody has to set it by hand.
    /// A fixed number in settings ("Print:Columns": 48) always wins; "auto" (the default) reads the paper width
    /// from the Windows printer. If the printer reports a normal sheet size instead of a roll, the default is used.
    /// </summary>
    public static class PrinterLayout
    {
        public record Result(int Columns, double? PaperMm, string Source);

        public static Result Detect(string? printerName, IConfiguration config)
        {
            // A fixed value in settings wins.
            if (int.TryParse(config["Print:Columns"], out var fixedColumns) && fixedColumns > 0)
                return new Result(fixedColumns, null, "set in settings");

            double? paperMm = null;
            try
            {
                var settings = new PrinterSettings { PrinterName = printerName };
                if (settings.IsValid)
                    paperMm = settings.DefaultPageSettings.PaperSize.Width * 25.4 / 100;   // width is in 1/100 inch
            }
            catch
            {
                // Printer details are not available: fall back to the default below.
            }

            // Only believe it if it looks like a receipt roll (40 to 120 mm), not a Letter or A4 sheet.
            if (paperMm is >= 40 and <= 120)
            {
                var columns = paperMm >= 100 ? 64 : paperMm >= 70 ? 48 : paperMm >= 50 ? 32 : 24;
                return new Result(columns, paperMm, "read from the printer");
            }

            return new Result(config.GetValue("Print:DefaultColumns", 48), paperMm, "default (the printer does not report a roll width)");
        }

        /// <summary>The logo is a quarter of the line width in dots; a fixed number in settings wins.</summary>
        public static int LogoDots(int columns, IConfiguration config) =>
            int.TryParse(config["Print:LogoDots"], out var dots) && dots > 0 ? dots : columns * 4;
    }
}
