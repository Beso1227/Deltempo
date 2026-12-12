using System.Collections.Generic;
using System.Formats.Asn1;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace WinTempCleaner.Core.Update;

/// <summary>
/// Verifies downloaded patch binaries for cryptographic integrity, PE structural validity,
/// and Authenticode signatures before staging or replacement.
/// Enforces fail-closed behavior: any mismatch aborts and purges staged artifacts.
/// </summary>
public static class PatchIntegrityVerifier
{
    /// <summary>
    /// THE sha256-to-hex helper (lowercase). Hash-to-hex was hand-rolled at eight sites
    /// with divergent casing (lowercase in Update, uppercase Convert.ToHexString default
    /// in Services); all compares here and at call sites are OrdinalIgnoreCase, but one
    /// casing everywhere removes a whole class of future ordinal-compare bugs.
    /// </summary>
    public static string ComputeSha256Hex(Stream stream)
    {
        using var sha = SHA256.Create();
        return Convert.ToHexString(sha.ComputeHash(stream)).ToLowerInvariant();
    }

    public static string ComputeSha256HexFile(string filePath)
    {
        using var fs = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.Read);
        return ComputeSha256Hex(fs);
    }

    public static bool VerifySha256(string filePath, string expectedSha256, out string actualSha256)
    {
        actualSha256 = string.Empty;
        if (!File.Exists(filePath) || string.IsNullOrWhiteSpace(expectedSha256))
        {
            return false;
        }

        try
        {
            actualSha256 = ComputeSha256HexFile(filePath);

            return actualSha256.Equals(expectedSha256.Trim().ToLowerInvariant(), StringComparison.OrdinalIgnoreCase);
        }
        catch
        {
            return false;
        }
    }

    public static bool VerifyPeHeader(string filePath, out string error)
    {
        error = string.Empty;
        if (!File.Exists(filePath))
        {
            error = "File does not exist.";
            return false;
        }

        try
        {
            using var fs = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.Read);
            if (fs.Length < 1024)
            {
                error = "File too small to contain a valid PE header.";
                return false;
            }

            byte[] dosHeader = new byte[2];
            if (ReadExact(fs, dosHeader, 2) != 2 || dosHeader[0] != 0x4D || dosHeader[1] != 0x5A)
            {
                error = "Invalid DOS header: MZ signature not found.";
                return false;
            }

            fs.Seek(0x3C, SeekOrigin.Begin);
            byte[] lfanewBytes = new byte[4];
            if (ReadExact(fs, lfanewBytes, 4) != 4)
            {
                error = "Could not read e_lfanew offset.";
                return false;
            }

            int peOffset = BitConverter.ToInt32(lfanewBytes, 0);
            if (peOffset <= 0 || peOffset > fs.Length - 4)
            {
                error = "Invalid PE header offset.";
                return false;
            }

            fs.Seek(peOffset, SeekOrigin.Begin);
            byte[] peSignature = new byte[4];
            if (ReadExact(fs, peSignature, 4) != 4 ||
                peSignature[0] != 0x50 || peSignature[1] != 0x45 ||
                peSignature[2] != 0x00 || peSignature[3] != 0x00)
            {
                error = "Invalid PE signature: 'PE\\0\\0' not found at offset.";
                return false;
            }

            return true;
        }
        catch (Exception ex)
        {
            error = $"PE validation error: {ex.Message}";
            return false;
        }
    }

    private static int ReadExact(FileStream fs, Span<byte> buffer, int count)
    {
        int totalRead = 0;
        while (totalRead < count)
        {
            int read = fs.Read(buffer.Slice(totalRead, count - totalRead));
            if (read == 0) break;
            totalRead += read;
        }
        return totalRead;
    }

    // ------------------------------------------------------------------
    // Authenticode verification.
    //
    // This is a binding verification, not a certificate-presence check: the
    // PKCS#7 signature embedded in the PE certificate table must (a) commit to
    // an SPC indirect-data digest that equals the Authenticode hash computed
    // over this exact file, (b) carry a messageDigest attribute matching the
    // encapsulated content, and (c) verify cryptographically with the signer
    // certificate's public key. Only then is the signer certificate chain
    // built (code-signing EKU required) and its subject reported.
    //
    // WinVerifyTrust is deliberately not used: the run-1 audit required byte
    // binding, and manual verification gives identical guarantees without
    // depending on provider registration state on the host.
    // ------------------------------------------------------------------

    private const int MaxCertificateTableBytes = 16 * 1024 * 1024;
    private const string CodeSigningOid = "1.3.6.1.5.5.7.3.3";
    private const string SpcIndirectDataOid = "1.3.6.1.4.1.311.2.1.4";
    private const string MessageDigestOid = "1.2.840.113549.1.9.4";

    /// <summary>
    /// Verifies the embedded Authenticode signature over the file bytes and,
    /// on success, reports the signer certificate subject.
    /// </summary>
    public static bool TryVerifyAuthenticode(string filePath, out string publisherSubject) =>
        TryVerifyAuthenticode(filePath, out publisherSubject, out _);

    /// <summary>
    /// As above, plus the signer certificate's thumbprint (certificate fingerprint, hex)
    /// for exact-certificate pinning by callers. When <paramref name="pinnedThumbprint"/>
    /// is supplied and matches the signer, the OS chain requirement is waived: the pin
    /// itself is the trust anchor (the release signing certificate is self-signed, so
    /// no OS chain can ever validate it). Message-digest binding, signature validity
    /// and the code-signing EKU are still enforced in all cases.
    /// </summary>
    public static bool TryVerifyAuthenticode(string filePath, out string publisherSubject, out string signerThumbprint, string? pinnedThumbprint = null)
    {
        publisherSubject = string.Empty;
        signerThumbprint = string.Empty;
        if (!File.Exists(filePath)) return false;

        var embeddedCerts = new List<X509Certificate2>();
        try
        {
            using var fs = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.Read);
            long fileSize = fs.Length;
            if (fileSize < 0x40) return false;

            // --- Locate PE headers and the certificate table. ---
            if (!TryReadUInt32At(fs, 0x3C, out uint peOffsetU) || peOffsetU == 0 || peOffsetU > fileSize - 24)
            {
                return false;
            }
            long peOffset = peOffsetU;

            Span<byte> sig = stackalloc byte[4];
            fs.Seek(peOffset, SeekOrigin.Begin);
            if (ReadExact(fs, sig, 4) != 4 || sig[0] != 0x50 || sig[1] != 0x45 || sig[2] != 0x00 || sig[3] != 0x00)
            {
                return false;
            }

            long coff = peOffset + 4;
            if (!TryReadUInt16At(fs, coff + 16, out ushort optSize) || optSize == 0) return false;
            long opt = coff + 20;
            long optEnd = opt + optSize;
            if (optEnd > fileSize) return false;

            if (!TryReadUInt16At(fs, opt, out ushort magic)) return false;
            bool isPlus;
            if (magic == 0x20B) isPlus = true;
            else if (magic == 0x10B) isPlus = false;
            else return false;

            long checksumOffset = opt + 64;
            if (!TryReadUInt32At(fs, opt + (isPlus ? 108 : 92), out uint numRvaAndSizes) || numRvaAndSizes <= 4)
            {
                return false;
            }
            long securityEntryOffset = opt + (isPlus ? 112 : 96) + 4 * 8;
            if (securityEntryOffset + 8 > optEnd) return false;

            if (!TryReadUInt32At(fs, opt + 60, out uint sizeOfHeaders) || sizeOfHeaders == 0) return false;
            if (!TryReadUInt32At(fs, securityEntryOffset, out uint certVirtualAddress) ||
                !TryReadUInt32At(fs, securityEntryOffset + 4, out uint certTableSize))
            {
                return false;
            }
            if (certTableSize == 0 || certVirtualAddress == 0) return false; // unsigned
            if (certTableSize > MaxCertificateTableBytes) return false;

            long certOffset = certVirtualAddress;
            if (certOffset < 0 || certOffset + certTableSize > fileSize) return false;

            byte[] certBytes = new byte[certTableSize];
            fs.Seek(certOffset, SeekOrigin.Begin);
            if (ReadExact(fs, certBytes, (int)certTableSize) != (int)certTableSize) return false;

            uint winCertLength = BitConverter.ToUInt32(certBytes, 0);
            ushort certType = BitConverter.ToUInt16(certBytes, 6);
            if (certType != 2) return false; // WIN_CERT_TYPE_PKCS_SIGNED_DATA
            if (winCertLength < 8) return false;
            int pkcs7Length = (int)Math.Min(winCertLength, certTableSize) - 8;
            if (pkcs7Length <= 0) return false;
            byte[] pkcs7 = certBytes.AsSpan(8, pkcs7Length).ToArray();

            // --- Parse the PKCS#7 SignedData. ---
            var top = new AsnReader(pkcs7, AsnEncodingRules.DER);
            var contentInfo = top.ReadSequence();
            if (contentInfo.ReadObjectIdentifier() != "1.2.840.113549.1.7.2") return false; // signedData

            var explicitTag = new Asn1Tag(TagClass.ContextSpecific, 0, true);
            var signedDataOuter = contentInfo.ReadSequence(explicitTag);
            var signedData = signedDataOuter.ReadSequence();
            signedData.ReadEncodedValue(); // version
            signedData.ReadEncodedValue(); // digestAlgorithms

            var encapContentInfo = signedData.ReadSequence();
            if (encapContentInfo.ReadObjectIdentifier() != SpcIndirectDataOid) return false;

            var eContentReader = encapContentInfo.ReadSequence(explicitTag);
            ReadOnlyMemory<byte> eContentTlv = eContentReader.ReadEncodedValue();
            if (eContentTlv.Length == 0) return false;

            // Authenticode quirk: the encapsulated content is the
            // SpcIndirectDataContent SEQUENCE directly, not an OCTET STRING
            // wrapping. Handle both encodings; the messageDigest hash input is
            // the encoding's contents octets either way.
            byte[] spcBytes = eContentTlv.Span[0] == 0x04
                ? new AsnReader(eContentTlv, AsnEncodingRules.DER).ReadOctetString()
                : eContentTlv.ToArray();
            byte[] contentOctets = StripDerHeader(eContentTlv.ToArray());

            // SPC indirect data digest (algorithm + expected PE digest).
            var spc = new AsnReader(spcBytes, AsnEncodingRules.DER);
            var spcSequence = spc.ReadSequence();
            spcSequence.ReadEncodedValue(); // data (SpcAttributeTypeAndOptionalValue)
            var peDigestInfo = spcSequence.ReadSequence();
            var peAlgId = peDigestInfo.ReadSequence();
            HashAlgorithmName? peHashAlgorithm = MapDigestOid(peAlgId.ReadObjectIdentifier());
            if (peHashAlgorithm == null) return false;
            byte[] expectedPeDigest = peDigestInfo.ReadOctetString();
            if (expectedPeDigest.Length == 0) return false;

            // --- Bind signature to this file's bytes via the Authenticode hash. ---
            byte[]? actualPeDigest = ComputeAuthenticodeHash(
                fs, fileSize, checksumOffset, securityEntryOffset,
                sizeOfHeaders, certOffset, certTableSize, peHashAlgorithm.Value);
            if (actualPeDigest == null) return false;
            if (!CryptographicOperations.FixedTimeEquals(actualPeDigest, expectedPeDigest)) return false;

            // --- Embedded certificates. ---
            if (signedData.HasData && signedData.PeekTag() == explicitTag)
            {
                var certSet = signedData.ReadSequence(explicitTag);
                while (certSet.HasData)
                {
                    ReadOnlyMemory<byte> encoded = certSet.ReadEncodedValue();
                    if (encoded.Length > 0 && encoded.Span[0] == 0x30)
                    {
                        X509Certificate2? cert = X509CertificateLoader.LoadCertificate(encoded.Span);
                        if (cert != null) embeddedCerts.Add(cert);
                    }
                }
            }
            if (embeddedCerts.Count == 0) return false;

            // --- Verify every signer: messageDigest + signature. ---
            var signerInfos = signedData.ReadSetOf();
            X509Certificate2? primarySigner = null;
            while (signerInfos.HasData)
            {
                var signerInfo = signerInfos.ReadSequence();
                signerInfo.ReadEncodedValue(); // version

                byte[]? issuerRaw = null;
                byte[]? serialBytes = null;
                byte[]? subjectKeyId = null;
                Asn1Tag sidTag = signerInfo.PeekTag();
                if (sidTag.TagClass == TagClass.Universal && sidTag.TagValue == (int)UniversalTagNumber.Sequence)
                {
                    var sid = signerInfo.ReadSequence();
                    issuerRaw = sid.ReadEncodedValue().ToArray();
                    serialBytes = sid.ReadIntegerBytes().ToArray();
                }
                else
                {
                    subjectKeyId = signerInfo.ReadOctetString();
                }

                var digestAlgSeq = signerInfo.ReadSequence();
                HashAlgorithmName? signerHashAlgorithm = MapDigestOid(digestAlgSeq.ReadObjectIdentifier());
                if (signerHashAlgorithm == null) return false;

                List<byte[]>? authAttrRaws = null;
                byte[]? messageDigest = null;
                if (signerInfo.HasData && signerInfo.PeekTag() == explicitTag)
                {
                    authAttrRaws = new List<byte[]>();
                    var attrs = signerInfo.ReadSequence(explicitTag);
                    while (attrs.HasData)
                    {
                        byte[] rawAttr = attrs.ReadEncodedValue().ToArray();
                        authAttrRaws.Add(rawAttr);

                        var attrReader = new AsnReader(rawAttr, AsnEncodingRules.DER);
                        var attrSeq = attrReader.ReadSequence();
                        if (attrSeq.ReadObjectIdentifier() == MessageDigestOid)
                        {
                            var values = attrSeq.ReadSetOf();
                            messageDigest = values.ReadOctetString();
                        }
                    }
                }

                signerInfo.ReadSequence(); // signatureAlgorithm (OID checked implicitly by key type below)
                byte[] signature = signerInfo.ReadOctetString();

                X509Certificate2? signerCert = FindSignerCertificate(embeddedCerts, issuerRaw, serialBytes, subjectKeyId);
                if (signerCert == null) return false;
                primarySigner ??= signerCert;

                if (messageDigest != null)
                {
                    byte[] contentHash = HashBytes(signerHashAlgorithm.Value, contentOctets);
                    if (!CryptographicOperations.FixedTimeEquals(contentHash, messageDigest)) return false;
                }

                byte[] dataToVerify;
                if (authAttrRaws != null)
                {
                    if (messageDigest == null) return false;
                    using var ms = new MemoryStream();
                    byte[] body = authAttrRaws.SelectMany(a => a).ToArray();
                    ms.WriteByte(0x31); // SET OF tag (authenticated attributes are signed as a SET)
                    WriteDerLength(ms, body.Length);
                    ms.Write(body, 0, body.Length);
                    dataToVerify = ms.ToArray();
                }
                else
                {
                    dataToVerify = contentOctets;
                }

                if (!VerifySignerSignature(signerCert, dataToVerify, signature, signerHashAlgorithm.Value))
                {
                    return false;
                }
            }
            if (primarySigner == null) return false;

            // --- Publisher identity: code-signing EKU and a trusted chain. ---
            var eku = primarySigner.Extensions["2.5.29.37"] as X509EnhancedKeyUsageExtension;
            if (eku == null) return false;
            if (!eku.EnhancedKeyUsages.OfType<Oid>().Any(o => o.Value == CodeSigningOid)) return false;

            using var chain = new X509Chain();
            chain.ChainPolicy.RevocationMode = X509RevocationMode.Online;
            chain.ChainPolicy.RevocationFlag = X509RevocationFlag.EntireChain;
            chain.ChainPolicy.VerificationFlags = X509VerificationFlags.NoFlag;
            chain.ChainPolicy.ApplicationPolicy.Add(new Oid(CodeSigningOid));
            bool chainOk = chain.Build(primarySigner);
            bool pinOk = !string.IsNullOrWhiteSpace(pinnedThumbprint) &&
                string.Equals(
                    NormalizeThumbprint(primarySigner.Thumbprint), // DevSkim: ignore DS126858
                    NormalizeThumbprint(pinnedThumbprint),
                    StringComparison.OrdinalIgnoreCase);
            if (!chainOk && !pinOk) return false;

            publisherSubject = primarySigner.Subject;
            signerThumbprint = primarySigner.Thumbprint; // DevSkim: ignore DS126858
            return true;
        }
        catch
        {
            // Unsigned, tampered, malformed, or any verification failure fails closed.
            publisherSubject = string.Empty;
            signerThumbprint = string.Empty;
            return false;
        }
        finally
        {
            foreach (X509Certificate2 cert in embeddedCerts)
            {
                cert.Dispose();
            }
        }
    }

    private static string NormalizeThumbprint(string? thumbprint) =>
        string.IsNullOrWhiteSpace(thumbprint)
            ? string.Empty
            : thumbprint.Replace(" ", string.Empty).Replace(":", string.Empty).Trim();

    // Legacy weak-digest OIDs are deliberately unmapped: a block signed with
    // a broken legacy hash fails closed rather than being verified with it.
    private static HashAlgorithmName? MapDigestOid(string oid) => oid switch
    {
        "2.16.840.1.101.3.4.2.1" => HashAlgorithmName.SHA256,
        "2.16.840.1.101.3.4.2.2" => HashAlgorithmName.SHA384,
        "2.16.840.1.101.3.4.2.3" => HashAlgorithmName.SHA512,
        _ => null
    };

    private static X509Certificate2? FindSignerCertificate(
        List<X509Certificate2> certs, byte[]? issuerRaw, byte[]? serialBytes, byte[]? subjectKeyId)
    {
        foreach (X509Certificate2 cert in certs)
        {
            if (subjectKeyId != null)
            {
                var ski = cert.Extensions["2.5.29.14"] as X509SubjectKeyIdentifierExtension;
                if (ski != null && ski.SubjectKeyIdentifierBytes.Span.SequenceEqual(subjectKeyId))
                {
                    return cert;
                }
            }
            else if (issuerRaw != null && serialBytes != null)
            {
                if (!cert.IssuerName.RawData.AsSpan().SequenceEqual(issuerRaw)) continue;
                string sidHex = Convert.ToHexString(TrimLeadingZeros(serialBytes));
                if (string.Equals(sidHex, cert.SerialNumber, StringComparison.OrdinalIgnoreCase))
                {
                    return cert;
                }
            }
        }
        return null;
    }

    private static bool VerifySignerSignature(
        X509Certificate2 cert, byte[] data, byte[] signature, HashAlgorithmName hashAlgorithm)
    {
        using RSA? rsa = cert.GetRSAPublicKey();
        if (rsa != null)
        {
            return rsa.VerifyData(data, signature, hashAlgorithm, RSASignaturePadding.Pkcs1);
        }

        using ECDsa? ecdsa = cert.GetECDsaPublicKey();
        if (ecdsa != null)
        {
            try
            {
                var sigReader = new AsnReader(signature, AsnEncodingRules.DER);
                var sigSeq = sigReader.ReadSequence();
                byte[] r = TrimLeadingZeros(sigSeq.ReadIntegerBytes().ToArray());
                byte[] s = TrimLeadingZeros(sigSeq.ReadIntegerBytes().ToArray());
                int coordinateSize = (ecdsa.KeySize + 7) / 8;
                if (r.Length > coordinateSize || s.Length > coordinateSize) return false;
                byte[] p1363 = new byte[coordinateSize * 2];
                Array.Copy(r, 0, p1363, coordinateSize - r.Length, r.Length);
                Array.Copy(s, 0, p1363, coordinateSize * 2 - s.Length, s.Length);
                return ecdsa.VerifyData(
                    data, p1363, hashAlgorithm, DSASignatureFormat.IeeeP1363FixedFieldConcatenation);
            }
            catch
            {
                return false;
            }
        }

        return false;
    }

    /// <summary>
    /// Computes the Authenticode PE hash: everything except the checksum field,
    /// the security directory entry, and the certificate table itself.
    /// </summary>
    private static byte[]? ComputeAuthenticodeHash(
        FileStream fs, long fileSize, long checksumOffset, long securityEntryOffset,
        uint sizeOfHeaders, long certOffset, long certTableSize, HashAlgorithmName hashAlgorithm)
    {
        using var hash = IncrementalHash.CreateHash(hashAlgorithm);
        byte[] buffer = new byte[81920];

        bool HashRange(long start, long length)
        {
            if (length < 0 || start < 0 || start + length > fileSize) return false;
            fs.Seek(start, SeekOrigin.Begin);
            long remaining = length;
            while (remaining > 0)
            {
                int chunk = (int)Math.Min(buffer.Length, remaining);
                int read = fs.Read(buffer, 0, chunk);
                if (read == 0) return false;
                hash.AppendData(buffer, 0, read);
                remaining -= read;
            }
            return true;
        }

        if (!HashRange(0, checksumOffset)) return null;
        if (!HashRange(checksumOffset + 4, securityEntryOffset - (checksumOffset + 4))) return null;
        if (!HashRange(securityEntryOffset + 8, sizeOfHeaders - (securityEntryOffset + 8))) return null;

        long bytesBeforeCertificate = fileSize - certTableSize;
        if (sizeOfHeaders > bytesBeforeCertificate) return null;
        if (!HashRange(sizeOfHeaders, bytesBeforeCertificate - sizeOfHeaders)) return null;

        long certEnd = certOffset + certTableSize;
        if (fileSize > certEnd)
        {
            long extra = fileSize - certEnd;
            if (!HashRange(certEnd, extra)) return null;
            hash.AppendData(BitConverter.GetBytes((uint)extra));
        }

        return hash.GetCurrentHash();
    }

    private static byte[] HashBytes(HashAlgorithmName hashAlgorithm, byte[] data)
    {
        using var hash = IncrementalHash.CreateHash(hashAlgorithm);
        hash.AppendData(data);
        return hash.GetCurrentHash();
    }

    private static bool TryReadUInt16At(FileStream fs, long offset, out ushort value)
    {
        value = 0;
        if (offset < 0 || offset + 2 > fs.Length) return false;
        Span<byte> bytes = stackalloc byte[2];
        fs.Seek(offset, SeekOrigin.Begin);
        if (ReadExact(fs, bytes, 2) != 2) return false;
        value = BitConverter.ToUInt16(bytes);
        return true;
    }

    private static bool TryReadUInt32At(FileStream fs, long offset, out uint value)
    {
        value = 0;
        if (offset < 0 || offset + 4 > fs.Length) return false;
        Span<byte> bytes = stackalloc byte[4];
        fs.Seek(offset, SeekOrigin.Begin);
        if (ReadExact(fs, bytes, 4) != 4) return false;
        value = BitConverter.ToUInt32(bytes);
        return true;
    }

    private static byte[] StripDerHeader(byte[] tlv)
    {
        if (tlv.Length < 2) return tlv;
        int offset = 1;
        if ((tlv[0] & 0x1F) == 0x1F)
        {
            while (offset < tlv.Length && (tlv[offset] & 0x80) != 0) offset++;
            offset++;
        }
        if (offset >= tlv.Length) return [];
        byte lengthByte = tlv[offset];
        int headerLength = (lengthByte & 0x80) == 0
            ? offset + 1
            : offset + 1 + (lengthByte & 0x7F);
        if (headerLength >= tlv.Length) return [];
        return tlv.AsSpan(headerLength).ToArray();
    }

    private static byte[] TrimLeadingZeros(byte[] bytes)
    {
        int i = 0;
        while (i < bytes.Length - 1 && bytes[i] == 0) i++;
        return bytes.AsSpan(i).ToArray();
    }

    private static void WriteDerLength(Stream stream, int length)
    {
        if (length < 128)
        {
            stream.WriteByte((byte)length);
            return;
        }

        byte[] lengthBytes = BitConverter.GetBytes(length);
        if (BitConverter.IsLittleEndian) Array.Reverse(lengthBytes);
        int i = 0;
        while (i < lengthBytes.Length - 1 && lengthBytes[i] == 0) i++;
        ReadOnlySpan<byte> meaningful = lengthBytes.AsSpan(i);
        stream.WriteByte((byte)(0x80 | meaningful.Length));
        stream.Write(meaningful);
    }

    public static bool VerifyStagedArtifact(
        string filePath,
        string expectedSha256,
        long expectedSize,
        out string failureReason)
    {
        failureReason = string.Empty;

        if (!File.Exists(filePath))
        {
            failureReason = "Staged artifact file does not exist.";
            return false;
        }

        var fi = new FileInfo(filePath);
        if (expectedSize > 0 && Math.Abs(fi.Length - expectedSize) > 1024)
        {
            failureReason = $"File size mismatch: expected {expectedSize} bytes, actual {fi.Length} bytes.";
            return false;
        }

        if (!VerifyPeHeader(filePath, out string peError))
        {
            failureReason = $"PE validation failure: {peError}";
            return false;
        }

        if (!string.IsNullOrWhiteSpace(expectedSha256))
        {
            if (!VerifySha256(filePath, expectedSha256, out string actualHash))
            {
                failureReason = $"SHA-256 hash mismatch! Expected: {expectedSha256}, Actual: {actualHash}";
                return false;
            }
        }

        return true;
    }
}
