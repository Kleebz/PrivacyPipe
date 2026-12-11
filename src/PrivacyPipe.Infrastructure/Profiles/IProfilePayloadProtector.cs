using PrivacyPipe.Domain.Profiles;

namespace PrivacyPipe.Infrastructure.Profiles;

/// <summary>
/// Mandatory protection boundary; no plaintext fallback.
/// </summary>
public interface IProfilePayloadProtector
{
    byte[] Protect(OperatorId owner, ProfileId profileId, ReadOnlySpan<byte> plaintext);
    byte[] Unprotect(OperatorId owner, ProfileId profileId, ReadOnlySpan<byte> protectedPayload);
}
