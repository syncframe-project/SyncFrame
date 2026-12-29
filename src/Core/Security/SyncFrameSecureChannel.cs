using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;

namespace SyncFrame.Core.Security
{
    public sealed class SyncFrameSecureChannel : IDisposable
    {
        private static readonly byte[] CngEccPublicMagicP256 = new byte[] { 0x45, 0x43, 0x4B, 0x31, 0x20, 0x00, 0x00, 0x00 };
        private static readonly byte[] HkdfInfoEnc = Encoding.ASCII.GetBytes("SyncFrame-v0.4-AES256-ENC");
        private static readonly byte[] HkdfInfoMac = Encoding.ASCII.GetBytes("SyncFrame-v0.4-HMAC256-MAC");

        private readonly object _cryptoLock = new object();
        private ECDiffieHellmanCng _ecdh;
        private byte[] _localX962Pub;
        private byte[] _encKey;
        private byte[] _macKey;
        private long _sendSeq = 0;
        private long _recvSeq = 0;
        private DateTime _establishedUtc = DateTime.MinValue;
        private string _peerFingerprint = "";
        private string _sixDigitSas = "";

        public bool IsEstablished { get { return _encKey != null && _macKey != null; } }
        public string LocalPublicKeyBase64 { get { return _localX962Pub != null ? Convert.ToBase64String(_localX962Pub) : ""; } }
        public string LocalFingerprint { get { return ComputeFingerprint(_localX962Pub); } }
        public string PeerFingerprint { get { return _peerFingerprint; } }
        public string SixDigitSas { get { return _sixDigitSas; } }
        public DateTime EstablishedUtc { get { return _establishedUtc; } }

        public SyncFrameSecureChannel()
        {
            RegenerateKeyPair();
        }

        public void RegenerateKeyPair()
        {
            lock (_cryptoLock)
            {
            if (_ecdh != null) { try { _ecdh.Dispose(); } catch { } }
            _ecdh = new ECDiffieHellmanCng(256);
            _ecdh.KeyDerivationFunction = ECDiffieHellmanKeyDerivationFunction.Hash;
            _ecdh.HashAlgorithm = CngAlgorithm.Sha256;

            byte[] cngBlob = _ecdh.PublicKey.ToByteArray();
            byte[] x962 = new byte[65];
            x962[0] = 0x04;
            Buffer.BlockCopy(cngBlob, 8, x962, 1, 64);
            _localX962Pub = x962;
            _encKey = null;
            _macKey = null;
            _sendSeq = 0;
            _recvSeq = 0;
            _establishedUtc = DateTime.MinValue;
            }
        }

        public bool EstablishWithPeerPublicKeyBase64(string peerX962Base64, string sessionSalt = "SyncFrame-Bridge-v4")
        {
            lock (_cryptoLock)
            {
            if (string.IsNullOrWhiteSpace(peerX962Base64)) return false;
            try
            {
                byte[] peerX962 = Convert.FromBase64String(peerX962Base64.Trim());
                if (peerX962.Length != 65 || peerX962[0] != 0x04) return false;

                byte[] peerCngBlob = new byte[72];
                Buffer.BlockCopy(CngEccPublicMagicP256, 0, peerCngBlob, 0, 8);
                Buffer.BlockCopy(peerX962, 1, peerCngBlob, 8, 64);

                byte[] sharedKeyMaterial;
                using (CngKey peerCngKey = CngKey.Import(peerCngBlob, CngKeyBlobFormat.EccPublicBlob))
                {
                    sharedKeyMaterial = _ecdh.DeriveKeyMaterial(peerCngKey);
                }

                byte[] saltBytes = Encoding.UTF8.GetBytes(sessionSalt ?? "SyncFrame-Bridge-v4");
                byte[] ek, mk;
                DeriveSessionKeys(sharedKeyMaterial, saltBytes, out ek, out mk);
                Array.Clear(sharedKeyMaterial, 0, sharedKeyMaterial.Length);

                _encKey = ek;
                _macKey = mk;
                _sendSeq = 0;
                _recvSeq = 0;
                _establishedUtc = DateTime.UtcNow;
                _peerFingerprint = ComputeFingerprint(peerX962);
                _sixDigitSas = ComputeSixDigitSas(LocalFingerprint, _peerFingerprint);
                return true;
            }
            catch
            {
                return false;
            }
            }
        }

        public static void DeriveSessionKeys(byte[] sharedSecret, byte[] salt, out byte[] encKey, out byte[] macKey)
        {
            byte[] prk;
            using (HMACSHA256 extract = new HMACSHA256(salt ?? new byte[32]))
            {
                prk = extract.ComputeHash(sharedSecret);
            }
            encKey = HkdfExpand(prk, HkdfInfoEnc, 32);
            macKey = HkdfExpand(prk, HkdfInfoMac, 32);
            Array.Clear(prk, 0, prk.Length);
        }

        private static byte[] HkdfExpand(byte[] prk, byte[] info, int len)
        {
            byte[] okm = new byte[len];
            byte[] prev = new byte[0];
            int copied = 0;
            byte counter = 1;
            using (HMACSHA256 hmac = new HMACSHA256(prk))
            {
                while (copied < len)
                {
                    byte[] input = new byte[prev.Length + info.Length + 1];
                    if (prev.Length > 0) Buffer.BlockCopy(prev, 0, input, 0, prev.Length);
                    Buffer.BlockCopy(info, 0, input, prev.Length, info.Length);
                    input[input.Length - 1] = counter++;
                    prev = hmac.ComputeHash(input);
                    int take = Math.Min(prev.Length, len - copied);
                    Buffer.BlockCopy(prev, 0, okm, copied, take);
                    copied += take;
                }
            }
            return okm;
        }

        public string EncryptFrame(string plaintext)
        {
            lock (_cryptoLock)
            {
            if (!IsEstablished) throw new InvalidOperationException("Secure channel not established.");
            byte[] plainBytes = Encoding.UTF8.GetBytes(plaintext ?? "");
            long seq = ++_sendSeq;
            byte[] iv = new byte[16];
            using (RNGCryptoServiceProvider rng = new RNGCryptoServiceProvider()) { rng.GetBytes(iv); }

            byte[] cipher;
            using (Aes aes = Aes.Create())
            {
                aes.KeySize = 256;
                aes.Mode = CipherMode.CBC;
                aes.Padding = PaddingMode.PKCS7;
                aes.Key = _encKey;
                aes.IV = iv;
                using (ICryptoTransform enc = aes.CreateEncryptor())
                {
                    cipher = enc.TransformFinalBlock(plainBytes, 0, plainBytes.Length);
                }
            }

            byte[] body = new byte[8 + 16 + cipher.Length];
            WriteBE64(body, 0, seq);
            Buffer.BlockCopy(iv, 0, body, 8, 16);
            Buffer.BlockCopy(cipher, 0, body, 24, cipher.Length);

            byte[] tag;
            using (HMACSHA256 hmac = new HMACSHA256(_macKey))
            {
                tag = hmac.ComputeHash(body);
            }

            byte[] packet = new byte[body.Length + 32];
            Buffer.BlockCopy(body, 0, packet, 0, body.Length);
            Buffer.BlockCopy(tag, 0, packet, body.Length, 32);
            return Convert.ToBase64String(packet);
            }
        }

        public bool TryDecryptFrame(string base64Packet, out string plaintext)
        {
            lock (_cryptoLock)
            {
            plaintext = "";
            if (!IsEstablished || string.IsNullOrWhiteSpace(base64Packet)) return false;
            try
            {
                byte[] packet = Convert.FromBase64String(base64Packet.Trim());
                if (packet.Length < 8 + 16 + 16 + 32) return false;

                int bodyLen = packet.Length - 32;
                byte[] expectedTag;
                using (HMACSHA256 hmac = new HMACSHA256(_macKey))
                {
                    expectedTag = hmac.ComputeHash(packet, 0, bodyLen);
                }

                int diff = 0;
                for (int i = 0; i < 32; i++) diff |= (packet[bodyLen + i] ^ expectedTag[i]);
                if (diff != 0) return false;

                long seq = ReadBE64(packet, 0);
                if (seq <= _recvSeq) return false;

                byte[] iv = new byte[16];
                Buffer.BlockCopy(packet, 8, iv, 0, 16);
                int cipherLen = bodyLen - 24;

                byte[] plainBytes;
                using (Aes aes = Aes.Create())
                {
                    aes.KeySize = 256;
                    aes.Mode = CipherMode.CBC;
                    aes.Padding = PaddingMode.PKCS7;
                    aes.Key = _encKey;
                    aes.IV = iv;
                    using (ICryptoTransform dec = aes.CreateDecryptor())
                    {
                        plainBytes = dec.TransformFinalBlock(packet, 24, cipherLen);
                    }
                }
                _recvSeq = seq;
                plaintext = Encoding.UTF8.GetString(plainBytes);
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
            if (!IsEstablished) return false;
            double maxMinutes = string.Equals(encryptionMode, "StrictVault", StringComparison.OrdinalIgnoreCase) ? 15.0 : 120.0;
            return (DateTime.UtcNow - _establishedUtc).TotalMinutes >= maxMinutes;
        }

        public static string ComputeSixDigitSas(string fpA, string fpB)
        {
            string[] ordered = new string[] { fpA ?? "", fpB ?? "" };
            Array.Sort(ordered, StringComparer.Ordinal);
            using (SHA256 sha = SHA256.Create())
            {
                byte[] h = sha.ComputeHash(Encoding.UTF8.GetBytes(ordered[0] + "|" + ordered[1] + "|SyncFrame-SAS-v2"));
                uint val = BitConverter.ToUInt32(h, 0) % 1000000u;
                return val.ToString("D6");
            }
        }

        public static string ComputeFingerprint(byte[] keyBytes)
        {
            if (keyBytes == null || keyBytes.Length == 0) return "";
            using (SHA256 sha = SHA256.Create())
            {
                byte[] h = sha.ComputeHash(keyBytes);
                StringBuilder sb = new StringBuilder();
                for (int i = 0; i < 8; i++)
                {
                    if (i > 0) sb.Append(':');
                    sb.Append(h[i].ToString("X2"));
                }
                return sb.ToString();
            }
        }

        private static void WriteBE64(byte[] buf, int off, long val)
        {
            for (int i = 0; i < 8; i++) buf[off + i] = (byte)((val >> ((7 - i) * 8)) & 0xFF);
        }

        private static long ReadBE64(byte[] buf, int off)
        {
            long v = 0;
            for (int i = 0; i < 8; i++) v = (v << 8) | buf[off + i];
            return v;
        }

        public void Dispose()
        {
            lock (_cryptoLock)
            {
            if (_encKey != null) { Array.Clear(_encKey, 0, _encKey.Length); _encKey = null; }
            if (_macKey != null) { Array.Clear(_macKey, 0, _macKey.Length); _macKey = null; }
            if (_ecdh != null) { try { _ecdh.Dispose(); } catch { } _ecdh = null; }
            }
        }
    }
}
