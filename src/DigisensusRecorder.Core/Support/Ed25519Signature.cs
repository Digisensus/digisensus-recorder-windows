using System.Numerics;
using System.Security.Cryptography;

namespace DigisensusRecorder.Core;

public static class Ed25519Signature
{
    public const int PublicKeyLength = 32;
    public const int SignatureLength = 64;

    private static readonly BigInteger P = BigInteger.Pow(2, 255) - 19;
    private static readonly BigInteger L = BigInteger.Pow(2, 252) + BigInteger.Parse("27742317777372353535851937790883648493", System.Globalization.CultureInfo.InvariantCulture);
    private static readonly BigInteger D = Mod(-121665 * Inverse(121666));
    private static readonly BigInteger SqrtMinusOne = BigInteger.ModPow(2, (P - 1) / 4, P);
    private static readonly Point Base = Decompress(Mod(4 * Inverse(5)), xIsOdd: false)!.Value;
    private static readonly Point Neutral = new(BigInteger.Zero, BigInteger.One);

    private readonly record struct Point(BigInteger X, BigInteger Y);

    public static bool Verify(ReadOnlySpan<byte> publicKey, ReadOnlySpan<byte> message, ReadOnlySpan<byte> signature)
    {
        using var content = new MemoryStream(message.ToArray(), writable: false);
        return Verify(publicKey, content, signature);
    }

    public static bool Verify(ReadOnlySpan<byte> publicKey, Stream message, ReadOnlySpan<byte> signature)
    {
        if (publicKey.Length != PublicKeyLength || signature.Length != SignatureLength) return false;
        if (Decode(publicKey) is not { } key || Decode(signature[..32]) is not { } commitment) return false;
        var response = new BigInteger(signature[32..], isUnsigned: true);
        if (response >= L) return false;

        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA512);
        hash.AppendData(signature[..32]);
        hash.AppendData(publicKey);
        var chunk = new byte[1 << 16];
        int read;
        while ((read = message.Read(chunk, 0, chunk.Length)) > 0) hash.AppendData(chunk, 0, read);
        var challenge = new BigInteger(hash.GetHashAndReset(), isUnsigned: true) % L;

        return Multiply(Base, response) == Add(commitment, Multiply(key, challenge));
    }

    public static bool VerifyFile(string publicKeyBase64, string path, string signatureBase64)
    {
        try
        {
            var key = Convert.FromBase64String(publicKeyBase64);
            var signature = Convert.FromBase64String(signatureBase64);
            using var file = File.OpenRead(path);
            return Verify(key, file, signature);
        }
        catch (Exception error) when (error is FormatException or IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    private static Point? Decode(ReadOnlySpan<byte> encoded)
    {
        var bytes = encoded.ToArray();
        var xIsOdd = (bytes[31] & 0x80) != 0;
        bytes[31] &= 0x7F;
        var y = new BigInteger(bytes, isUnsigned: true);
        return y >= P ? null : Decompress(y, xIsOdd);
    }

    private static Point? Decompress(BigInteger y, bool xIsOdd)
    {
        var ySquared = Mod(y * y);
        var xSquared = Mod((ySquared - 1) * Inverse(Mod(D * ySquared + 1)));
        var x = BigInteger.ModPow(xSquared, (P + 3) / 8, P);
        if (Mod(x * x) != xSquared) x = Mod(x * SqrtMinusOne);
        if (Mod(x * x) != xSquared) return null;
        if (x.IsZero && xIsOdd) return null;
        if (!x.IsEven != xIsOdd) x = P - x;
        return new Point(x, y);
    }

    private static Point Add(Point one, Point other)
    {
        var product = Mod(D * one.X * other.X * one.Y * other.Y);
        var x = Mod((one.X * other.Y + other.X * one.Y) * Inverse(Mod(1 + product)));
        var y = Mod((one.Y * other.Y + one.X * other.X) * Inverse(Mod(1 - product)));
        return new Point(x, y);
    }

    private static Point Multiply(Point point, BigInteger scalar)
    {
        var result = Neutral;
        var addend = point;
        while (!scalar.IsZero)
        {
            if (!scalar.IsEven) result = Add(result, addend);
            addend = Add(addend, addend);
            scalar >>= 1;
        }
        return result;
    }

    private static BigInteger Mod(BigInteger value)
    {
        var reduced = value % P;
        return reduced.Sign < 0 ? reduced + P : reduced;
    }

    private static BigInteger Inverse(BigInteger value) => BigInteger.ModPow(Mod(value), P - 2, P);
}
