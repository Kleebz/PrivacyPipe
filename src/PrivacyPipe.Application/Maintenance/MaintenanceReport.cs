using System.Security.Cryptography;
using System.Text;
using PrivacyPipe.Application.Agents;
using PrivacyPipe.Domain.Brokers;

namespace PrivacyPipe.Application.Maintenance;

public enum MaintenanceCategory { Transient = 1, KnownUnsupported, AccessRestricted, ChangedProcedure, Unknown }

public sealed record MaintenanceFingerprint(BrokerOrganizationId Organization, string AdapterKey, string AdapterVersion, MaintenanceCategory Category)
{
    public string Key => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(
        $"{Organization.Value}:{AdapterKey}:{AdapterVersion}:{(int)Category}")));
}

/// <summary>Only reviewed registry metadata, aggregate counts and UTC dates. No messages, profiles or evidence contents.</summary>
public sealed record MaintenanceGroup(MaintenanceFingerprint Fingerprint, int Occurrences, DateOnly FirstDay, DateOnly LastDay,
    Uri? KnownIssue, AgentProposal? Advisory);

public sealed record MaintenanceReport(int LookbackDays, IReadOnlyList<MaintenanceGroup> Groups, bool Truncated);

public sealed class KnownIssueCatalog
{
    private readonly Dictionary<string, Uri> issues;
    public KnownIssueCatalog(IEnumerable<KeyValuePair<string, Uri>>? entries = null)
    {
        issues = new(StringComparer.Ordinal);
        foreach (var (key, uri) in entries ?? [])
        {
            if (key.Length != 64 || key.Any(c => !char.IsAsciiHexDigit(c)) ||
                !uri.IsAbsoluteUri || uri.Scheme != "https" || !uri.IsDefaultPort || uri.HostNameType != UriHostNameType.Dns ||
                uri.UserInfo.Length != 0 || uri.Query.Length != 0 || uri.Fragment.Length != 0 || uri.AbsoluteUri.Length > 512 ||
                !issues.TryAdd(key.ToUpperInvariant(), uri))
                throw new ArgumentException("Invalid curated public issue reference.");
        }
        if (issues.Count > 200) throw new ArgumentException("Too many curated issue references.");
    }
    public Uri? Find(MaintenanceFingerprint fingerprint) => issues.GetValueOrDefault(fingerprint.Key);
}
