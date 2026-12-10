namespace CarWashApp.Models
{
    /// <summary>Remembers which shift reports were emailed.</summary>
    public class ShiftReportLog
    {
        public int Id { get; set; }
        public DateTime ShiftStartUtc { get; set; }
        public DateTime ShiftEndUtc { get; set; }
        public DateTime ClaimedAtUtc { get; set; }
        public DateTime? SentAtUtc { get; set; }   // null while the email is being sent
    }
}
