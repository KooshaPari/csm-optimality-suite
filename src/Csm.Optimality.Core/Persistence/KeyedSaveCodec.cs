using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;

namespace Csm.Optimality.Core.Persistence
{
    public sealed class SaveDecodeException : Exception
    {
        public SaveDecodeException(string message) : base(message)
        {
        }

        public SaveDecodeException(string message, Exception innerException) : base(message, innerException)
        {
        }
    }

    public enum SaveReadMode
    {
        /// <summary>
        /// Production mode: skips unknown keys and unrecognized length-prefixed wire tags cleanly.
        /// Still rejects truncated streams, invalid headers, or SHA-256 integrity failures.
        /// </summary>
        LenientProduction = 0,

        /// <summary>
        /// Test/audit mode: throws SaveDecodeException on any unrecognized wire tag, type-tag mismatch, or unknown key.
        /// </summary>
        StrictTagMismatch = 1
    }

    public enum KeyedValueKind : byte
    {
        Int32 = 1,
        Int64 = 2,
        String = 3,
        Bool = 4,
        Bytes = 5
    }

    public readonly struct KeyedValue
    {
        public KeyedValueKind Kind { get; }
        public int Int32Value { get; }
        public long Int64Value { get; }
        public string? StringValue { get; }
        public bool BoolValue { get; }
        public byte[]? BytesValue { get; }

        private KeyedValue(
            KeyedValueKind kind,
            int int32Value,
            long int64Value,
            string? stringValue,
            bool boolValue,
            byte[]? bytesValue)
        {
            Kind = kind;
            Int32Value = int32Value;
            Int64Value = int64Value;
            StringValue = stringValue;
            BoolValue = boolValue;
            BytesValue = bytesValue;
        }

        public static KeyedValue FromInt32(int value)
            => new KeyedValue(KeyedValueKind.Int32, value, 0L, null, false, null);

        public static KeyedValue FromInt64(long value)
            => new KeyedValue(KeyedValueKind.Int64, 0, value, null, false, null);

        public static KeyedValue FromString(string value)
        {
            if (value == null) throw new ArgumentNullException(nameof(value));
            return new KeyedValue(KeyedValueKind.String, 0, 0L, value, false, null);
        }

        public static KeyedValue FromBool(bool value)
            => new KeyedValue(KeyedValueKind.Bool, 0, 0L, null, value, null);

        public static KeyedValue FromBytes(byte[] value)
        {
            if (value == null) throw new ArgumentNullException(nameof(value));
            byte[] copy = new byte[value.Length];
            Buffer.BlockCopy(value, 0, copy, 0, value.Length);
            return new KeyedValue(KeyedValueKind.Bytes, 0, 0L, null, false, copy);
        }
    }

    /// <summary>
    /// Sorted-key container holding versioned mod save state.
    /// Keys are stored in Ordinal order for byte-identical deterministic serialization.
    /// </summary>
    public sealed class KeyedSaveBlock
    {
        public const string VersionKey = "__csm_opt_save_version";
        public const int CurrentVersion = 1;

        private readonly SortedDictionary<string, KeyedValue> _entries =
            new SortedDictionary<string, KeyedValue>(StringComparer.Ordinal);

        public KeyedSaveBlock(int saveVersion = CurrentVersion)
        {
            if (saveVersion <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(saveVersion), "Save version must be positive.");
            }

            _entries[VersionKey] = KeyedValue.FromInt32(saveVersion);
        }

        public int SaveVersion
        {
            get
            {
                if (_entries.TryGetValue(VersionKey, out KeyedValue val) && val.Kind == KeyedValueKind.Int32)
                {
                    return val.Int32Value;
                }

                return CurrentVersion;
            }
        }

        public int Count => _entries.Count;

        public IReadOnlyDictionary<string, KeyedValue> Entries => _entries;

        public bool ContainsKey(string key)
        {
            if (key == null) throw new ArgumentNullException(nameof(key));
            return _entries.ContainsKey(key);
        }

        public void SetInt32(string key, int value)
        {
            ValidateKey(key);
            _entries[key] = KeyedValue.FromInt32(value);
        }

        public void SetInt64(string key, long value)
        {
            ValidateKey(key);
            _entries[key] = KeyedValue.FromInt64(value);
        }

        public void SetString(string key, string value)
        {
            ValidateKey(key);
            if (value == null) throw new ArgumentNullException(nameof(value));
            _entries[key] = KeyedValue.FromString(value);
        }

        public void SetBool(string key, bool value)
        {
            ValidateKey(key);
            _entries[key] = KeyedValue.FromBool(value);
        }

        public void SetBytes(string key, byte[] value)
        {
            ValidateKey(key);
            if (value == null) throw new ArgumentNullException(nameof(value));
            _entries[key] = KeyedValue.FromBytes(value);
        }

        public bool TryGetInt32(string key, out int value, SaveReadMode mode = SaveReadMode.LenientProduction)
        {
            ValidateKey(key);
            if (!_entries.TryGetValue(key, out KeyedValue entry))
            {
                value = 0;
                return false;
            }

            if (entry.Kind != KeyedValueKind.Int32)
            {
                if (mode == SaveReadMode.StrictTagMismatch)
                {
                    throw new SaveDecodeException(
                        $"Tag mismatch for key '{key}': expected Int32, found {entry.Kind}.");
                }

                value = 0;
                return false;
            }

            value = entry.Int32Value;
            return true;
        }

        public bool TryGetInt64(string key, out long value, SaveReadMode mode = SaveReadMode.LenientProduction)
        {
            ValidateKey(key);
            if (!_entries.TryGetValue(key, out KeyedValue entry))
            {
                value = 0L;
                return false;
            }

            if (entry.Kind != KeyedValueKind.Int64)
            {
                if (mode == SaveReadMode.StrictTagMismatch)
                {
                    throw new SaveDecodeException(
                        $"Tag mismatch for key '{key}': expected Int64, found {entry.Kind}.");
                }

                value = 0L;
                return false;
            }

            value = entry.Int64Value;
            return true;
        }

        public bool TryGetString(string key, out string value, SaveReadMode mode = SaveReadMode.LenientProduction)
        {
            ValidateKey(key);
            if (!_entries.TryGetValue(key, out KeyedValue entry))
            {
                value = string.Empty;
                return false;
            }

            if (entry.Kind != KeyedValueKind.String || entry.StringValue == null)
            {
                if (mode == SaveReadMode.StrictTagMismatch)
                {
                    throw new SaveDecodeException(
                        $"Tag mismatch for key '{key}': expected String, found {entry.Kind}.");
                }

                value = string.Empty;
                return false;
            }

            value = entry.StringValue;
            return true;
        }

        public bool TryGetBool(string key, out bool value, SaveReadMode mode = SaveReadMode.LenientProduction)
        {
            ValidateKey(key);
            if (!_entries.TryGetValue(key, out KeyedValue entry))
            {
                value = false;
                return false;
            }

            if (entry.Kind != KeyedValueKind.Bool)
            {
                if (mode == SaveReadMode.StrictTagMismatch)
                {
                    throw new SaveDecodeException(
                        $"Tag mismatch for key '{key}': expected Bool, found {entry.Kind}.");
                }

                value = false;
                return false;
            }

            value = entry.BoolValue;
            return true;
        }

        public bool TryGetBytes(string key, out byte[] value, SaveReadMode mode = SaveReadMode.LenientProduction)
        {
            ValidateKey(key);
            if (!_entries.TryGetValue(key, out KeyedValue entry))
            {
                value = Array.Empty<byte>();
                return false;
            }

            if (entry.Kind != KeyedValueKind.Bytes || entry.BytesValue == null)
            {
                if (mode == SaveReadMode.StrictTagMismatch)
                {
                    throw new SaveDecodeException(
                        $"Tag mismatch for key '{key}': expected Bytes, found {entry.Kind}.");
                }

                value = Array.Empty<byte>();
                return false;
            }

            byte[] copy = new byte[entry.BytesValue.Length];
            Buffer.BlockCopy(entry.BytesValue, 0, copy, 0, entry.BytesValue.Length);
            value = copy;
            return true;
        }

        /// <summary>
        /// Validates that every key in the block belongs to knownKeys (or matches a known prefix).
        /// In LenientProduction mode, unknown keys are silently ignored; in StrictTagMismatch mode, throws SaveDecodeException.
        /// </summary>
        public void ValidateKnownKeys(
            ISet<string> knownExactKeys,
            IReadOnlyList<string>? knownPrefixes,
            SaveReadMode mode)
        {
            if (mode != SaveReadMode.StrictTagMismatch)
            {
                return;
            }

            foreach (string key in _entries.Keys)
            {
                if (string.Equals(key, VersionKey, StringComparison.Ordinal))
                {
                    continue;
                }

                if (knownExactKeys.Contains(key))
                {
                    continue;
                }

                bool prefixMatched = false;
                if (knownPrefixes != null)
                {
                    for (int i = 0; i < knownPrefixes.Count; i++)
                    {
                        if (key.StartsWith(knownPrefixes[i], StringComparison.Ordinal))
                        {
                            prefixMatched = true;
                            break;
                        }
                    }
                }

                if (!prefixMatched)
                {
                    throw new SaveDecodeException($"Unknown save key encountered in strict mode: '{key}'.");
                }
            }
        }

        internal void SetRaw(string key, KeyedValue value)
        {
            _entries[key] = value;
        }

        private static void ValidateKey(string key)
        {
            if (string.IsNullOrEmpty(key))
            {
                throw new ArgumentException("Save key must not be null or empty.", nameof(key));
            }
        }
    }

    /// <summary>
    /// Deterministic sorted-key binary save codec with embedded SHA-256 integrity verification.
    /// Zero external dependencies; pure BCL for net8.0 and netstandard2.1.
    /// </summary>
    public static class KeyedSaveCodec
    {
        private static readonly byte[] MagicHeader = new byte[] { 0x43, 0x53, 0x4D, 0x4F }; // "CSMO"
        private const ushort WireEnvelopeVersion = 1;
        private const int Sha256Length = 32;
        private static readonly UTF8Encoding StrictUtf8 = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

        public static byte[] Encode(KeyedSaveBlock block)
        {
            if (block == null) throw new ArgumentNullException(nameof(block));

            using (var payloadStream = new MemoryStream())
            {
                using (var writer = new BinaryWriter(payloadStream, StrictUtf8, leaveOpen: true))
                {
                    writer.Write(MagicHeader);
                    writer.Write(WireEnvelopeVersion);

                    // Ensure version key is always emitted deterministically
                    bool hasVersion = block.ContainsKey(KeyedSaveBlock.VersionKey);
                    int totalEntries = hasVersion ? block.Count : block.Count + 1;
                    writer.Write(totalEntries);

                    if (!hasVersion)
                    {
                        WriteEntry(writer, KeyedSaveBlock.VersionKey, KeyedValue.FromInt32(KeyedSaveBlock.CurrentVersion));
                    }

                    // Entries are already sorted by StringComparer.Ordinal inside SortedDictionary
                    foreach (KeyValuePair<string, KeyedValue> kv in block.Entries)
                    {
                        WriteEntry(writer, kv.Key, kv.Value);
                    }

                    writer.Flush();
                }

                byte[] bodyBytes = payloadStream.ToArray();
                byte[] hash = ComputeSha256Bytes(bodyBytes);

                byte[] output = new byte[bodyBytes.Length + Sha256Length];
                Buffer.BlockCopy(bodyBytes, 0, output, 0, bodyBytes.Length);
                Buffer.BlockCopy(hash, 0, output, bodyBytes.Length, Sha256Length);
                return output;
            }
        }

        public static KeyedSaveBlock Decode(byte[] data, SaveReadMode mode = SaveReadMode.LenientProduction)
        {
            if (data == null) throw new ArgumentNullException(nameof(data));

            const int minLength = 4 + 2 + 4 + Sha256Length;
            if (data.Length < minLength)
            {
                throw new SaveDecodeException($"Save payload too short ({data.Length} bytes).");
            }

            int bodyLength = data.Length - Sha256Length;
            byte[] expectedHash = ComputeSha256Bytes(data, 0, bodyLength);
            for (int i = 0; i < Sha256Length; i++)
            {
                if (data[bodyLength + i] != expectedHash[i])
                {
                    throw new SaveDecodeException("Save payload SHA-256 integrity verification failed.");
                }
            }

            try
            {
                using (var stream = new MemoryStream(data, 0, bodyLength, writable: false))
                using (var reader = new BinaryReader(stream, StrictUtf8, leaveOpen: false))
                {
                    byte[] magic = reader.ReadBytes(4);
                    if (magic.Length != 4 ||
                        magic[0] != MagicHeader[0] ||
                        magic[1] != MagicHeader[1] ||
                        magic[2] != MagicHeader[2] ||
                        magic[3] != MagicHeader[3])
                    {
                        throw new SaveDecodeException("Invalid save payload magic header.");
                    }

                    ushort envelopeVersion = reader.ReadUInt16();
                    if (envelopeVersion != WireEnvelopeVersion)
                    {
                        throw new SaveDecodeException($"Unsupported wire envelope version: {envelopeVersion}.");
                    }

                    int entryCount = reader.ReadInt32();
                    if (entryCount < 0 || entryCount > 100_000)
                    {
                        throw new SaveDecodeException($"Invalid entry count: {entryCount}.");
                    }

                    var block = new KeyedSaveBlock();
                    bool foundVersionKey = false;

                    for (int i = 0; i < entryCount; i++)
                    {
                        int keyLen = reader.ReadInt32();
                        if (keyLen <= 0 || keyLen > 4096 || stream.Position + keyLen > bodyLength)
                        {
                            throw new SaveDecodeException($"Invalid key length at entry {i}: {keyLen}.");
                        }

                        byte[] keyBytes = reader.ReadBytes(keyLen);
                        string key = StrictUtf8.GetString(keyBytes);

                        byte rawKind = reader.ReadByte();
                        int payloadLen = reader.ReadInt32();
                        if (payloadLen < 0 || stream.Position + payloadLen > bodyLength)
                        {
                            throw new SaveDecodeException($"Invalid payload length for key '{key}': {payloadLen}.");
                        }

                        byte[] valueBytes = reader.ReadBytes(payloadLen);
                        if (valueBytes.Length != payloadLen)
                        {
                            throw new SaveDecodeException($"Truncated value payload for key '{key}'.");
                        }

                        switch ((KeyedValueKind)rawKind)
                        {
                            case KeyedValueKind.Int32:
                                if (payloadLen != 4)
                                {
                                    throw new SaveDecodeException($"Invalid Int32 length ({payloadLen}) for key '{key}'.");
                                }

                                int i32 = ReadLittleEndianInt32(valueBytes);
                                block.SetRaw(key, KeyedValue.FromInt32(i32));
                                if (string.Equals(key, KeyedSaveBlock.VersionKey, StringComparison.Ordinal))
                                {
                                    foundVersionKey = true;
                                }

                                break;

                            case KeyedValueKind.Int64:
                                if (payloadLen != 8)
                                {
                                    throw new SaveDecodeException($"Invalid Int64 length ({payloadLen}) for key '{key}'.");
                                }

                                block.SetRaw(key, KeyedValue.FromInt64(ReadLittleEndianInt64(valueBytes)));
                                break;

                            case KeyedValueKind.String:
                                block.SetRaw(key, KeyedValue.FromString(StrictUtf8.GetString(valueBytes)));
                                break;

                            case KeyedValueKind.Bool:
                                if (payloadLen != 1 || (valueBytes[0] != 0 && valueBytes[0] != 1))
                                {
                                    throw new SaveDecodeException($"Invalid Bool payload for key '{key}'.");
                                }

                                block.SetRaw(key, KeyedValue.FromBool(valueBytes[0] == 1));
                                break;

                            case KeyedValueKind.Bytes:
                                block.SetRaw(key, KeyedValue.FromBytes(valueBytes));
                                break;

                            default:
                                if (mode == SaveReadMode.StrictTagMismatch)
                                {
                                    throw new SaveDecodeException(
                                        $"Unrecognized wire value kind tag 0x{rawKind:X2} for key '{key}'.");
                                }

                                // LenientProduction: safely skip unknown future wire tag (already advanced stream)
                                break;
                        }
                    }

                    if (stream.Position != bodyLength)
                    {
                        throw new SaveDecodeException("Unexpected trailing bytes inside save body.");
                    }

                    if (!foundVersionKey)
                    {
                        throw new SaveDecodeException(
                            $"Missing required version key '{KeyedSaveBlock.VersionKey}'.");
                    }

                    return block;
                }
            }
            catch (SaveDecodeException)
            {
                throw;
            }
            catch (Exception ex)
            {
                throw new SaveDecodeException("Failed to decode keyed save payload.", ex);
            }
        }

        public static string EncodeBase64(KeyedSaveBlock block)
        {
            return Convert.ToBase64String(Encode(block));
        }

        public static KeyedSaveBlock DecodeBase64(string base64, SaveReadMode mode = SaveReadMode.LenientProduction)
        {
            if (string.IsNullOrWhiteSpace(base64))
            {
                throw new SaveDecodeException("Base64 save string is null or empty.");
            }

            try
            {
                byte[] bytes = Convert.FromBase64String(base64);
                return Decode(bytes, mode);
            }
            catch (FormatException ex)
            {
                throw new SaveDecodeException("Invalid Base64 save string.", ex);
            }
        }

        public static string ComputeSha256Hex(byte[] data)
        {
            if (data == null) throw new ArgumentNullException(nameof(data));
            byte[] hash = ComputeSha256Bytes(data);
            return ToLowerHex(hash);
        }

        public static string ComputeBlockSha256Hex(KeyedSaveBlock block)
        {
            if (block == null) throw new ArgumentNullException(nameof(block));
            return ComputeSha256Hex(Encode(block));
        }

        /// <summary>
        /// Re-seals a raw encoded save payload with a valid SHA-256 footer after low-level byte mutation.
        /// Intended for deterministic codec/wire-format testing.
        /// </summary>
        public static byte[] ResealSha256Footer(byte[] payloadWithFooter)
        {
            if (payloadWithFooter == null) throw new ArgumentNullException(nameof(payloadWithFooter));
            if (payloadWithFooter.Length < Sha256Length)
            {
                throw new ArgumentException("Payload shorter than SHA-256 footer.", nameof(payloadWithFooter));
            }

            byte[] copy = new byte[payloadWithFooter.Length];
            Buffer.BlockCopy(payloadWithFooter, 0, copy, 0, payloadWithFooter.Length);
            int bodyLength = copy.Length - Sha256Length;
            byte[] hash = ComputeSha256Bytes(copy, 0, bodyLength);
            Buffer.BlockCopy(hash, 0, copy, bodyLength, Sha256Length);
            return copy;
        }

        private static void WriteEntry(BinaryWriter writer, string key, KeyedValue value)
        {
            byte[] keyBytes = StrictUtf8.GetBytes(key);
            writer.Write(keyBytes.Length);
            writer.Write(keyBytes);
            writer.Write((byte)value.Kind);

            switch (value.Kind)
            {
                case KeyedValueKind.Int32:
                    writer.Write(4);
                    WriteLittleEndianInt32(writer, value.Int32Value);
                    break;

                case KeyedValueKind.Int64:
                    writer.Write(8);
                    WriteLittleEndianInt64(writer, value.Int64Value);
                    break;

                case KeyedValueKind.String:
                    byte[] strBytes = StrictUtf8.GetBytes(value.StringValue ?? string.Empty);
                    writer.Write(strBytes.Length);
                    writer.Write(strBytes);
                    break;

                case KeyedValueKind.Bool:
                    writer.Write(1);
                    writer.Write((byte)(value.BoolValue ? 1 : 0));
                    break;

                case KeyedValueKind.Bytes:
                    byte[] raw = value.BytesValue ?? Array.Empty<byte>();
                    writer.Write(raw.Length);
                    writer.Write(raw);
                    break;

                default:
                    throw new SaveDecodeException($"Cannot encode unsupported KeyedValueKind: {value.Kind}.");
            }
        }

        private static byte[] ComputeSha256Bytes(byte[] data)
        {
            return ComputeSha256Bytes(data, 0, data.Length);
        }

        private static byte[] ComputeSha256Bytes(byte[] data, int offset, int count)
        {
            using (SHA256 sha = SHA256.Create())
            {
                return sha.ComputeHash(data, offset, count);
            }
        }

        private static string ToLowerHex(byte[] bytes)
        {
            const string hexChars = "0123456789abcdef";
            char[] chars = new char[bytes.Length * 2];
            for (int i = 0; i < bytes.Length; i++)
            {
                byte b = bytes[i];
                chars[i * 2] = hexChars[b >> 4];
                chars[(i * 2) + 1] = hexChars[b & 0x0F];
            }

            return new string(chars);
        }

        private static void WriteLittleEndianInt32(BinaryWriter writer, int value)
        {
            writer.Write((byte)(value & 0xFF));
            writer.Write((byte)((value >> 8) & 0xFF));
            writer.Write((byte)((value >> 16) & 0xFF));
            writer.Write((byte)((value >> 24) & 0xFF));
        }

        private static void WriteLittleEndianInt64(BinaryWriter writer, long value)
        {
            for (int i = 0; i < 8; i++)
            {
                writer.Write((byte)((value >> (i * 8)) & 0xFF));
            }
        }

        private static int ReadLittleEndianInt32(byte[] b)
        {
            return b[0] | (b[1] << 8) | (b[2] << 16) | (b[3] << 24);
        }

        private static long ReadLittleEndianInt64(byte[] b)
        {
            long result = 0;
            for (int i = 0; i < 8; i++)
            {
                result |= ((long)b[i]) << (i * 8);
            }

            return result;
        }
    }
}
