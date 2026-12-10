namespace CarWashApp.Models
{
    public class Transaction
    {
        public int Id { get; set; }             // Primary key
        public decimal Amount { get; set; }     // Amount of cash
        public DateTime Date { get; set; }      // Date of transaction
        public PaymentMethod PaymentMethod { get; set; }  // e.g., Cash, Card, etc.
        public string Description { get; set; } // Optional: what the payment is for
        public string? Service { get; set; }    // Wash package sold, e.g. "Mini Valet" (null on older sales)
        public string? ReceiptImage { get; set; } // File name of the scanned receipt (card and split sales)
    }

    public enum PaymentMethod
    {
        Cash,
        Card,
        /// <summary>Part cash + part card in one sale (e.g. £30 cash + £20 card).</summary>
        Split,
        Other
    }
}
