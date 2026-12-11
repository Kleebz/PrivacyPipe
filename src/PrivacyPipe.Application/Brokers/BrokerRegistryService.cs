using PrivacyPipe.Domain.Brokers;

namespace PrivacyPipe.Application.Brokers;

public sealed record RegistryImport(IReadOnlyList<BrokerOrganization> Organizations, IReadOnlyList<BrokerSite> Sites);
public sealed record RegistryImportResult(int OrganizationsAdded, int SitesAdded, int Unchanged);
public sealed class RegistryConflictException() : Exception("Registry import conflicts with previously reviewed metadata.");

public interface IBrokerRegistry
{
    Task<RegistryImportResult> ImportAsync(RegistryImport batch, CancellationToken cancellationToken);
    Task<BrokerSite?> FindSiteAsync(BrokerSiteId id, CancellationToken cancellationToken);
    Task<BrokerOrganizationId?> FindVerifiedAliasAsync(string name, CancellationToken cancellationToken);
    Task<IReadOnlyList<BrokerSite>> ListSitesAsync(int offset, int limit, CancellationToken cancellationToken);
}

/// <summary>
/// Reviewed metadata only. No URL retrieval, domain inference, or broker communication.
/// </summary>
public sealed class BrokerRegistryService(IBrokerRegistry registry, TimeProvider clock)
{
    public Task<RegistryImportResult> ImportReviewedAsync(RegistryImport batch, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(batch);
        ArgumentNullException.ThrowIfNull(batch.Organizations);
        ArgumentNullException.ThrowIfNull(batch.Sites);
        if (batch.Organizations.Count > 500 || batch.Sites.Count > 500 ||
            batch.Organizations.Any(org => org is null) || batch.Sites.Any(site => site is null) ||
            batch.Organizations.Select(org => org.Id).Distinct().Count() != batch.Organizations.Count ||
            batch.Sites.Select(site => site.Id).Distinct().Count() != batch.Sites.Count ||
            batch.Sites.Select(site => site.Host).Distinct(StringComparer.Ordinal).Count() != batch.Sites.Count)
        {
            throw new ArgumentException("Invalid or duplicate reviewed registry records.");
        }

        var aliases = batch.Organizations.SelectMany(org => org.Aliases.Select(alias => alias.Key)).ToArray();
        if (aliases.Distinct(StringComparer.Ordinal).Count() != aliases.Length)
        {
            throw new ArgumentException("A verified alias cannot identify multiple organizations.");
        }

        var now = clock.GetUtcNow();
        foreach (RegistryProvenance evidence in batch.Organizations.Select(org => org.Provenance)
            .Concat(batch.Organizations.SelectMany(org => org.Aliases.Select(alias => alias.Evidence)))
            .Concat(batch.Sites.Select(site => site.RelationshipEvidence))
            .Concat(batch.Sites.SelectMany(site => site.Channels.Where(channel => channel.Evidence is not null)
                .Select(channel => channel.Evidence!))))
        {
            if (evidence.ReviewedAt > now || evidence.ReviewedAt == default)
            {
                throw new ArgumentException("Registry metadata must be reviewed before import.");
            }
        }

        // Isolate the batch from mutations while it is persisted.
        return registry.ImportAsync(new RegistryImport(batch.Organizations.ToArray(), batch.Sites.ToArray()), ct);
    }

    public Task<BrokerSite?> GetSiteAsync(BrokerSiteId id, CancellationToken ct = default)
    {
        RegistryValidation.Slug(id.Value);
        return registry.FindSiteAsync(id, ct);
    }

    public Task<BrokerOrganizationId?> ResolveVerifiedAliasAsync(string name, CancellationToken ct = default) =>
        registry.FindVerifiedAliasAsync(RegistryValidation.AliasKey(name), ct);

    public Task<IReadOnlyList<BrokerSite>> ListSitesAsync(int offset = 0, int limit = 100, CancellationToken ct = default)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(offset);
        ArgumentOutOfRangeException.ThrowIfLessThan(limit, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(limit, 100);
        return registry.ListSitesAsync(offset, limit, ct);
    }
}
