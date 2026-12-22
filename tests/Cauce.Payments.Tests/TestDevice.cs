using System.Security.Cryptography;
using System.Text;
using Cauce.Payments.Application;
using Cauce.Payments.Domain;

namespace Cauce.Payments.Tests;

/// <summary>Signs payments exactly like the browser does.</summary>
public sealed class TestDevice : IDisposable
{
    private readonly ECDsa _key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
    private int _sequence;
    private string _link = PaymentRequest.FirstLink;

    public string PublicKey => Convert.ToBase64String(_key.ExportSubjectPublicKeyInfo());

    public string Id => Fingerprint.Of(PublicKey)[..16];

    public void Dispose() => _key.Dispose();

    public SubmitPayment Sign(long cents, PaymentMethod method = PaymentMethod.Card, bool offline = false)
    {
        var request = new PaymentRequest(++_sequence, _link, Guid.NewGuid().ToString(), cents, method, 1_790_000_000_000, offline);
        var signature = Convert.ToBase64String(_key.SignData(
            Encoding.UTF8.GetBytes(request.ToSignedText()),
            HashAlgorithmName.SHA256,
            DSASignatureFormat.IeeeP1363FixedFieldConcatenation));
        _link = request.LinkFor(signature);
        return new SubmitPayment(Id, request, signature);
    }
}
