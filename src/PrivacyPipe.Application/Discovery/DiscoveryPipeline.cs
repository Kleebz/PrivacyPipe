using PrivacyPipe.Application.Brokers;
using PrivacyPipe.Application.Profiles;
using PrivacyPipe.Domain.Brokers;
using PrivacyPipe.Domain.Discovery;
using PrivacyPipe.Domain.Profiles;

namespace PrivacyPipe.Application.Discovery;

/// <summary>
/// Explicit bounded, sequential fixture work queue. No live transport, dispatch, autonomous scheduler, or outreach.
/// One instance per application scope; all persistence calls are serialized.
/// </summary>
public sealed class DiscoveryPipeline : IDisposable
{
    private readonly BrokerRegistryService registry;
    private readonly ProfileService profiles;
    private readonly AdapterCatalog adapters;
    private readonly IDiscoveryRepository repository;
    private readonly TimeProvider clock;
    private readonly TimeSpan observationTimeout;
    private readonly SemaphoreSlim gate = new(1, 1);
    private Task<AdapterResult<DiscoveryBatch>>? pendingObservation;

    public DiscoveryPipeline(BrokerRegistryService registry, ProfileService profiles, AdapterCatalog adapters,
        IDiscoveryRepository repository, TimeProvider clock, TimeSpan? observationTimeout = null)
    {
        this.registry = registry;
        this.profiles = profiles;
        this.adapters = adapters;
        this.repository = repository;
        this.clock = clock;
        this.observationTimeout = observationTimeout ?? TimeSpan.FromSeconds(5);
        if (this.observationTimeout <= TimeSpan.Zero || this.observationTimeout > TimeSpan.FromSeconds(30))
        {
            throw new ArgumentException("Invalid bounded observation timeout.");
        }
    }

    public async Task<IReadOnlyList<DiscoveryRunSummary>> RunBatchAsync(OperatorId owner, ProfileId profileId,
        IReadOnlyList<DiscoveryWorkItem> workItems, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(workItems);
        if (owner.IsEmpty || profileId.IsEmpty || workItems.Count is < 1 or > 10 ||
            workItems.Any(item => item is null || item.RequestId == Guid.Empty) ||
            workItems.Select(item => (item.RequestId, item.SiteId)).Distinct().Count() != workItems.Count)
        {
            throw new ArgumentException("Invalid bounded discovery work batch.");
        }

        var batch = workItems.ToArray();
        foreach (var item in batch)
        {
            RegistryValidation.Slug(item.SiteId.Value);
        }

        await gate.WaitAsync(ct);
        try
        {
            var results = new List<DiscoveryRunSummary>(batch.Length);
            foreach (var item in batch)
            {
                ct.ThrowIfCancellationRequested();
                results.Add(await RunOneAsync(owner, profileId, item, ct));
            }

            return results.AsReadOnly();
        }
        finally
        {
            gate.Release();
        }
    }

    private async Task<DiscoveryRunSummary> RunOneAsync(OperatorId owner, ProfileId profileId,
        DiscoveryWorkItem item, CancellationToken ct)
    {
        DiscoveryRunSummary Summary(DiscoveryRunStatus status, AdapterFailure failure = AdapterFailure.None,
            int high = 0, int ambiguous = 0) =>
            new(item.RequestId, profileId, item.SiteId, status, failure, clock.GetUtcNow(), high, ambiguous);

        var metadata = await profiles.GetMetadataAsync(owner, profileId, ct);
        if (metadata is null || !metadata.Allows(ProfileScope.Discovery))
        {
            return Summary(DiscoveryRunStatus.ProfileDenied);
        }

        var previous = await repository.FindRunAsync(owner, profileId, item.SiteId, item.RequestId, metadata.Version, ct);
        if (previous is not null)
        {
            return previous;
        }

        var site = await registry.GetSiteAsync(item.SiteId, ct);
        if (site is null)
        {
            return Summary(DiscoveryRunStatus.UnknownSite);
        }

        // Fail closed before resolving or calling an adapter. Fictional metadata only, always dry-run.
        if (site.RelationshipEvidence.Kind != RegistrySourceKind.FictionalFixture)
        {
            return await repository.SaveAsync(metadata, Summary(DiscoveryRunStatus.DryRunBlocked,
                AdapterFailure.UnreviewedChannel), [], ct);
        }

        if ((site.Capabilities & BrokerCapability.ReadOnlyDiscovery) == 0 ||
            !site.Channels.Any(channel => channel.Enabled && channel.Kind == BrokerChannelKind.ReadOnlyDiscovery))
        {
            return await repository.SaveAsync(metadata, Summary(DiscoveryRunStatus.Unsupported,
                AdapterFailure.UnsupportedCapability), [], ct);
        }

        var resolved = adapters.Resolve(site);
        var adapter = resolved.Value;
        if (adapter is null || (adapter.Descriptor.Capabilities & BrokerCapability.ReadOnlyDiscovery) == 0)
        {
            return await repository.SaveAsync(metadata, Summary(DiscoveryRunStatus.Unsupported,
                adapter is null ? resolved.Failure : AdapterFailure.UnsupportedCapability), [], ct);
        }

        // A timed-out adapter that ignores cancellation must not cause overlapping work in this scope.
        if (pendingObservation is { } previousObservation)
        {
            if (!previousObservation.IsCompleted)
            {
                return await repository.SaveAsync(metadata, Summary(DiscoveryRunStatus.RetryableFailure,
                    AdapterFailure.Unavailable), [], ct);
            }

            _ = previousObservation.Exception; // Observe any late fault without exposing its payload.
            pendingObservation = null;
        }

        AdapterResult<DiscoveryBatch> result;
        using (var deadline = CancellationTokenSource.CreateLinkedTokenSource(ct))
        {
            deadline.CancelAfter(observationTimeout);
            try
            {
                pendingObservation = adapter.ObserveAsync(site, new FixtureDiscoveryQuery(profileId, site.Id), deadline.Token);
                result = await pendingObservation.WaitAsync(deadline.Token);
                pendingObservation = null;
            }
            catch (OperationCanceledException) when (!ct.IsCancellationRequested && deadline.IsCancellationRequested)
            {
                return await repository.SaveAsync(metadata, Summary(DiscoveryRunStatus.TimedOut,
                    AdapterFailure.Unavailable), [], ct);
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception)
            {
                // Never propagate fixture/adapter exception payloads or infer no-record from an error.
                return await repository.SaveAsync(metadata, Summary(DiscoveryRunStatus.PermanentFailure,
                    AdapterFailure.InvalidObservation), [], ct);
            }
        }

        if (result.Status != AdapterStatus.Succeeded || result.Value is null)
        {
            var status = result.Status switch
            {
                AdapterStatus.Unsupported => DiscoveryRunStatus.Unsupported,
                AdapterStatus.HumanActionRequired => DiscoveryRunStatus.Inaccessible,
                AdapterStatus.RetryableFailure => DiscoveryRunStatus.RetryableFailure,
                _ => DiscoveryRunStatus.PermanentFailure,
            };
            return await repository.SaveAsync(metadata, Summary(status, result.Failure), [], ct);
        }

        if (result.Value.Outcome == DiscoveryOutcome.NoRecord)
        {
            return await repository.SaveAsync(metadata, Summary(DiscoveryRunStatus.NoRecord), [], ct);
        }

        // Fetch identifying values only for comparing candidates; recheck immediately after waiting.
        var profile = await profiles.GetForUseAsync(owner, profileId, ProfileScope.Discovery, ct);
        if (profile is null)
        {
            return Summary(DiscoveryRunStatus.ProfileDenied);
        }

        if (profile.Metadata.Version != metadata.Version)
        {
            return Summary(DiscoveryRunStatus.ProfileChanged);
        }

        List<DiscoveryFinding> findings = [];
        var evaluatedAt = clock.GetUtcNow();
        foreach (var observation in result.Value.Observations)
        {
            ct.ThrowIfCancellationRequested();
            var match = IdentityMatcher.Evaluate(profile, observation, evaluatedAt);
            if (match.Outcome != MatchOutcome.NoMatch)
            {
                findings.Add(new DiscoveryFinding(observation.Id, observation.ObservedAt, observation.SourceAsOf,
                    match.Outcome, match.Reasons));
            }
        }

        // Unrelated raw values and IDs are discarded. No matching candidate is not confirmed absence.
        int high = findings.Count(finding => finding.Outcome == MatchOutcome.High);
        int ambiguous = findings.Count - high;
        var finalStatus = high > 0 ? DiscoveryRunStatus.Findings :
            ambiguous > 0 ? DiscoveryRunStatus.Ambiguous : DiscoveryRunStatus.NoMatchingCandidate;
        return await repository.SaveAsync(profile.Metadata, Summary(finalStatus, high: high, ambiguous: ambiguous),
            findings, ct);
    }

    public void Dispose()
    {
        // Trusted fixture tasks normally cooperate. Observe a late fault if the scope is disposed before they settle.
        if (pendingObservation is { } pending)
        {
            _ = pending.ContinueWith(static task => _ = task.Exception, CancellationToken.None,
                TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
        }

        gate.Dispose();
    }
}
