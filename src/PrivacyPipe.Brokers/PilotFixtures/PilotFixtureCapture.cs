using PrivacyPipe.Application.Brokers;
using PrivacyPipe.Domain.Brokers;
using PrivacyPipe.Domain.Profiles;

namespace PrivacyPipe.Brokers.PilotFixtures;

/// <summary>Explicit synthetic captures are injected per profile; absent capture is never no-record.</summary>
public sealed record PilotFixtureCapture(ProfileId Profile, string ProcedureRevision, AdapterResult<DiscoveryBatch> Observation);

internal sealed class PilotFixtureGuard(BrokerSite expected, IEnumerable<PilotFixtureCapture> captures)
{
    private readonly Dictionary<ProfileId, PilotFixtureCapture> observations = captures.ToDictionary(capture => capture.Profile);

    public AdapterDescriptor Descriptor { get; } = new(expected.AdapterKey, expected.AdapterVersion, expected.Capabilities);

    public AdapterFailure Validate(BrokerSite site, ProfileId profile, BrokerSiteId siteId)
    {
        if (profile.IsEmpty || siteId != site.Id || site.Id != expected.Id ||
            site.RelationshipEvidence.Kind != RegistrySourceKind.FictionalFixture)
            return AdapterFailure.UnreviewedChannel;
        if (site.OrganizationId != expected.OrganizationId || site.AdapterKey != expected.AdapterKey ||
            site.AdapterVersion != expected.AdapterVersion || site.Homepage != expected.Homepage ||
            site.Capabilities != expected.Capabilities || site.Policy != expected.Policy ||
            site.RelationshipEvidence != expected.RelationshipEvidence || !site.Channels.SequenceEqual(expected.Channels))
            return AdapterFailure.ChangedProcedure;
        return AdapterFailure.None;
    }

    public AdapterResult<DiscoveryBatch> Observe(BrokerSite site, FixtureDiscoveryQuery query)
    {
        var failure = Validate(site, query.ProfileId, query.SiteId);
        if (failure != AdapterFailure.None) return Rejected<DiscoveryBatch>(failure);
        if (!observations.TryGetValue(query.ProfileId, out var capture))
            return AdapterResult<DiscoveryBatch>.PermanentFailure(AdapterFailure.MissingFixture);
        if (capture.ProcedureRevision != Descriptor.Version)
            return AdapterResult<DiscoveryBatch>.HumanActionRequired(AdapterFailure.ChangedProcedure);
        return capture.Observation;
    }

    public AdapterResult<RequestPlan> MatchedPlan(BrokerSite site, RequestPlanQuery query, BrokerChannelKind channel)
    {
        if (query.Purpose != RequestPlanPurpose.MatchedRemoval || query.CandidateId is not { } id || id == Guid.Empty)
            return AdapterResult<RequestPlan>.Unsupported(AdapterFailure.UnsupportedCapability);
        var observed = Observe(site, new(query.ProfileId, query.SiteId));
        if (observed.Status != AdapterStatus.Succeeded)
        {
            return observed.Status switch
            {
                AdapterStatus.HumanActionRequired => AdapterResult<RequestPlan>.HumanActionRequired(observed.Failure),
                AdapterStatus.RetryableFailure => AdapterResult<RequestPlan>.RetryableFailure(),
                AdapterStatus.Unsupported => AdapterResult<RequestPlan>.Unsupported(observed.Failure),
                _ => AdapterResult<RequestPlan>.PermanentFailure(observed.Failure),
            };
        }
        if (observed.Value!.Outcome != DiscoveryOutcome.Candidates || observed.Value.Observations.All(item => item.Id != id))
            return AdapterResult<RequestPlan>.Unsupported(AdapterFailure.InvalidObservation);
        return AdapterResult<RequestPlan>.Success(new(site.Id, query.Purpose, channel, id));
    }

    public static AdapterResult<T> Rejected<T>(AdapterFailure reason) where T : class =>
        reason == AdapterFailure.ChangedProcedure ? AdapterResult<T>.HumanActionRequired(reason) : AdapterResult<T>.Unsupported(reason);
}
