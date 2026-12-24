using KillerMCP.Signing;
using System.IO.Compression;
using System.Runtime.Versioning;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

/// <summary>
/// Setup and the update window install an update only when it is signed by the KillerMCP publisher.
/// Another publisher's trusted signature is not enough.
/// </summary>
[SupportedOSPlatform("windows")]
internal static class ReleaseSignatureChecks
{
    /// <summary>KILLERMCP_SIGNED_SETUP names a released setup, which then has to be accepted.</summary>
    public static void Run(string root)
    {
        var folder = Directory.CreateDirectory(Path.Combine(root, "signatures")).FullName;
        var released = Environment.GetEnvironmentVariable("KILLERMCP_SIGNED_SETUP");
        if (!string.IsNullOrWhiteSpace(released))
        {
            Signer(ReleaseSignature.Publisher, released);
            Require(ReleaseSignature.IsKillerMcpRelease(released), "A released setup was refused.");
            // One changed byte: the publisher's certificate is still in the file, but the signature no longer fits.
            var changed = Changed(released, Path.Combine(folder, "changed-setup.exe"));
            Signer(ReleaseSignature.Publisher, changed);
            Refused(changed);
        }

        var otherPublisher = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "dotnet", "dotnet.exe");
        if (File.Exists(otherPublisher))
        {
            var signer = ReleaseSignature.SignedBy(otherPublisher);
            Require(signer is not null && signer != ReleaseSignature.Publisher, "dotnet.exe reads as signed by " + (signer ?? "nobody"));
            Refused(otherPublisher);
            var changed = Changed(otherPublisher, Path.Combine(folder, "changed-dotnet.exe"));
            Signer(signer, changed);
            Refused(changed);
        }

        // The signature of this file carries a certificate in the publisher's name and lists it first, which costs an
        // attacker nothing. The signer is still somebody else.
        var carried = Path.Combine(folder, "signed-by-somebody-else.dll");
        using (var packed = new DeflateStream(new MemoryStream(Convert.FromBase64String(SignedBySomebodyElse)), CompressionMode.Decompress))
        using (var file = File.Create(carried)) packed.CopyTo(file);
        Signer("Somebody Else", carried);
        Refused(carried);

        // No signature, no program, no file, and a signature that was overwritten.
        Signer(null, Environment.ProcessPath!);
        Refused(Environment.ProcessPath!);
        var text = Path.Combine(folder, "unsigned-setup.exe");
        File.WriteAllText(text, "not signed");
        var empty = Path.Combine(folder, "empty-setup.exe");
        File.WriteAllText(empty, string.Empty);
        var wiped = Path.Combine(folder, "wiped.dll");
        var bytes = File.ReadAllBytes(carried);
        Array.Clear(bytes, bytes.Length - 1000, 1000);
        File.WriteAllBytes(wiped, bytes);
        foreach (var file in new[] { text, empty, wiped, Path.Combine(folder, "missing.exe"), folder })
        {
            Signer(null, file);
            Refused(file);
        }

        // The publisher's name alone is not enough: the certificate must also come from the publisher's certificate authority.
        using (var key = RSA.Create(3072))
        {
            var request = new CertificateRequest("CN=" + ReleaseSignature.Publisher + ", O=Open Source Developer, C=US", key, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
            using var lookalike = request.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddDays(1));
            Require(!ReleaseSignature.IsPublisherCertificate(lookalike), "A certificate that only has the publisher's name was accepted.");
        }
        Console.WriteLine("PASS update publisher check" + (string.IsNullOrWhiteSpace(released) ? "" : ", with a released setup"));
    }

    private static string Changed(string source, string copy)
    {
        File.Copy(source, copy, true);
        File.SetAttributes(copy, FileAttributes.Normal);
        using var stream = File.Open(copy, FileMode.Open, FileAccess.ReadWrite);
        stream.Position = stream.Length / 2;
        var value = stream.ReadByte();
        stream.Position--;
        stream.WriteByte((byte)(value ^ 0xFF));
        return copy;
    }

    private static void Signer(string? expected, string path)
    {
        var signer = ReleaseSignature.SignedBy(path);
        Require(signer == expected, $"{Path.GetFileName(path)} reads as signed by {signer ?? "nobody"} instead of {expected ?? "nobody"}.");
    }

    private static void Refused(string path) => Require(!ReleaseSignature.IsKillerMcpRelease(path), Path.GetFileName(path) + " was accepted as a KillerMCP release.");
    private static void Require(bool condition, string message) { if (!condition) throw new InvalidOperationException(message); }

    // An empty .NET library, packed. Its two certificates were made for this check, and their keys were thrown away.
    private const string SignedBySomebodyElse = """
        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
        """;
}
