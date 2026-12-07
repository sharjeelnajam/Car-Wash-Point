using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Text;

namespace ScannerHelper
{
    /// <summary>Sends bytes straight to a Windows print queue ("RAW"), skipping any driver rendering.</summary>
    public static class RawPrinter
    {
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct DocInfo
        {
            [MarshalAs(UnmanagedType.LPWStr)] public string DocName;
            [MarshalAs(UnmanagedType.LPWStr)] public string? OutputFile;
            [MarshalAs(UnmanagedType.LPWStr)] public string DataType;
        }

        [DllImport("winspool.drv", EntryPoint = "OpenPrinterW", SetLastError = true, CharSet = CharSet.Unicode)]
        private static extern bool OpenPrinter(string name, out IntPtr handle, IntPtr defaults);

        [DllImport("winspool.drv", SetLastError = true)]
        private static extern bool ClosePrinter(IntPtr handle);

        [DllImport("winspool.drv", EntryPoint = "StartDocPrinterW", SetLastError = true, CharSet = CharSet.Unicode)]
        private static extern int StartDocPrinter(IntPtr handle, int level, ref DocInfo doc);

        [DllImport("winspool.drv", SetLastError = true)]
        private static extern bool EndDocPrinter(IntPtr handle);

        [DllImport("winspool.drv", SetLastError = true)]
        private static extern bool StartPagePrinter(IntPtr handle);

        [DllImport("winspool.drv", SetLastError = true)]
        private static extern bool EndPagePrinter(IntPtr handle);

        [DllImport("winspool.drv", SetLastError = true)]
        private static extern bool WritePrinter(IntPtr handle, byte[] data, int count, out int written);

        [DllImport("winspool.drv", EntryPoint = "GetDefaultPrinterW", SetLastError = true, CharSet = CharSet.Unicode)]
        private static extern bool GetDefaultPrinter(StringBuilder buffer, ref int size);

        public static string? DefaultPrinterName()
        {
            var size = 260;
            var sb = new StringBuilder(size);
            return GetDefaultPrinter(sb, ref size) ? sb.ToString() : null;
        }

        /// <summary>Prints the bytes. Throws with a readable message if the printer cannot be used.</summary>
        public static void Print(string printerName, byte[] data)
        {
            if (!OpenPrinter(printerName, out var handle, IntPtr.Zero))
                throw new InvalidOperationException(
                    $"Cannot open the printer '{printerName}': {new Win32Exception(Marshal.GetLastWin32Error()).Message}");

            try
            {
                var doc = new DocInfo { DocName = "DrWash receipt", OutputFile = null, DataType = "RAW" };
                if (StartDocPrinter(handle, 1, ref doc) == 0)
                    throw new InvalidOperationException($"The printer refused the job: {new Win32Exception(Marshal.GetLastWin32Error()).Message}");

                try
                {
                    StartPagePrinter(handle);
                    if (!WritePrinter(handle, data, data.Length, out var written) || written != data.Length)
                        throw new InvalidOperationException($"Could not send all data to the printer: {new Win32Exception(Marshal.GetLastWin32Error()).Message}");
                    EndPagePrinter(handle);
                }
                finally
                {
                    EndDocPrinter(handle);
                }
            }
            finally
            {
                ClosePrinter(handle);
            }
        }
    }
}
