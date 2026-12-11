using System.Buffers.Binary;
using System.Security.Cryptography;
using PrivacyPipe.Application.Retention;

namespace PrivacyPipe.Infrastructure.Recovery;

public enum BackupPurpose : byte { Database = 1, DeletionManifest = 2 }

/// <summary>Bounded authenticated local archive; backup and manifest keys are provisioned independently of field keys.</summary>
public static class BackupEnvelope
{
    public const int MaximumBytes = 64 * 1024 * 1024;
    private const int HeaderSize = 21;
    private const int NonceSize = 12;
    private const int TagSize = 16;
    private const int Offset = HeaderSize + NonceSize + TagSize;

    public static byte[] Seal(ReadOnlySpan<byte> data, ReadOnlySpan<byte> key, BackupPurpose purpose,
        DateTimeOffset createdAt, RetentionSettings settings)
    {
        if (key.Length != 32 || data.IsEmpty || data.Length > MaximumBytes || !Enum.IsDefined(purpose))
            throw new CryptographicException("Invalid backup inputs.");
        byte[] result = new byte[Offset + data.Length];
        "PPB1"u8.CopyTo(result);
        result[4] = (byte)purpose;
        BinaryPrimitives.WriteInt64BigEndian(result.AsSpan(5, 8), createdAt.ToUnixTimeSeconds());
        long expires = purpose == BackupPurpose.Database ? RetentionPolicy.ExpiresAt(RetentionClass.EncryptedBackup, createdAt, settings)!.Value.ToUnixTimeSeconds() : 0;
        BinaryPrimitives.WriteInt64BigEndian(result.AsSpan(13, 8), expires);
        var nonce = result.AsSpan(HeaderSize, NonceSize);
        RandomNumberGenerator.Fill(nonce);
        using var aes = new AesGcm(key, TagSize);
        aes.Encrypt(nonce, data, result.AsSpan(Offset), result.AsSpan(HeaderSize + NonceSize, TagSize), result.AsSpan(0, HeaderSize));
        return result;
    }

    public static byte[] Open(ReadOnlySpan<byte> envelope, ReadOnlySpan<byte> key, BackupPurpose purpose, DateTimeOffset now)
    {
        if (key.Length != 32 || !Enum.IsDefined(purpose) || envelope.Length <= Offset || envelope.Length > MaximumBytes + Offset ||
            !envelope[..4].SequenceEqual("PPB1"u8) || envelope[4] != (byte)purpose)
            throw new CryptographicException("Invalid backup envelope.");
        byte[] plaintext = new byte[envelope.Length - Offset];
        try
        {
            using var aes = new AesGcm(key, TagSize);
            aes.Decrypt(envelope.Slice(HeaderSize, NonceSize), envelope[Offset..], envelope.Slice(HeaderSize + NonceSize, TagSize),
                plaintext, envelope[..HeaderSize]);
            long created = BinaryPrimitives.ReadInt64BigEndian(envelope.Slice(5, 8));
            long expires = BinaryPrimitives.ReadInt64BigEndian(envelope.Slice(13, 8));
            if (created > now.ToUnixTimeSeconds() || (purpose == BackupPurpose.Database && (expires <= created || expires <= now.ToUnixTimeSeconds())) ||
                (purpose == BackupPurpose.DeletionManifest && expires != 0))
                throw new CryptographicException("Backup expired or invalid.");
            return plaintext;
        }
        catch (CryptographicException)
        {
            CryptographicOperations.ZeroMemory(plaintext);
            throw new CryptographicException("Backup authentication or retention check failed.");
        }
    }
}
