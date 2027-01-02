using System.Security.Cryptography;
using System.Text;

namespace RobertsRadio.Core.FsApi;

/// <summary>
/// Encrypts a Wi-Fi passphrase with the radio's RSA public key as required by
/// netRemote.sys.net.wlan.setPassphrase. The key is returned by
/// netRemote.sys.rsa.publicKey as "exponentHex:modulusHex"; ciphertext is sent as lowercase hex.
/// </summary>
public static class RsaPassphrase
{
    public static string Encrypt(string publicKey, string passphrase)
    {
        if (string.IsNullOrWhiteSpace(publicKey)) throw new ArgumentException("RSA public key is missing.", nameof(publicKey));
        if (string.IsNullOrEmpty(passphrase)) throw new ArgumentException("Passphrase is required.", nameof(passphrase));

        var parts = publicKey.Trim().Split(':');
        if (parts.Length != 2) throw new FsApiException("Invalid RSA public key format from radio.");

        // The exponent is the short part (usually 010001); some firmware puts it first, some last.
        var exponents = parts.OrderBy(p => p.Length).ToArray();
        var exponentHex = exponents[0].Trim();
        var modulusHex = exponents[1].Trim();
        if (!isValidHex(exponentHex) || !isValidHex(modulusHex))
            throw new FsApiException("Invalid RSA public key hex from radio.");

        var parameters = new RSAParameters
        {
            Modulus = trimLeadingZeros(Convert.FromHexString(modulusHex)),
            Exponent = trimLeadingZeros(Convert.FromHexString(exponentHex)),
        };

        using var rsa = RSA.Create();
        rsa.ImportParameters(parameters);
        var ciphertext = rsa.Encrypt(Encoding.UTF8.GetBytes(passphrase), RSAEncryptionPadding.Pkcs1);
        return Convert.ToHexString(ciphertext).ToLowerInvariant();
    }

    static bool isValidHex(string text)
        => text.Length > 0 && text.Length % 2 == 0 && text.All(Uri.IsHexDigit);

    static byte[] trimLeadingZeros(byte[] bytes)
    {
        var index = 0;
        while (index < bytes.Length - 1 && bytes[index] == 0) index++;
        return index == 0 ? bytes : bytes[index..];
    }
}
