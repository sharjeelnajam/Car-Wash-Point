namespace CarWashApp.Services
{
    /// <summary>
    /// The shop's own clock (UK time, including summer time).
    /// The server can be in any country, so DateTime.Now must not be used for anything people read.
    /// Dates are stored in the database as UTC and converted with this class when shown.
    /// </summary>
    public static class ShopClock
    {
        private static TimeZoneInfo zone = TimeZoneInfo.FindSystemTimeZoneById("Europe/London");

        /// <summary>Optional "ShopTimeZone" setting; the default is UK time.</summary>
        public static void Configure(string? timeZoneId)
        {
            if (!string.IsNullOrWhiteSpace(timeZoneId))
                zone = TimeZoneInfo.FindSystemTimeZoneById(timeZoneId);
        }

        public static DateTime Now => ToShop(DateTime.UtcNow);

        public static DateTime Today => Now.Date;

        public static DateTime ToShop(DateTime utc) =>
            TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(utc, DateTimeKind.Utc), zone);

        public static DateTime ToUtc(DateTime shopTime)
        {
            var local = DateTime.SpecifyKind(shopTime, DateTimeKind.Unspecified);

            // The hour skipped when the clocks go forward does not exist; use the next one.
            if (zone.IsInvalidTime(local))
                local = local.AddHours(1);

            return TimeZoneInfo.ConvertTimeToUtc(local, zone);
        }
    }
}
