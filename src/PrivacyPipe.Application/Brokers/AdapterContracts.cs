using PrivacyPipe.Domain.Brokers;
using PrivacyPipe.Domain.Discovery;
using PrivacyPipe.Domain.Profiles;

namespace PrivacyPipe.Application.Brokers;

public enum AdapterStatus
{
    Succeeded = 1,
    Unsupported = 2,
    HumanActionRequired = 3,
    RetryableFailure = 4,
    PermanentFailure = 5,
}

public enum AdapterFailure
{
    None = 0,
    UnsupportedCapability = 1,
    UnknownAdapterVersion = 2,
    UnreviewedChannel = 3,
    AccessRestricted = 4,
    MissingFixture = 5,
    InvalidObservation = 6,
    Unavailable = 7,
    ChangedProcedure = 8,
    ManualReviewRequired = 9,
}

public sealed class AdapterResult<T> where T : class
{
    private AdapterResult(AdapterStatus status, AdapterFailure failure, T? value)
    {
        Status = status;
        Failure = failure;
        Value = value;
    }

    public AdapterStatus Status { get; }
    public AdapterFailure Failure { get; }
    public T? Value { get; }

    public static AdapterResult<T> Success(T value) =>
        new(AdapterStatus.Succeeded, AdapterFailure.None, value ?? throw new ArgumentNullException(nameof(value)));

    public static AdapterResult<T> Unsupported(AdapterFailure reason) =>
        CreateFailure(AdapterStatus.Unsupported, reason);

    public static AdapterResult<T> HumanActionRequired(AdapterFailure reason = AdapterFailure.AccessRestricted)
    {
        if (reason is not (AdapterFailure.AccessRestricted or AdapterFailure.ChangedProcedure or AdapterFailure.ManualReviewRequired))
            throw new ArgumentException("A manual review reason is required.");
        return CreateFailure(AdapterStatus.HumanActionRequired, reason);
    }

    public static AdapterResult<T> RetryableFailure() =>
        CreateFailure(AdapterStatus.RetryableFailure, AdapterFailure.Unavailable);

    public static AdapterResult<T> PermanentFailure(AdapterFailure reason) =>
        CreateFailure(AdapterStatus.PermanentFailure, reason);

    private static AdapterResult<T> CreateFailure(AdapterStatus status, AdapterFailure failure)
    {
        if (!Enum.IsDefined(failure) || failure == AdapterFailure.None)
        {
            throw new ArgumentException("An explicit adapter failure category is required.");
        }

        return new(status, failure, null);
    }
}

public sealed record AdapterDescriptor
{
    public AdapterDescriptor(string key, string version, BrokerCapability capabilities)
    {
        RegistryValidation.Slug(key);
        if (!System.Version.TryParse(version, out _) ||
            (capabilities & ~(BrokerCapability.ReadOnlyDiscovery | BrokerCapability.RemovalRequest |
                BrokerCapability.DirectInquiry | BrokerCapability.VerifyRemoval)) != 0)
        {
            throw new ArgumentException("Invalid adapter version or capabilities.");
        }

        Key = key;
        Version = version;
        Capabilities = capabilities;
    }

    public string Key { get; }
    public string Version { get; }
    public BrokerCapability Capabilities { get; }
}

public enum DiscoveryOutcome
{
    Candidates = 1,
    NoRecord = 2,
}

/// <summary>Bounded transient results, not a claim of removal or permission to act.</summary>
public sealed class DiscoveryBatch
{
    private DiscoveryBatch(DiscoveryOutcome outcome, IReadOnlyList<ObservedRecord> observations)
    {
        Outcome = outcome;
        Observations = observations;
    }

    public DiscoveryOutcome Outcome { get; }
    public IReadOnlyList<ObservedRecord> Observations { get; }

    public static DiscoveryBatch NoRecord() => new(DiscoveryOutcome.NoRecord, []);

    public static DiscoveryBatch Candidates(IReadOnlyList<ObservedRecord> observations)
    {
        ArgumentNullException.ThrowIfNull(observations);
        if (observations.Count is < 1 or > 20 || observations.Any(record => record is null) ||
            observations.Select(record => record.Id).Distinct().Count() != observations.Count)
        {
            throw new ArgumentException("Invalid or duplicate candidate observations.");
        }

        return new(DiscoveryOutcome.Candidates, Array.AsReadOnly(observations.ToArray()));
    }

    public override string ToString() => $"DiscoveryBatch ({Outcome}, count {Observations.Count})";
}

public sealed record FixtureDiscoveryQuery(ProfileId ProfileId, BrokerSiteId SiteId);

public enum RequestPlanPurpose
{
    MatchedRemoval = 1,
    DirectInquiry = 2,
}

public sealed record RequestPlanQuery(ProfileId ProfileId, BrokerSiteId SiteId, RequestPlanPurpose Purpose, Guid? CandidateId);

/// <summary>Planning metadata only; deliberately has no payload, recipient URL, or execute method.</summary>
public sealed record RequestPlan(BrokerSiteId SiteId, RequestPlanPurpose Purpose, BrokerChannelKind Channel, Guid? CandidateId);

/// <summary>
/// Explicitly fixture-only. No network, browser, credentials, transport, provider or dispatch primitives.
/// </summary>
public interface IFixtureBrokerAdapter
{
    AdapterDescriptor Descriptor { get; }
    Task<AdapterResult<DiscoveryBatch>> ObserveAsync(BrokerSite site, FixtureDiscoveryQuery query, CancellationToken ct);
    Task<AdapterResult<RequestPlan>> PlanAsync(BrokerSite site, RequestPlanQuery query, CancellationToken ct);
}

public sealed class AdapterCatalog
{
    private readonly Dictionary<(string Key, string Version), IFixtureBrokerAdapter> adapters = [];

    public AdapterCatalog(IEnumerable<IFixtureBrokerAdapter> registered)
    {
        foreach (var adapter in registered)
        {
            if (!adapters.TryAdd((adapter.Descriptor.Key, adapter.Descriptor.Version), adapter))
            {
                throw new ArgumentException("Duplicate adapter key/version registration.");
            }
        }
    }

    public AdapterResult<IFixtureBrokerAdapter> Resolve(BrokerSite site)
    {
        // No live site is routable in Discovery; a public registry is metadata only.
        if (site.RelationshipEvidence.Kind != RegistrySourceKind.FictionalFixture)
        {
            return AdapterResult<IFixtureBrokerAdapter>.Unsupported(AdapterFailure.UnreviewedChannel);
        }

        return adapters.TryGetValue((site.AdapterKey, site.AdapterVersion), out var adapter)
            ? AdapterResult<IFixtureBrokerAdapter>.Success(adapter)
            : AdapterResult<IFixtureBrokerAdapter>.Unsupported(AdapterFailure.UnknownAdapterVersion);
    }
}
