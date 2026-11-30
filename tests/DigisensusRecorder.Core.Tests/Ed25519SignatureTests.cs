using System.Text;
using DigisensusRecorder.Core;
using Xunit;

namespace DigisensusRecorder.Core.Tests;

public class Ed25519SignatureTests
{
    private const string OpenSslKey = "zHJZY3csWKYtWP/6EDVPLvyrSxmvynYgn/kGjWEwetI=";
    private const string OpenSslSignature = "pEm+uY2VVjNKjsNiNgs45dJ7MHw8dpIky5bkX/Sz71Z+Ns9VaF2QlHIt3cBrO75cdeXFJ/nfeI28YBrPTd2qDw==";
    private static readonly byte[] OpenSslMessage = Encoding.ASCII.GetBytes("Digisensus Recorder update test vector\n");

    [Theory]
    [InlineData("d75a980182b10ab7d54bfed3c964073a0ee172f3daa62325af021a68f707511a", "",
        "e5564300c360ac729086e2cc806e828a84877f1eb8e5d974d873e065224901555fb8821590a33bacc61e39701cf9b46bd25bf5f0595bbe24655141438e7a100b")]
    [InlineData("3d4017c3e843895a92b70aa74d1b7ebc9c982ccf2ec4968cc0cd55f12af4660c", "72",
        "92a009a9f0d4cab8720e820b5f642540a2b27b5416503f8fb3762223ebdb69da085ac1e43e15996e458f3613d0f11d8c387b2eaeb4302aeeb00d291612bb0c00")]
    public void VerifiesTheStandardTestVectors(string key, string message, string signature)
    {
        Assert.True(Ed25519Signature.Verify(Convert.FromHexString(key), Convert.FromHexString(message), Convert.FromHexString(signature)));
    }

    [Fact]
    public void VerifiesASignatureMadeByOpenSsl()
    {
        Assert.True(Ed25519Signature.Verify(Convert.FromBase64String(OpenSslKey), OpenSslMessage, Convert.FromBase64String(OpenSslSignature)));
    }

    [Fact]
    public void RefusesAChangedMessage()
    {
        var changed = (byte[])OpenSslMessage.Clone();
        changed[3] ^= 1;
        Assert.False(Ed25519Signature.Verify(Convert.FromBase64String(OpenSslKey), changed, Convert.FromBase64String(OpenSslSignature)));
    }

    [Fact]
    public void RefusesAChangedSignature()
    {
        var signature = Convert.FromBase64String(OpenSslSignature);
        for (var index = 0; index < signature.Length; index += 7)
        {
            var changed = (byte[])signature.Clone();
            changed[index] ^= 0x10;
            Assert.False(Ed25519Signature.Verify(Convert.FromBase64String(OpenSslKey), OpenSslMessage, changed));
        }
    }

    [Fact]
    public void RefusesAnotherKey()
    {
        var other = Convert.FromHexString("d75a980182b10ab7d54bfed3c964073a0ee172f3daa62325af021a68f707511a");
        Assert.False(Ed25519Signature.Verify(other, OpenSslMessage, Convert.FromBase64String(OpenSslSignature)));
    }

    [Fact]
    public void RefusesWrongLengthsAndBadText()
    {
        Assert.False(Ed25519Signature.Verify(new byte[31], OpenSslMessage, new byte[64]));
        Assert.False(Ed25519Signature.Verify(new byte[32], OpenSslMessage, new byte[63]));
        Assert.False(Ed25519Signature.VerifyFile("not base64", "missing.bin", OpenSslSignature));
    }

    [Fact]
    public void VerifiesAFile()
    {
        var path = Path.Combine(Path.GetTempPath(), $"ed25519-{Guid.NewGuid():N}.bin");
        try
        {
            File.WriteAllBytes(path, OpenSslMessage);
            Assert.True(Ed25519Signature.VerifyFile(OpenSslKey, path, OpenSslSignature));
            File.AppendAllText(path, "x");
            Assert.False(Ed25519Signature.VerifyFile(OpenSslKey, path, OpenSslSignature));
        }
        finally
        {
            File.Delete(path);
        }
    }
}
