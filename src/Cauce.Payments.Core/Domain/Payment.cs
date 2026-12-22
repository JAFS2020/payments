namespace Cauce.Payments.Domain;

public enum PaymentStatus
{
    Paid,
    InReview,
    Declined,
    PartlyRefunded,
    Refunded,
}

/// <summary>A payment only changes through these methods, so it can never reach a wrong state.</summary>
public sealed record Payment(
    int Number,
    PaymentRequest Request,
    PaymentStatus Status,
    string Reason,
    long RefundedCents = 0)
{
    public long RefundableCents => Status is PaymentStatus.Paid or PaymentStatus.PartlyRefunded
        ? Request.Cents - RefundedCents
        : 0;

    public Outcome<Payment> Decide(bool approve)
    {
        if (Status != PaymentStatus.InReview)
        {
            return Problem.Conflict("This payment is not waiting for a decision.");
        }

        return approve
            ? this with { Status = PaymentStatus.Paid, Reason = "Approved after a second look." }
            : this with { Status = PaymentStatus.Declined, Reason = "Declined after a second look." };
    }

    public Outcome<Payment> Refund(long cents)
    {
        if (cents <= 0)
        {
            return Problem.Invalid("Type an amount to return.");
        }

        if (cents > RefundableCents)
        {
            return Problem.Invalid(RefundableCents == 0
                ? "There is nothing left to return."
                : $"You can return up to {Money.Format(RefundableCents)}.");
        }

        var refunded = RefundedCents + cents;
        return this with
        {
            RefundedCents = refunded,
            Status = refunded == Request.Cents ? PaymentStatus.Refunded : PaymentStatus.PartlyRefunded,
            Reason = $"Returned {Money.Format(refunded)}.",
        };
    }
}
