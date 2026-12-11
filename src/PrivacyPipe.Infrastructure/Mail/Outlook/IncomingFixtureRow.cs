using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using PrivacyPipe.Application.Mail;

namespace PrivacyPipe.Infrastructure.Mail.Outlook;

internal sealed class IncomingFixtureRow
{
    public Guid Id { get; init; }
    public Guid MailboxId { get; init; }
    public string MessageKey { get; init; } = "";
    public string Fingerprint { get; init; } = "";
    public Guid? ActionId { get; set; }
    public IncomingFixtureDisposition Disposition { get; set; }
    public FixtureResponseKind? Classification { get; set; }
    public Guid? EvidenceId { get; set; }
    public DateTimeOffset RecordedAt { get; init; }
}

internal static class OutlookFixtureKeys
{
    internal static string Identity(Guid mailbox, string value, string purpose)
    {
        byte[] bytes = Encoding.UTF8.GetBytes($"{mailbox:N}:{purpose}:{value}");
        try { return Convert.ToHexString(SHA256.HashData(bytes)); }
        finally { CryptographicOperations.ZeroMemory(bytes); }
    }

    internal static string Fingerprint(Guid mailbox, OutlookFixtureReply reply)
    {
        byte[] bytes = JsonSerializer.SerializeToUtf8Bytes(new { mailbox, reply });
        try { return Convert.ToHexString(SHA256.HashData(bytes)); }
        finally { CryptographicOperations.ZeroMemory(bytes); }
    }
}
