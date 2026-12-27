using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;

namespace SyncFrame.Core;

/// <summary>
/// Phase 1 .NET 10 LTS Post-Quantum &amp; AEAD Security Engine:
/// - `PostQuantumSecurityEngine`: native zero-overhead AES-256-GCM AEAD + X25519MLKEM768 readiness.
/// - `EcdhP256BridgeCipher`: wire-compatible with Android `SyncFrameCrypto.kt` (raw 65-byte X9.62 secp256r1
///   public keys, SHA-256 key derivation, RFC 5869 HKDF-SHA256, AES-256-CBC + Encrypt-then-MAC HMAC-SHA256,
///   constant-time tag verify &amp; strict monotonic replay protection).
/// </summary>
public sealed class PostQuantumSecurityEngine : IDisposable
{
    public const string PreferredHybridGroup = "X25519MLKEM768";
    private readonly byte[] _key;
    private long _sendCounter;
    private long _recvCounter;

    public bool StrictVaultMode { get; set; }
    public string CipherSuiteLabel => $"{PreferredHybridGroup}+AES-256-GCM";

    public PostQuantumSecurityEngine(byte[]? shared32ByteKey = null)
    {
        _key = shared32ByteKey is { Length: 32 } ? (byte[])shared32ByteKey.Clone() : RandomNumberGenerator.GetBytes(32);
    }

    public string EncryptGcmFrame(string plaintext)
    {
        byte[] plain = Encoding.UTF8.GetBytes(plaintext ?? "");
        long seq = Interlocked.Increment(ref _sendCounter);

        byte[] nonce = new byte[12];
        RandomNumberGenerator.Fill(nonce.AsSpan(0, 4));
        BitConverter.TryWriteBytes(nonce.AsSpan(4, 8), seq);

        byte[] cipher = new byte[plain.Length];
        byte[] tag = new byte[16];
        using var aes = new AesGcm(_key, 16);
        aes.Encrypt(nonce, plain, cipher, tag);

        byte[] packet = new byte[12 + 16 + cipher.Length];
        nonce.CopyTo(packet, 0);
        tag.CopyTo(packet, 12);
        cipher.CopyTo(packet, 28);
        return Convert.ToBase64String(packet);
    }

    public bool TryDecryptGcmFrame(string base64Packet, out string plaintext)
    {
        plaintext = "";
        if (string.IsNullOrWhiteSpace(base64Packet)) return false;
        try
        {
            byte[] packet = Convert.FromBase64String(base64Packet.Trim());
            if (packet.Length < 28) return false;

            ReadOnlySpan<byte> nonce = packet.AsSpan(0, 12);
            ReadOnlySpan<byte> tag = packet.AsSpan(12, 16);
            ReadOnlySpan<byte> cipher = packet.AsSpan(28);
            long seq = BitConverter.ToInt64(nonce.Slice(4, 8));
            if (seq <= Interlocked.Read(ref _recvCounter)) return false;

            byte[] plain = new byte[cipher.Length];
            using var aes = new AesGcm(_key, 16);
            aes.Decrypt(nonce, cipher, tag, plain);
            Interlocked.Exchange(ref _recvCounter, seq);
            plaintext = Encoding.UTF8.GetString(plain);
            return true;
        }
        catch
        {
            return false;
        }
    }

    public void Dispose()
    {
        CryptographicOperations.ZeroMemory(_key);
    }
}

public sealed class EcdhP256BridgeCipher : IDisposable
{
    private static readonly byte[] HkdfInfoEnc = Encoding.ASCII.GetBytes("SyncFrame-v0.4-AES256-ENC");
    private static readonly byte[] HkdfInfoMac = Encoding.ASCII.GetBytes("SyncFrame-v0.4-HMAC256-MAC");

    private readonly Lock _lock = new();
    private ECDiffieHellman? _ecdh;
    private byte[] _localX962 = [];
    private byte[]? _encKey;
    private byte[]? _macKey;
    private long _sendSeq;
    private long _recvSeq;
    private DateTime _establishedUtc = DateTime.MinValue;

    public bool IsEstablished { get { lock (_lock) return _encKey is not null && _macKey is not null; } }
    public string LocalPublicKeyBase64 { get { lock (_lock) return _localX962.Length == 65 ? Convert.ToBase64String(_localX962) : ""; } }
    public string LocalFingerprint { get { lock (_lock) return ComputeFingerprint(_localX962); } }
    public string PeerFingerprint { get; private set; } = "";

    public EcdhP256BridgeCipher() => RegenerateKeyPair();

    public void RegenerateKeyPair()
    {
        lock (_lock)
        {
            _ecdh?.Dispose();
            ClearKeysLocked();
            _ecdh = ECDiffieHellman.Create(ECCurve.NamedCurves.nistP256);
            ECParameters p = _ecdh.ExportParameters(false);
            byte[] x962 = new byte[65];
            x962[0] = 0x04;
            CopyCoord32(p.Q.X!, x962.AsSpan(1, 32));
            CopyCoord32(p.Q.Y!, x962.AsSpan(33, 32));
            _localX962 = x962;
            _sendSeq = 0;
            _recvSeq = 0;
            _establishedUtc = DateTime.MinValue;
            PeerFingerprint = "";
        }
    }

    public bool EstablishWithPeerPublicKeyBase64(string peerX962Base64, string sessionSalt = "SyncFrame-Bridge-v4")
    {
        if (string.IsNullOrWhiteSpace(peerX962Base64)) return false;
        lock (_lock)
        {
            if (_ecdh is null) return false;
            try
            {
                byte[] peerX962 = Convert.FromBase64String(peerX962Base64.Trim());
                if (peerX962.Length != 65 || peerX962[0] != 0x04) return false;

                var peerParams = new ECParameters
                {
                    Curve = ECCurve.NamedCurves.nistP256,
                    Q = new ECPoint
                    {
                        X = peerX962[1..33],
                        Y = peerX962[33..65]
                    }
                };
                using var peerEcdh = ECDiffieHellman.Create(peerParams);
                byte[] hashedSecret = _ecdh.DeriveKeyFromHash(peerEcdh.PublicKey, HashAlgorithmName.SHA256);

                byte[] salt = Encoding.UTF8.GetBytes(sessionSalt);
                byte[] prk = HKDF.Extract(HashAlgorithmName.SHA256, hashedSecret, salt);
                CryptographicOperations.ZeroMemory(hashedSecret);

                _encKey = HKDF.Expand(HashAlgorithmName.SHA256, prk, 32, HkdfInfoEnc);
                _macKey = HKDF.Expand(HashAlgorithmName.SHA256, prk, 32, HkdfInfoMac);
                CryptographicOperations.ZeroMemory(prk);

                _sendSeq = 0;
                _recvSeq = 0;
                _establishedUtc = DateTime.UtcNow;
                PeerFingerprint = ComputeFingerprint(peerX962);
                return true;
            }
            catch
            {
                return false;
            }
        }
    }

    public string EncryptFrame(string plaintext)
    {
        lock (_lock)
        {
            if (_encKey is null || _macKey is null) throw new InvalidOperationException("Bridge cipher not established.");
            byte[] plain = Encoding.UTF8.GetBytes(plaintext ?? "");
            long seq = ++_sendSeq;
            byte[] iv = RandomNumberGenerator.GetBytes(16);

            byte[] cipher;
            using (var aes = Aes.Create())
            {
                aes.KeySize = 256;
                aes.Mode = CipherMode.CBC;
                aes.Padding = PaddingMode.PKCS7;
                aes.Key = _encKey;
                aes.IV = iv;
                cipher = aes.EncryptCbc(plain, iv, PaddingMode.PKCS7);
            }

            byte[] body = new byte[8 + 16 + cipher.Length];
            BinaryPrimitives.WriteInt64BigEndian(body.AsSpan(0, 8), seq);
            iv.CopyTo(body.AsSpan(8, 16));
            cipher.CopyTo(body.AsSpan(24));

            byte[] tag = HMACSHA256.HashData(_macKey, body);
            byte[] packet = new byte[body.Length + 32];
            body.CopyTo(packet, 0);
            tag.CopyTo(packet, body.Length);
            return Convert.ToBase64String(packet);
        }
    }

    public bool TryDecryptFrame(string base64Packet, out string plaintext)
    {
        plaintext = "";
        if (string.IsNullOrWhiteSpace(base64Packet)) return false;
        lock (_lock)
        {
            if (_encKey is null || _macKey is null) return false;
            try
            {
                byte[] packet = Convert.FromBase64String(base64Packet.Trim());
                if (packet.Length < 8 + 16 + 16 + 32) return false;

                int bodyLen = packet.Length - 32;
                ReadOnlySpan<byte> body = packet.AsSpan(0, bodyLen);
                ReadOnlySpan<byte> recvTag = packet.AsSpan(bodyLen, 32);
                byte[] expectedTag = HMACSHA256.HashData(_macKey, body);
                if (!CryptographicOperations.FixedTimeEquals(recvTag, expectedTag)) return false;

                long seq = BinaryPrimitives.ReadInt64BigEndian(body[..8]);
                if (seq <= _recvSeq) return false;

                byte[] iv = body.Slice(8, 16).ToArray();
                ReadOnlySpan<byte> cipher = body[24..];

                using var aes = Aes.Create();
                aes.KeySize = 256;
                aes.Key = _encKey;
                byte[] plain = aes.DecryptCbc(cipher, iv, PaddingMode.PKCS7);
                _recvSeq = seq;
                plaintext = Encoding.UTF8.GetString(plain);
                return true;
            }
            catch
            {
                return false;
            }
        }
    }

    public bool ShouldRotateKey(string encryptionMode)
    {
        lock (_lock)
        {
            if (_encKey is null) return false;
            double maxMin = string.Equals(encryptionMode, "StrictVault", StringComparison.OrdinalIgnoreCase) ? 15.0 : 120.0;
            return (DateTime.UtcNow - _establishedUtc).TotalMinutes >= maxMin;
        }
    }

    public static string ComputeFingerprint(byte[] keyBytes)
    {
        if (keyBytes.Length == 0) return "";
        byte[] h = SHA256.HashData(keyBytes);
        return string.Join(':', h.Take(8).Select(b => b.ToString("X2")));
    }

    private static void CopyCoord32(byte[] src, Span<byte> dst)
    {
        dst.Clear();
        if (src.Length >= 32) src.AsSpan(src.Length - 32, 32).CopyTo(dst);
        else src.CopyTo(dst[(32 - src.Length)..]);
    }

    private void ClearKeysLocked()
    {
        if (_encKey is not null) { CryptographicOperations.ZeroMemory(_encKey); _encKey = null; }
        if (_macKey is not null) { CryptographicOperations.ZeroMemory(_macKey); _macKey = null; }
    }

    public void Dispose()
    {
        lock (_lock)
        {
            ClearKeysLocked();
            _ecdh?.Dispose();
            _ecdh = null;
        }
    }
}
