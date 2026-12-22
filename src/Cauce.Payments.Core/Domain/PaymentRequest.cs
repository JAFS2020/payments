using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace Cauce.Payments.Domain;

public enum PaymentMethod
{
    Card,
    Cash,
}

/// <summary>What a device asks to charge. Every field is covered by its signature.</summary>
/// <param name="Sequence">Position in the chain of the device. It starts at one.</param>
/// <param name="Previous">Fingerprint of the previous payment of the device.</param>
/// <param name="Key">Identifies the payment, however many times it is sent.</param>
/// <param name="AtMs">Unix time in milliseconds, according to the device.</param>
public sealed record PaymentRequest(
    int Sequence,
    string Previous,
    string Key,
    long Cents,
    PaymentMethod Method,
    long AtMs,
    bool Offline)
{
    public const string FirstLink = "start";

    /// <summary>The exact text that the device signs. The browser builds the same one.</summary>
    public string ToSignedText() => string.Join(
        '|',
        "payment-v1",
        Sequence.ToString(CultureInfo.InvariantCulture),
        Previous,
        Key,
        Cents.ToString(CultureInfo.InvariantCulture),
        Method.ToString(),
        AtMs.ToString(CultureInfo.InvariantCulture),
        Offline ? "offline" : "online");

    /// <summary>Fingerprint that the next payment must carry.</summary>
    public string LinkFor(string signature) => Fingerprint.Of($"{ToSignedText()}|{signature}");
}

public static class Fingerprint
{
    public static string Of(string text) =>
        Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text)));
}
