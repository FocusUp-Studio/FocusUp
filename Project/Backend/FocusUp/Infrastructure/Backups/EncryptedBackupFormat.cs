using System.Buffers.Binary;
using System.Security.Cryptography;

namespace FocusUp.Infrastructure.Backups;

/// <summary>
/// Versioned streaming AES-256-GCM container. HKDF-SHA256 derives an independent
/// encryption key from the operator key and a randomly generated per-file salt.
/// Each chunk uses a distinct counter nonce and authenticates the entire header
/// (including total size and UTC capture time) and its implicit chunk index.
/// </summary>
internal static class EncryptedBackupFormat
{
    private static ReadOnlySpan<byte> Magic => "FUBAK001"u8;
    private static ReadOnlySpan<byte> Context => "FocusUp SQLite backup v1"u8;
    private const int ChunkSize = 1024 * 1024;
    private const int TagSize = 16;
    private const int HeaderSize = 40;
    private const int SaltOffset = 8;
    private const int SaltSize = 16;
    private const int LengthOffset = 24;
    private const int TimeOffset = 32;

    public static void Encrypt(string sourceFile, string encryptedFile, byte[] masterKey,
        DateTimeOffset timestamp, CancellationToken cancellationToken = default)
    {
        using var input = File.OpenRead(sourceFile);
        using var output = PrivateBackupFiles.NewFile(encryptedFile);
        var header = CreateHeader(input.Length, timestamp);
        output.Write(header);
        Transform(input, output, masterKey, header, input.Length, encrypt: true, cancellationToken);
        if (input.ReadByte() != -1)
            throw new InvalidDataException("Backup snapshot changed during encryption.");
        output.Flush(flushToDisk: true);
    }

    public static DateTimeOffset Decrypt(string encryptedFile, string targetFile, byte[] masterKey,
        CancellationToken cancellationToken = default)
    {
        using var input = File.OpenRead(encryptedFile);
        var header = new byte[HeaderSize];
        input.ReadExactly(header);
        if (!header.AsSpan(0, Magic.Length).SequenceEqual(Magic))
            throw new InvalidDataException("Unknown backup format.");
        var length = BinaryPrimitives.ReadInt64BigEndian(header.AsSpan(LengthOffset));
        if (length <= 0)
            throw new InvalidDataException("Invalid backup size.");

        // Check exact encrypted physical length before creating any plaintext file.
        var chunks = (length - 1) / ChunkSize + 1;
        if (chunks > (long.MaxValue - HeaderSize - length) / TagSize
            || HeaderSize + length + chunks * TagSize != input.Length)
            throw new InvalidDataException("Incomplete or invalid encrypted backup.");

        using var output = PrivateBackupFiles.NewFile(targetFile);
        Transform(input, output, masterKey, header, length, encrypt: false, cancellationToken);
        if (input.ReadByte() != -1)
            throw new InvalidDataException("Unexpected data after backup.");
        output.Flush(flushToDisk: true);
        return new DateTimeOffset(BinaryPrimitives.ReadInt64BigEndian(header.AsSpan(TimeOffset)), TimeSpan.Zero);
    }

    private static byte[] CreateHeader(long length, DateTimeOffset timestamp)
    {
        if (length <= 0)
            throw new InvalidDataException("Cannot encrypt an empty snapshot.");
        var bytes = new byte[HeaderSize];
        Magic.CopyTo(bytes);
        RandomNumberGenerator.Fill(bytes.AsSpan(SaltOffset, SaltSize));
        BinaryPrimitives.WriteInt64BigEndian(bytes.AsSpan(LengthOffset), length);
        BinaryPrimitives.WriteInt64BigEndian(bytes.AsSpan(TimeOffset), timestamp.UtcTicks);
        return bytes;
    }

    private static void Transform(Stream input, Stream output, byte[] masterKey, byte[] header,
        long length, bool encrypt, CancellationToken token)
    {
        var key = HKDF.DeriveKey(HashAlgorithmName.SHA256, masterKey, 32,
            header.AsSpan(SaltOffset, SaltSize).ToArray(), Context.ToArray());
        var plaintext = new byte[ChunkSize];
        var ciphertext = new byte[ChunkSize];
        Span<byte> nonce = stackalloc byte[12];
        Span<byte> tag = stackalloc byte[TagSize];
        nonce.Clear();
        try
        {
            using var aes = new AesGcm(key, TagSize);
            ulong counter = 0;
            for (long remaining = length; remaining > 0; remaining -= ChunkSize)
            {
                token.ThrowIfCancellationRequested();
                int size = (int)Math.Min(remaining, ChunkSize);
                BinaryPrimitives.WriteUInt64BigEndian(nonce[4..], counter++);
                var plain = plaintext.AsSpan(0, size);
                var cipher = ciphertext.AsSpan(0, size);
                if (encrypt)
                {
                    input.ReadExactly(plain);
                    aes.Encrypt(nonce, plain, cipher, tag, header);
                    output.Write(cipher);
                    output.Write(tag);
                }
                else
                {
                    input.ReadExactly(cipher);
                    input.ReadExactly(tag);
                    aes.Decrypt(nonce, cipher, tag, plain, header);
                    output.Write(plain);
                }
            }
        }
        finally
        {
            CryptographicOperations.ZeroMemory(key);
            CryptographicOperations.ZeroMemory(plaintext);
        }
    }
}
