using System.Drawing;
using System.Drawing.Drawing2D;
using System.Text;

namespace ScannerHelper
{
    /// <summary>One line of the receipt. Kind is: rule, centre, left, pair (left + right) or blank.</summary>
    public record ReceiptLine(string? Kind, string? Text, string? Right, bool Bold);

    public record ReceiptPayload(List<ReceiptLine>? Lines);

    /// <summary>
    /// Draws a receipt on a thermal receipt printer as plain ESC/POS bytes: an optional logo, then the lines
    /// (rules, centred text, left/right pairs) in the order the website describes them, then a paper cut.
    /// </summary>
    public static class ReceiptFormatter
    {
        public static byte[] Build(ReceiptPayload payload, int columns, byte[]? logo, int feedLines = 1)
        {
            var bytes = new List<byte>();
            var heavy = new string('=', columns);

            void Raw(params byte[] b) => bytes.AddRange(b);
            void Text(string s) => bytes.AddRange(Encode(s));
            void Line(string s = "") { Text(s); Raw(0x0A); }
            void Align(byte mode) => Raw(0x1B, 0x61, mode);     // 0 left, 1 centre
            void Bold(bool on) => Raw(0x1B, 0x45, (byte)(on ? 1 : 0));

            // Left text and right text on one line; long left text wraps (between words) and the right text
            // stays on the first line.
            void Pair(string left, string right)
            {
                right = right.Trim();
                left = left.Trim();
                var room = columns - right.Length - 1;
                if (room < 8) room = columns - 1;
                var first = true;
                while (left.Length > 0 || first)
                {
                    var limit = first ? room : columns - 2;
                    var take = Math.Min(left.Length, limit);
                    if (take < left.Length)
                    {
                        var space = left[..take].LastIndexOf(' ');
                        if (space > 0) take = space;
                    }
                    var part = left[..take].TrimEnd();
                    left = left[take..].TrimStart();
                    if (first)
                    {
                        Line(part + new string(' ', Math.Max(1, columns - part.Length - right.Length)) + right);
                        first = false;
                    }
                    else
                    {
                        Line("  " + part);
                    }
                }
            }

            // Plain text that is longer than the paper wraps between words.
            void Wrapped(string text, bool centre)
            {
                text = centre ? text.Trim() : text.TrimEnd();
                do
                {
                    var take = Math.Min(text.Length, columns);
                    if (take < text.Length)
                    {
                        var space = text[..take].LastIndexOf(' ');
                        if (space > 0) take = space;
                    }
                    var part = text[..take].TrimEnd();
                    text = text[take..].TrimStart();
                    Line(centre ? new string(' ', Math.Max(0, (columns - part.Length) / 2)) + part : part);
                } while (text.Length > 0);
            }

            Raw(0x1B, 0x40);          // reset printer
            Raw(0x1B, 0x74, 0x00);    // code page 437 (has the pound sign)

            if (logo != null)
            {
                Align(1);
                Raw(logo);
                Raw(0x0A);
                Align(0);
                Line();
            }

            foreach (var line in payload.Lines ?? new List<ReceiptLine>())
            {
                Bold(line.Bold);
                switch (line.Kind)
                {
                    case "rule": Line(heavy); break;
                    case "blank": Line(); break;
                    case "centre": Wrapped(line.Text ?? "", centre: true); break;
                    case "pair": Pair(line.Text ?? "", line.Right ?? ""); break;
                    default: Wrapped(line.Text ?? "", centre: false); break;
                }
                Bold(false);
            }

            // A little paper after the last line. (Printers with a cutter also feed to the cutter by themselves.)
            if (feedLines > 0) Raw(0x1B, 0x64, (byte)Math.Min(feedLines, 10));
            Raw(0x1D, 0x56, 0x42, 0x00);    // partial cut (ignored by printers without a cutter)
            return bytes.ToArray();
        }

        // ASCII as it is, the pound sign as code page 437 byte 0x9C, anything else as "?".
        private static byte[] Encode(string s)
        {
            var result = new List<byte>(s.Length);
            foreach (var ch in s)
            {
                if (ch == '£') result.Add(0x9C);
                else if (ch >= 32 && ch < 127) result.Add((byte)ch);
                else result.Add((byte)'?');
            }
            return result.ToArray();
        }


        // Cuts away the plain white (or see-through) border around a logo so the picture fills the width.
        private static Bitmap TrimWhiteBorder(Bitmap bmp)
        {
            int minX = bmp.Width, minY = bmp.Height, maxX = -1, maxY = -1;
            for (var y = 0; y < bmp.Height; y++)
                for (var x = 0; x < bmp.Width; x++)
                {
                    var c = bmp.GetPixel(x, y);
                    var visible = c.A > 20 && (c.R < 235 || c.G < 235 || c.B < 235);
                    if (!visible) continue;
                    if (x < minX) minX = x;
                    if (x > maxX) maxX = x;
                    if (y < minY) minY = y;
                    if (y > maxY) maxY = y;
                }

            if (maxX < minX || maxY < minY) return new Bitmap(bmp);
            var rect = new Rectangle(minX, minY, maxX - minX + 1, maxY - minY + 1);
            return bmp.Clone(rect, bmp.PixelFormat);
        }
        /// <summary>
        /// Turns a logo picture into an ESC/POS raster image (black dots, light areas shown as a dot pattern).
        /// Returns null if the file is missing, so printing carries on without a logo.
        /// </summary>
        public static byte[]? LogoRaster(string path, int dots)
        {
            try
            {
                if (!File.Exists(path)) return null;

                using var original = new Bitmap(path);
                using var source = TrimWhiteBorder(original);
                var width = Math.Max(8, dots - dots % 8);
                var height = Math.Max(1, (int)Math.Round(source.Height * (double)width / source.Width));

                using var scaled = new Bitmap(width, height);
                using (var g = Graphics.FromImage(scaled))
                {
                    g.Clear(Color.White);
                    g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    g.DrawImage(source, 0, 0, width, height);
                }

                // Brightness 0 (black) to 255 (white), then Floyd-Steinberg dithering to black/white dots.
                var gray = new float[width * height];
                for (var y = 0; y < height; y++)
                    for (var x = 0; x < width; x++)
                    {
                        var c = scaled.GetPixel(x, y);
                        gray[y * width + x] = 0.299f * c.R + 0.587f * c.G + 0.114f * c.B;
                    }

                var black = new bool[width * height];
                for (var y = 0; y < height; y++)
                    for (var x = 0; x < width; x++)
                    {
                        var i = y * width + x;
                        var old = gray[i];
                        var isWhite = old >= 128;
                        black[i] = !isWhite;
                        var error = old - (isWhite ? 255f : 0f);
                        if (x + 1 < width) gray[i + 1] += error * 7 / 16;
                        if (y + 1 < height)
                        {
                            if (x > 0) gray[i + width - 1] += error * 3 / 16;
                            gray[i + width] += error * 5 / 16;
                            if (x + 1 < width) gray[i + width + 1] += error * 1 / 16;
                        }
                    }

                var rowBytes = width / 8;
                var data = new List<byte> { 0x1D, 0x76, 0x30, 0x00, (byte)(rowBytes & 0xFF), (byte)(rowBytes >> 8), (byte)(height & 0xFF), (byte)(height >> 8) };
                for (var y = 0; y < height; y++)
                    for (var xb = 0; xb < rowBytes; xb++)
                    {
                        byte b = 0;
                        for (var bit = 0; bit < 8; bit++)
                            if (black[y * width + xb * 8 + bit]) b |= (byte)(0x80 >> bit);
                        data.Add(b);
                    }
                return data.ToArray();
            }
            catch
            {
                return null;
            }
        }
    }
}

