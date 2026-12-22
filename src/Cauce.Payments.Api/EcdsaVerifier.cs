using System.Security.Cryptography;
using System.Text;
using Cauce.Payments.Application;

namespace Cauce.Payments.Api;

/// <summary>Checks ECDSA P-256 signatures in the format that browsers produce.</summary>
internal sealed class EcdsaVerifier : ISignatureVerifier
{
    private const int P256Bits = 256;

    public Task<bool> IsValidAsync(string publicKey, string text, string signature)
    {
        try
        {
            using var key = ECDsa.Create();
            key.ImportSubjectPublicKeyInfo(Convert.FromBase64String(publicKey), out _);
            return Task.FromResult(key.KeySize == P256Bits && key.VerifyData(
                Encoding.UTF8.GetBytes(text),
                Convert.FromBase64String(signature),
                HashAlgorithmName.SHA256,
                DSASignatureFormat.IeeeP1363FixedFieldConcatenation));
        }
        catch (Exception exception) when (exception is FormatException or CryptographicException)
        {
            // A broken key or signature is an attack or a fault. Either way it proves nothing.
            return Task.FromResult(false);
        }
    }
}
