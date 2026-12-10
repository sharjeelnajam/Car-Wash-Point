using System.Globalization;
using System.Text;
using CarWashApp.Models;

namespace CarWashApp.Services.Reports
{
    /// <summary>One shift, in the shop's (UK) time and in UTC (how sales are stored).</summary>
    public record Shift(DateTime Start, DateTime End, DateTime StartUtc, DateTime EndUtc);

    /// <summary>Works out the shift times and writes the text of a shift report.</summary>
    public static class ShiftReport
    {
        private static readonly CultureInfo Uk = new("en-GB");

        /// <summary>Shifts that finished in the 24 hours before <paramref name="nowUtc"/>, oldest first.</summary>
        /// <param name="startTimes">The times of day a shift starts, e.g. 00:00, 09:00, 17:00.</param>
        public static List<Shift> FinishedShifts(IEnumerable<TimeSpan> startTimes, DateTime nowUtc)
        {
            var times = startTimes.Distinct().OrderBy(t => t).ToList();
            var today = ShopClock.ToShop(nowUtc).Date;

            var boundaries = new List<DateTime>();
            for (var day = today.AddDays(-3); day <= today; day = day.AddDays(1))
                boundaries.AddRange(times.Select(t => day + t));

            return boundaries.Zip(boundaries.Skip(1),
                    (start, end) => new Shift(start, end, ShopClock.ToUtc(start), ShopClock.ToUtc(end)))
                .Where(s => s.EndUtc <= nowUtc && s.EndUtc > nowUtc.AddHours(-24))
                .ToList();
        }

        public const string DefaultSubject = "Dr. Wash shift report: {date}, {start} till {end} ({total})";

        /// <summary>Fills {date}, {start}, {end} and {total} into the subject from the settings.</summary>
        public static string Subject(string? template, Shift shift, IReadOnlyCollection<Transaction> sales) =>
            (string.IsNullOrWhiteSpace(template) ? DefaultSubject : template)
                .Replace("{date}", shift.Start.ToString("ddd d MMM", Uk))
                .Replace("{start}", Time(shift.Start))
                .Replace("{end}", Time(shift.End))
                .Replace("{total}", Money(sales.Sum(s => s.Amount)));

        public static string Body(Shift shift, IReadOnlyCollection<Transaction> sales)
        {
            decimal Sum(PaymentMethod method) => sales.Where(s => s.PaymentMethod == method).Sum(s => s.Amount);

            var text = new StringBuilder();
            text.AppendLine(shift.Start.ToString("dddd d MMMM yyyy", Uk));
            text.AppendLine($"{Time(shift.Start)} till {Time(shift.End)}");
            text.AppendLine();
            text.AppendLine($"Cash: {Money(Sum(PaymentMethod.Cash))}");
            text.AppendLine($"Card: {Money(Sum(PaymentMethod.Card))}");
            if (sales.Any(s => s.PaymentMethod == PaymentMethod.Split))
                text.AppendLine($"Part cash, part card: {Money(Sum(PaymentMethod.Split))}");
            text.AppendLine($"Total sales: {Money(sales.Sum(s => s.Amount))}");
            text.AppendLine();

            var services = sales
                .GroupBy(s => string.IsNullOrWhiteSpace(s.Service) ? "Service not recorded" : s.Service)
                .OrderByDescending(g => g.Count())
                .ThenBy(g => g.Key);
            foreach (var service in services)
                text.AppendLine($"{service.Key}: {service.Count()}");

            var free = sales.Count(s => s.Amount == 0);
            if (sales.Count > 0)
                text.AppendLine();
            text.AppendLine($"Total services: {sales.Count}");
            if (free > 0)
                text.AppendLine($"(includes free loyalty washes: {free})");

            return text.ToString();
        }

        private static string Money(decimal amount) => amount.ToString("C", Uk);

        // 09:00 -> "9am", 17:30 -> "5:30pm", 00:00 -> "12am"
        private static string Time(DateTime time) =>
            time.ToString(time.Minute == 0 ? "%h" : "h:mm", CultureInfo.InvariantCulture) + (time.Hour < 12 ? "am" : "pm");
    }
}
