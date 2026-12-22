namespace Cauce.Payments.Domain;

/// <summary>Limits that the business can change without touching the rest of the code.</summary>
public sealed record PaymentPolicy(
    long MaxCents = 500_000,
    long MaxOfflineCardCents = 50_000,
    long MaxOfflineTotalCents = 200_000,
    long ReviewAboveCents = 300_000)
{
    public static PaymentPolicy Default { get; } = new();

    /// <summary>
    /// A doubtful payment goes to a person instead of being rejected, so a good
    /// customer is not lost. Cash carries no bank risk, so it is never reviewed.
    /// </summary>
    public (PaymentStatus Status, string Reason) Assess(PaymentRequest request)
    {
        if (request.Cents > MaxCents)
        {
            return (PaymentStatus.Declined, $"The limit is {Money.Format(MaxCents)}.");
        }

        if (request.Method == PaymentMethod.Cash)
        {
            return (PaymentStatus.Paid, "Paid in cash.");
        }

        if (request.Offline && request.Cents > MaxOfflineCardCents)
        {
            return (PaymentStatus.Declined, $"Without internet, the card limit is {Money.Format(MaxOfflineCardCents)}.");
        }

        return request.Cents > ReviewAboveCents
            ? (PaymentStatus.InReview, $"Card payments above {Money.Format(ReviewAboveCents)} need a second look.")
            : (PaymentStatus.Paid, "Paid by card.");
    }
}
