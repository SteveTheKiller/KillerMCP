using System;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace KillerMCP.Signing
{
    /// <summary>
    /// Decides whether a setup file is a KillerMCP release: Windows trusts its Authenticode signature,
    /// no certificate in the chain is revoked, and the signer is the KillerMCP publisher. Setup and the
    /// update window both compile this file, so both paths apply the same rule. The publisher is pinned
    /// by its name, issuer organization and public key. Renewal with the same key keeps working;
    /// a new signing key requires a deliberate update of the trusted key pin.
    /// </summary>
    internal static class ReleaseSignature
    {
        internal const string Publisher = "Open Source Developer Stephen Riley";

        /// <summary>The organization behind the certificate authority that issues the publisher's certificates.</summary>
        internal const string IssuerOrganization = "Asseco Data Systems S.A.";
        internal const string PublisherPublicKeySha256 = "E09F43EEE1DF45D4FDE291303F671C978DFC992E59FAD9DF29367B7223F0A83B";

        internal static bool IsKillerMcpRelease(string path)
        {
            if (!HasTrustedSignature(path)) return false;
            using (var certificate = SignerCertificate(path))
                return certificate != null && IsPublisherCertificate(certificate);
        }

        /// <summary>Whether a signer certificate names the KillerMCP publisher and comes from its certificate authority.</summary>
        internal static bool IsPublisherCertificate(X509Certificate2 certificate) =>
            certificate.GetNameInfo(X509NameType.SimpleName, false) == Publisher
            && Organization(certificate.IssuerName) == IssuerOrganization
            && PublicKeySha256(certificate) == PublisherPublicKeySha256;

        private static string PublicKeySha256(X509Certificate2 certificate)
        {
            using (var hash = SHA256.Create())
                return BitConverter.ToString(hash.ComputeHash(certificate.GetPublicKey())).Replace("-", string.Empty);
        }

        private static string? Organization(X500DistinguishedName name)
        {
            foreach (var part in name.Decode(X500DistinguishedNameFlags.UseNewLines).Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
            {
                var line = part.Trim();
                if (line.StartsWith("O=", StringComparison.Ordinal)) return line.Substring(2).Trim('"');
            }
            return null;
        }

        /// <summary>The signer's common name, or null when the file has no readable signature.</summary>
        internal static string? SignedBy(string path)
        {
            using (var certificate = SignerCertificate(path))
                return certificate?.GetNameInfo(X509NameType.SimpleName, false);
        }

        /// <summary>
        /// The certificate the file was signed with, or null when the file has no readable signature. This only reads
        /// the certificate; WinVerifyTrust is what decides whether the signature is trusted.
        /// </summary>
        internal static X509Certificate2? SignerCertificate(string path)
        {
            IntPtr store = IntPtr.Zero, message = IntPtr.Zero, signer = IntPtr.Zero, certificate = IntPtr.Zero;
            try
            {
                if (!CryptQueryObject(QueryFile, path, QuerySignedMessage | QueryEmbeddedSignedMessage, QueryAnyFormat, 0, out uint encoding,
                    IntPtr.Zero, IntPtr.Zero, out store, out message, IntPtr.Zero)) return null;
                // A signature can carry any number of certificates, in any order and from anybody. The signer is the one
                // the signature itself names by issuer and serial number.
                uint size = 0;
                if (!CryptMsgGetParam(message, SignerCertificateInfo, 0, IntPtr.Zero, ref size)) return null;
                signer = Marshal.AllocHGlobal((int)size);
                if (!CryptMsgGetParam(message, SignerCertificateInfo, 0, signer, ref size)) return null;
                certificate = CertGetSubjectCertificateFromStore(store, encoding, signer);
                return certificate == IntPtr.Zero ? null : new X509Certificate2(certificate);
            }
            finally
            {
                if (certificate != IntPtr.Zero) CertFreeCertificateContext(certificate);
                if (signer != IntPtr.Zero) Marshal.FreeHGlobal(signer);
                if (message != IntPtr.Zero) CryptMsgClose(message);
                if (store != IntPtr.Zero) CertCloseStore(store, 0);
            }
        }

        // Names and values from wincrypt.h: CERT_QUERY_OBJECT_FILE, CERT_QUERY_CONTENT_FLAG_PKCS7_SIGNED,
        // CERT_QUERY_CONTENT_FLAG_PKCS7_SIGNED_EMBED, CERT_QUERY_FORMAT_FLAG_ALL and CMSG_SIGNER_CERT_INFO_PARAM.
        private const uint QueryFile = 1;
        private const uint QuerySignedMessage = 1 << 8;
        private const uint QueryEmbeddedSignedMessage = 1 << 10;
        private const uint QueryAnyFormat = 1 << 1 | 1 << 2 | 1 << 3;
        private const uint SignerCertificateInfo = 7;

        [DllImport("crypt32.dll", ExactSpelling = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool CryptQueryObject(uint objectType, [MarshalAs(UnmanagedType.LPWStr)] string path, uint contentTypes, uint formatTypes,
            uint flags, out uint encoding, IntPtr contentType, IntPtr formatType, out IntPtr store, out IntPtr message, IntPtr context);

        [DllImport("crypt32.dll", ExactSpelling = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool CryptMsgGetParam(IntPtr message, uint parameter, uint index, IntPtr data, ref uint size);

        [DllImport("crypt32.dll", ExactSpelling = true)]
        private static extern IntPtr CertGetSubjectCertificateFromStore(IntPtr store, uint encoding, IntPtr certificateInfo);

        [DllImport("crypt32.dll", ExactSpelling = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool CertFreeCertificateContext(IntPtr certificate);

        [DllImport("crypt32.dll", ExactSpelling = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool CryptMsgClose(IntPtr message);

        [DllImport("crypt32.dll", ExactSpelling = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool CertCloseStore(IntPtr store, uint flags);

        // Revocation is checked for the whole chain. When the check cannot finish, for example offline,
        // the signature is not trusted and the update waits for a later check.
        internal static bool HasTrustedSignature(string path)
        {
            var file = new WinTrustFileInfo(path);
            IntPtr filePointer = Marshal.AllocHGlobal(Marshal.SizeOf(typeof(WinTrustFileInfo)));
            IntPtr dataPointer = IntPtr.Zero;
            IntPtr actionPointer = IntPtr.Zero;
            try
            {
                Marshal.StructureToPtr(file, filePointer, false);
                dataPointer = Marshal.AllocHGlobal(Marshal.SizeOf(typeof(WinTrustData)));
                Marshal.StructureToPtr(new WinTrustData(filePointer), dataPointer, false);
                actionPointer = Marshal.AllocHGlobal(Marshal.SizeOf(typeof(Guid)));
                Marshal.StructureToPtr(new Guid("00AAC56B-CD44-11d0-8CC2-00C04FC295EE"), actionPointer, false);
                return WinVerifyTrust(IntPtr.Zero, actionPointer, dataPointer) == 0;
            }
            finally
            {
                if (actionPointer != IntPtr.Zero) Marshal.FreeHGlobal(actionPointer);
                if (dataPointer != IntPtr.Zero) Marshal.FreeHGlobal(dataPointer);
                Marshal.DestroyStructure(filePointer, typeof(WinTrustFileInfo));
                Marshal.FreeHGlobal(filePointer);
            }
        }

        [DllImport("wintrust.dll", ExactSpelling = true)]
        private static extern int WinVerifyTrust(IntPtr hwnd, IntPtr actionId, IntPtr trustData);

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct WinTrustFileInfo
        {
            public uint Size;
            [MarshalAs(UnmanagedType.LPWStr)] public string Path;
            public IntPtr Handle;
            public IntPtr Subject;

            public WinTrustFileInfo(string path)
            {
                Size = (uint)Marshal.SizeOf(typeof(WinTrustFileInfo));
                Path = path;
                Handle = IntPtr.Zero;
                Subject = IntPtr.Zero;
            }
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct WinTrustData
        {
            private const uint NoUi = 2;
            private const uint RevokeWholeChain = 1;
            private const uint FileChoice = 1;
            private const uint RevocationCheckChain = 0x00000040;

            public uint Size;
            public IntPtr PolicyCallbackData;
            public IntPtr SipClientData;
            public uint UiChoice;
            public uint RevocationChecks;
            public uint UnionChoice;
            public IntPtr FileInfo;
            public uint StateAction;
            public IntPtr StateData;
            public IntPtr UrlReference;
            public uint ProviderFlags;
            public uint UiContext;

            public WinTrustData(IntPtr file)
            {
                Size = (uint)Marshal.SizeOf(typeof(WinTrustData));
                PolicyCallbackData = IntPtr.Zero;
                SipClientData = IntPtr.Zero;
                UiChoice = NoUi;
                RevocationChecks = RevokeWholeChain;
                UnionChoice = FileChoice;
                FileInfo = file;
                StateAction = 0;
                StateData = IntPtr.Zero;
                UrlReference = IntPtr.Zero;
                ProviderFlags = RevocationCheckChain;
                UiContext = 0;
            }
        }
    }
}
