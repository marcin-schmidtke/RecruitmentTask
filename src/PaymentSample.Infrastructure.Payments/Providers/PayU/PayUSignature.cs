using System.Security.Cryptography;
using System.Text;

namespace PaymentSample.Infrastructure.Payments.Providers.PayU;

/// <summary>
/// The signature of a PayU notification, sent in the <see cref="HeaderName"/> header, e.g.
/// <c>sender=checkout;signature=d47d8a771d558c29285887febddd9327;algorithm=MD5;content=DOCUMENT</c>.
/// The signature is the hash of the exact body bytes followed by the second key, in the algorithm the header names.
/// It proves that PayU sent the notification and that the body was not changed on the way.
/// </summary>
public static class PayUSignature
{
    public const string HeaderName = "OpenPayu-Signature";

    /// <summary>
    /// Whether the header carries a valid signature of the body. A missing or malformed header, or an algorithm
    /// PayU does not use, is not valid. The hashes are compared in constant time.
    /// </summary>
    public static bool IsValid(ReadOnlySpan<byte> body, string? header, string secondKey)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(secondKey);

        if (!TryParse(header, out var signature, out var algorithm))
        {
            return false;
        }

        byte[] actual;
        try
        {
            actual = Convert.FromHexString(signature);
        }
        catch (FormatException)
        {
            return false;
        }

        var expected = Hash(algorithm, body, secondKey);
        return expected is not null && CryptographicOperations.FixedTimeEquals(expected, actual);
    }

    /// <summary>
    /// The hash of the body followed by the second key; <see langword="null"/> for an algorithm PayU does not use.
    /// MD5 is weak, but it is the algorithm of PayU's contract. Public so that a test or a local client can sign
    /// a notification the way PayU does.
    /// </summary>
    public static byte[]? Hash(string algorithm, ReadOnlySpan<byte> body, string secondKey)
    {
        var signed = new byte[body.Length + Encoding.UTF8.GetByteCount(secondKey)];
        body.CopyTo(signed);
        Encoding.UTF8.GetBytes(secondKey, signed.AsSpan(body.Length));

        return algorithm.ToUpperInvariant() switch
        {
            "MD5" => MD5.HashData(signed),
            "SHA-256" or "SHA256" => SHA256.HashData(signed),
            _ => null,
        };
    }

    private static bool TryParse(string? header, out string signature, out string algorithm)
    {
        signature = "";
        algorithm = "";
        if (string.IsNullOrWhiteSpace(header))
        {
            return false;
        }

        foreach (var part in header.Split(';', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
        {
            var separator = part.IndexOf('=');
            if (separator <= 0)
            {
                continue;
            }

            var value = part[(separator + 1)..];
            switch (part[..separator])
            {
                case "signature":
                    signature = value;
                    break;
                case "algorithm":
                    algorithm = value;
                    break;
            }
        }

        return signature.Length > 0 && algorithm.Length > 0;
    }
}
