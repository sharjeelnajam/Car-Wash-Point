using System.Globalization;
using CarWashApp.Models;
using MailKit.Net.Smtp;
using MailKit.Security;
using Microsoft.EntityFrameworkCore;
using MimeKit;

namespace CarWashApp.Services.Reports
{
    /// <summary>The "ShiftReport" section of appsettings.json.</summary>
    public class ShiftReportSettings
    {
        public bool Enabled { get; set; }
        public string To { get; set; } = "";              // one or more addresses, separated by commas
        public string From { get; set; } = "";            // defaults to Username
        public string Subject { get; set; } = "";         // may use {date} {start} {end} {total}
        public string Host { get; set; } = "";            // outgoing mail (SMTP) server
        public int Port { get; set; } = 465;
        public string Username { get; set; } = "";
        public string Password { get; set; } = "";
        public bool UseEncryption { get; set; } = true;   // only turn off for a test server on this machine
        public string ShiftStarts { get; set; } = "00:00,09:00,17:00";
    }

    /// <summary>
    /// Emails a report a few moments after each shift ends. It looks once a minute, and a shift that was
    /// missed (server restarted, mail server down) is sent as soon as possible, up to 24 hours later.
    /// </summary>
    public class ShiftReportEmailService(
        IServiceScopeFactory scopes,
        IConfiguration config,
        IHostEnvironment environment,
        ILogger<ShiftReportEmailService> logger) : BackgroundService
    {
        private static readonly TimeSpan CheckEvery = TimeSpan.FromMinutes(1);
        private static readonly TimeSpan RetryAfterFailure = TimeSpan.FromMinutes(5);
        private string? lastProblem;

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            try
            {
                await Task.Delay(TimeSpan.FromSeconds(10), stoppingToken);

                while (!stoppingToken.IsCancellationRequested)
                {
                    var wait = CheckEvery;
                    try
                    {
                        await SendDueReportsAsync(stoppingToken);
                    }
                    catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
                    {
                        // A mail problem must never stop the website.
                        Report($"Could not send the shift report: {ex.Message}", ex);
                        wait = RetryAfterFailure;
                    }

                    await Task.Delay(wait, stoppingToken);
                }
            }
            catch (OperationCanceledException)
            {
                // The website is shutting down.
            }
        }

        private async Task SendDueReportsAsync(CancellationToken token)
        {
            // Read every time, so a change to the settings file works without restarting.
            var settings = config.GetSection("ShiftReport").Get<ShiftReportSettings>();
            if (settings == null)
            {
                if (File.Exists(Path.Combine(environment.ContentRootPath, "appsettings.Email.json")))
                    ReportOnce("appsettings.Email.json was found but has no readable \"ShiftReport\" section. Check the file for typing mistakes.");
                return;
            }

            if (!settings.Enabled)
                return;

            if (string.IsNullOrWhiteSpace(settings.Host) || string.IsNullOrWhiteSpace(settings.To))
            {
                ReportOnce("Shift report email is enabled but \"Host\" or \"To\" is empty.");
                return;
            }

            var startTimes = settings.ShiftStarts
                .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Select(t => TimeSpan.ParseExact(t, @"hh\:mm", CultureInfo.InvariantCulture))
                .ToList();

            var nowUtc = DateTime.UtcNow;
            var shifts = ShiftReport.FinishedShifts(startTimes, nowUtc);

            using var scope = scopes.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<CarWashAppDbContext>();

            // A send that was cut off (e.g. the server restarted half way) is tried again.
            var staleBefore = nowUtc.AddMinutes(-10);
            await db.ShiftReports.Where(r => r.SentAtUtc == null && r.ClaimedAtUtc < staleBefore).ExecuteDeleteAsync(token);

            var sentUpTo = await db.ShiftReports.Where(r => r.SentAtUtc != null).MaxAsync(r => (DateTime?)r.ShiftEndUtc, token);

            // The very first time, send only the latest shift (this also shows the settings work).
            var due = sentUpTo == null
                ? shifts.TakeLast(1)
                : shifts.Where(s => s.EndUtc > sentUpTo.Value);

            foreach (var shift in due)
            {
                if (await db.ShiftReports.AnyAsync(r => r.ShiftStartUtc == shift.StartUtc, token))
                    continue;

                // Written down before sending, so two copies of the website cannot both send it.
                var entry = new ShiftReportLog { ShiftStartUtc = shift.StartUtc, ShiftEndUtc = shift.EndUtc, ClaimedAtUtc = DateTime.UtcNow };
                db.ShiftReports.Add(entry);
                await db.SaveChangesAsync(token);

                try
                {
                    var sales = await db.Transactions.AsNoTracking()
                        .Where(t => t.Date >= shift.StartUtc && t.Date < shift.EndUtc)
                        .ToListAsync(token);

                    await SendAsync(settings, ShiftReport.Subject(settings.Subject, shift, sales), ShiftReport.Body(shift, sales), token);
                }
                catch
                {
                    db.ShiftReports.Remove(entry);
                    await db.SaveChangesAsync(CancellationToken.None);
                    throw;
                }

                entry.SentAtUtc = DateTime.UtcNow;
                await db.SaveChangesAsync(CancellationToken.None);

                lastProblem = null;
                Write($"Sent the report for {shift.Start:dd MMM HH:mm} to {shift.End:dd MMM HH:mm}.");
            }
        }

        private static async Task SendAsync(ShiftReportSettings settings, string subject, string body, CancellationToken token)
        {
            var message = new MimeMessage();
            message.From.Add(MailboxAddress.Parse(string.IsNullOrWhiteSpace(settings.From) ? settings.Username : settings.From));
            message.To.AddRange(InternetAddressList.Parse(settings.To));
            message.Subject = subject;
            message.Body = new TextPart("plain") { Text = body };

            var security = !settings.UseEncryption ? SecureSocketOptions.None
                : settings.Port == 465 ? SecureSocketOptions.SslOnConnect
                : SecureSocketOptions.StartTls;

            using var client = new SmtpClient { Timeout = 30000 };
            await client.ConnectAsync(settings.Host, settings.Port, security, token);
            if (!string.IsNullOrWhiteSpace(settings.Username))
                await client.AuthenticateAsync(settings.Username, settings.Password, token);
            await client.SendAsync(new MailKit.SendRequest(message), token);
            await client.DisconnectAsync(true, token);
        }

        private void ReportOnce(string problem)
        {
            if (problem != lastProblem)
                Report(problem);
        }

        private void Report(string problem, Exception? ex = null)
        {
            lastProblem = problem;
            logger.LogError(ex, "{Problem}", problem);
            Write(problem);
        }

        // Logs\email-report.log in the website folder, so problems can be read on the server.
        private void Write(string text)
        {
            logger.LogInformation("{Text}", text);
            try
            {
                var folder = Path.Combine(environment.ContentRootPath, "Logs");
                Directory.CreateDirectory(folder);
                File.AppendAllText(Path.Combine(folder, "email-report.log"),
                    $"{ShopClock.Now:yyyy-MM-dd HH:mm:ss} | {text}{Environment.NewLine}");
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "Could not write email-report.log");
            }
        }
    }
}
