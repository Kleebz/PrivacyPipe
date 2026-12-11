using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;
using PrivacyPipe.Domain.Brokers;
using PrivacyPipe.Domain.Profiles;
using PrivacyPipe.Infrastructure.Profiles;

namespace PrivacyPipe.Infrastructure.Protection;

/// <summary>
/// AES-256-GCM envelope with authenticated version, purpose and opaque ownership identifiers.
/// </summary>
public sealed class AuthenticatedPayloadProtector(ProtectionKeyRing keyRing) : IProfilePayloadProtector
{
    private const int HeaderSize = 8;
    private const int NonceSize = 12;
    private const int TagSize = 16;
    private const int PayloadOffset = HeaderSize + NonceSize + TagSize;
    private const int MaxPayloadSize = 128 * 1024;

    public byte[] Protect(OperatorId owner, ProfileId profileId, ReadOnlySpan<byte> plaintext) =>
        Encrypt(owner, profileId, profileId.Value, 1, plaintext);

    public byte[] Unprotect(OperatorId owner, ProfileId profileId, ReadOnlySpan<byte> protectedPayload) =>
        Decrypt(owner, profileId, profileId.Value, 1, protectedPayload);

    public byte[] ProtectEvidence(OperatorId owner, ProfileId profileId, Guid evidenceId, ReadOnlySpan<byte> plaintext) =>
        Encrypt(owner, profileId, evidenceId, 2, plaintext);

    public byte[] UnprotectEvidence(OperatorId owner, ProfileId profileId, Guid evidenceId,
        ReadOnlySpan<byte> protectedPayload) => Decrypt(owner, profileId, evidenceId, 2, protectedPayload);

    public byte[] ProtectDiscovery(OperatorId owner, ProfileId profileId, BrokerSiteId siteId, Guid observationId,
        Guid profileVersion, ReadOnlySpan<byte> plaintext) =>
        Encrypt(owner, profileId, observationId, 3, plaintext, DiscoveryScope(siteId, profileVersion));

    public byte[] UnprotectDiscovery(OperatorId owner, ProfileId profileId, BrokerSiteId siteId, Guid observationId,
        Guid profileVersion, ReadOnlySpan<byte> protectedPayload) =>
        Decrypt(owner, profileId, observationId, 3, protectedPayload, DiscoveryScope(siteId, profileVersion));

    public byte[] ProtectExport(OperatorId owner, ProfileId profileId, Guid exportId, ReadOnlySpan<byte> plaintext) =>
        Encrypt(owner, profileId, exportId, 8, plaintext);

    public byte[] UnprotectExport(OperatorId owner, ProfileId profileId, Guid exportId, ReadOnlySpan<byte> ciphertext) =>
        Decrypt(owner, profileId, exportId, 8, ciphertext);

    // Distinct purposes bind each encrypted mailbox field to owner, mailbox, and object.
    internal byte[] ProtectMailbox(OperatorId owner, Guid mailbox, Guid objectId, byte purpose, ReadOnlySpan<byte> plaintext) =>
        Encrypt(owner, new ProfileId(mailbox), objectId, MailboxPurpose(purpose), plaintext);

    internal byte[] UnprotectMailbox(OperatorId owner, Guid mailbox, Guid objectId, byte purpose, ReadOnlySpan<byte> ciphertext) =>
        Decrypt(owner, new ProfileId(mailbox), objectId, MailboxPurpose(purpose), ciphertext);

    private static byte MailboxPurpose(byte purpose) => purpose is >= 4 and <= 7 ? purpose :
        throw new ProtectedStorageException("Invalid mailbox protection purpose.");

    private static byte[] DiscoveryScope(BrokerSiteId siteId, Guid profileVersion)
    {
        RegistryValidation.Slug(siteId.Value);
        if (profileVersion == Guid.Empty)
        {
            throw new ProtectedStorageException("Discovery evidence scope is invalid.");
        }

        byte[] scope = new byte[16 + siteId.Value.Length];
        profileVersion.TryWriteBytes(scope);
        Encoding.ASCII.GetBytes(siteId.Value, scope.AsSpan(16));
        return scope;
    }

    private byte[] Encrypt(OperatorId owner, ProfileId profileId, Guid objectId, byte purpose, ReadOnlySpan<byte> plaintext,
        ReadOnlySpan<byte> scope = default)
    {
        ValidateIdentity(owner, profileId, objectId);
        if (plaintext.IsEmpty || plaintext.Length > MaxPayloadSize)
        {
            throw new ProtectedStorageException("Protected payload size is invalid.");
        }

        var result = new byte[PayloadOffset + plaintext.Length];
        "PP01"u8.CopyTo(result);
        BinaryPrimitives.WriteInt32BigEndian(result.AsSpan(4, 4), keyRing.ActiveVersion);
        Span<byte> nonce = result.AsSpan(HeaderSize, NonceSize);
        RandomNumberGenerator.Fill(nonce);
        using var aes = new AesGcm(keyRing.GetKey(keyRing.ActiveVersion), TagSize);
        aes.Encrypt(nonce, plaintext, result.AsSpan(PayloadOffset), result.AsSpan(HeaderSize + NonceSize, TagSize),
            AssociatedData(result.AsSpan(0, HeaderSize), owner, profileId, objectId, purpose, scope));
        return result;
    }

    private byte[] Decrypt(OperatorId owner, ProfileId profileId, Guid objectId, byte purpose,
        ReadOnlySpan<byte> protectedPayload, ReadOnlySpan<byte> scope = default)
    {
        ValidateIdentity(owner, profileId, objectId);
        if (protectedPayload.Length <= PayloadOffset || protectedPayload.Length > PayloadOffset + MaxPayloadSize ||
            !protectedPayload[..4].SequenceEqual("PP01"u8))
        {
            throw new ProtectedStorageException("Protected payload format is invalid.");
        }

        int version = BinaryPrimitives.ReadInt32BigEndian(protectedPayload.Slice(4, 4));
        using var aes = new AesGcm(keyRing.GetKey(version), TagSize);
        var plaintext = new byte[protectedPayload.Length - PayloadOffset];
        try
        {
            aes.Decrypt(protectedPayload.Slice(HeaderSize, NonceSize), protectedPayload[PayloadOffset..],
                protectedPayload.Slice(HeaderSize + NonceSize, TagSize), plaintext,
                AssociatedData(protectedPayload[..HeaderSize], owner, profileId, objectId, purpose, scope));
            return plaintext;
        }
        catch (CryptographicException)
        {
            CryptographicOperations.ZeroMemory(plaintext);
            throw new ProtectedStorageException("Protected payload authentication failed.");
        }
    }

    private static byte[] AssociatedData(ReadOnlySpan<byte> header, OperatorId owner, ProfileId profileId, Guid objectId,
        byte purpose, ReadOnlySpan<byte> scope)
    {
        var data = new byte[HeaderSize + 1 + 16 * 3 + scope.Length];
        header.CopyTo(data);
        data[HeaderSize] = purpose;
        owner.Value.TryWriteBytes(data.AsSpan(HeaderSize + 1, 16));
        profileId.Value.TryWriteBytes(data.AsSpan(HeaderSize + 17, 16));
        objectId.TryWriteBytes(data.AsSpan(HeaderSize + 33, 16));
        scope.CopyTo(data.AsSpan(HeaderSize + 49));
        return data;
    }

    private static void ValidateIdentity(OperatorId owner, ProfileId profileId, Guid objectId)
    {
        if (owner.IsEmpty || profileId.IsEmpty || objectId == Guid.Empty)
        {
            throw new ProtectedStorageException("Protected payload scope is invalid.");
        }
    }
}
