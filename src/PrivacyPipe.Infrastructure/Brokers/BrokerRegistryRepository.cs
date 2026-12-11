using System.Data;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using PrivacyPipe.Application.Brokers;
using PrivacyPipe.Domain.Brokers;
using PrivacyPipe.Infrastructure.Persistence;

namespace PrivacyPipe.Infrastructure.Brokers;

public sealed class BrokerRegistryRepository(PrivacyPipeDbContext context) : IBrokerRegistry
{
    public async Task<RegistryImportResult> ImportAsync(RegistryImport batch, CancellationToken ct)
    {
        await using var transaction = await context.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
        int organizations = 0, sites = 0, unchanged = 0;
        try
        {
            foreach (BrokerOrganization org in batch.Organizations)
            {
                string document = JsonSerializer.Serialize(org);
                var existing = await context.Set<BrokerOrganizationRow>().AsNoTracking()
                    .SingleOrDefaultAsync(row => row.Id == org.Id.Value, ct);
                if (existing is not null)
                {
                    if (existing.Document != document)
                    {
                        throw new RegistryConflictException();
                    }

                    unchanged++;
                    continue;
                }

                context.Set<BrokerOrganizationRow>().Add(new BrokerOrganizationRow { Id = org.Id.Value, Document = document });
                foreach (BrokerAlias alias in org.Aliases)
                {
                    if (await context.Set<BrokerAliasRow>().AnyAsync(row => row.Key == alias.Key, ct))
                    {
                        throw new RegistryConflictException();
                    }

                    context.Set<BrokerAliasRow>().Add(new BrokerAliasRow { Key = alias.Key, OrganizationId = org.Id.Value });
                }

                organizations++;
            }

            await context.SaveChangesAsync(ct);
            foreach (BrokerSite site in batch.Sites)
            {
                string document = JsonSerializer.Serialize(site);
                var existing = await context.Set<BrokerSiteRow>().AsNoTracking()
                    .SingleOrDefaultAsync(row => row.Id == site.Id.Value, ct);
                if (existing is not null)
                {
                    if (existing.Document != document)
                    {
                        throw new RegistryConflictException();
                    }

                    unchanged++;
                    continue;
                }

                if (!await context.Set<BrokerOrganizationRow>().AnyAsync(row => row.Id == site.OrganizationId.Value, ct) ||
                    await context.Set<BrokerSiteRow>().AnyAsync(row => row.Host == site.Host, ct))
                {
                    throw new RegistryConflictException();
                }

                context.Set<BrokerSiteRow>().Add(new BrokerSiteRow
                {
                    Id = site.Id.Value,
                    OrganizationId = site.OrganizationId.Value,
                    Host = site.Host,
                    Document = document,
                });
                sites++;
            }

            await context.SaveChangesAsync(ct);
            await transaction.CommitAsync(ct);
            return new RegistryImportResult(organizations, sites, unchanged);
        }
        catch (Exception error) when (IsRegistryConflict(error))
        {
            throw new RegistryConflictException();
        }
        finally
        {
            context.ChangeTracker.Clear();
        }
    }

    public async Task<BrokerSite?> FindSiteAsync(BrokerSiteId id, CancellationToken ct)
    {
        string? document = await context.Set<BrokerSiteRow>().AsNoTracking().Where(row => row.Id == id.Value)
            .Select(row => row.Document).SingleOrDefaultAsync(ct);
        return document is null ? null : Deserialize(document);
    }

    public async Task<BrokerOrganizationId?> FindVerifiedAliasAsync(string key, CancellationToken ct)
    {
        string? id = await context.Set<BrokerAliasRow>().AsNoTracking().Where(row => row.Key == key)
            .Select(row => row.OrganizationId).SingleOrDefaultAsync(ct);
        return id is null ? null : new BrokerOrganizationId(id);
    }

    public async Task<IReadOnlyList<BrokerSite>> ListSitesAsync(int offset, int limit, CancellationToken ct)
    {
        var documents = await context.Set<BrokerSiteRow>().AsNoTracking().OrderBy(row => row.Id)
            .Skip(offset).Take(limit).Select(row => row.Document).ToListAsync(ct);
        return documents.Select(Deserialize).ToArray();
    }

    private static bool IsRegistryConflict(Exception error)
    {
        var postgres = error as PostgresException ?? (error as DbUpdateException)?.InnerException as PostgresException;
        return postgres?.SqlState is PostgresErrorCodes.UniqueViolation or PostgresErrorCodes.ForeignKeyViolation
            or PostgresErrorCodes.SerializationFailure;
    }

    private static BrokerSite Deserialize(string document) =>
        JsonSerializer.Deserialize<BrokerSite>(document) ?? throw new InvalidOperationException("Invalid stored registry metadata.");
}
