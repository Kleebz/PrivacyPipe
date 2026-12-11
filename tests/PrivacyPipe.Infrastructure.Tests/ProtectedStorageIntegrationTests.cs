using System.Text;
using Microsoft.EntityFrameworkCore;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PrivacyPipe.Application.Profiles;
using PrivacyPipe.Domain.Evidence;
using PrivacyPipe.Domain.Profiles;
using PrivacyPipe.Infrastructure.Evidence;
using PrivacyPipe.Infrastructure.Persistence;
using PrivacyPipe.Infrastructure.Profiles;
using PrivacyPipe.Infrastructure.Protection;

namespace PrivacyPipe.Infrastructure.Tests;

[TestClass]
[TestCategory("Integration")]
public sealed class ProtectedStorageIntegrationTests
{
    [TestMethod]
    public async Task ProfileAndEvidenceAreProtectedScopedAndAuditedWithoutRawLogs()
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        CancellationToken ct = timeout.Token;
        List<string> logs = [];
        await using var context = await TestDatabase.OpenVerifiedAsync(ct, logs.Add);
        using var keys = TestProtectionKeys.Create();
        var protector = new AuthenticatedPayloadProtector(keys);
        var service = new ProfileService(new ProfileRepository(context, protector, TimeProvider.System), TimeProvider.System);
        var evidenceStore = new ProtectedEvidenceStore(context, protector, TimeProvider.System);
        var owner = new OperatorId(Guid.NewGuid());
        var other = new OperatorId(Guid.NewGuid());

        const string privateName = "Fixture Encrypted Name";
        const string privateReference = "synthetic-evidence-reference";
        var profile = await service.CreateAsync(owner, AuthorizationKind.Self, ProfileScope.Discovery,
            true, new ProfileDetails(privateName), ct);
        var second = await service.CreateAsync(owner, AuthorizationKind.Self, ProfileScope.Discovery,
            true, new ProfileDetails("Another Fixture"), ct);
        var id = await evidenceStore.AddAsync(owner, profile.Id, EvidenceCategory.Discovery, privateReference, ct);
        Assert.IsNotNull(id);
        Assert.IsNotNull(await service.GetAsync(owner, profile.Id, ct));
        Assert.IsNull(await service.GetAsync(other, profile.Id, ct));
        Assert.IsNull(await evidenceStore.GetAsync(other, profile.Id, id.Value, ct));
        Assert.IsNull(await evidenceStore.GetAsync(owner, second.Id, id.Value, ct));
        Assert.IsNull(await evidenceStore.AddAsync(other, profile.Id, EvidenceCategory.Discovery, "Synthetic denied", ct));

        var evidence = await evidenceStore.GetAsync(owner, profile.Id, id.Value, ct);
        Assert.IsNotNull(evidence);
        Assert.AreEqual(privateReference, evidence.Reference);
        Assert.DoesNotContain(privateReference, evidence.ToString());

        byte[] storedProfile = await ReadBytesAsync(context,
            """SELECT "ProtectedPayload" FROM privacypipe.profiles WHERE "Id" = @id""", profile.Id.Value, ct);
        byte[] storedEvidence = await ReadBytesAsync(context,
            """SELECT "ProtectedPayload" FROM privacypipe.evidence_references WHERE "Id" = @id""", id.Value.Value, ct);
        Assert.IsTrue(storedProfile.AsSpan().StartsWith("PP01"u8));
        Assert.IsTrue(storedEvidence.AsSpan().StartsWith("PP01"u8));
        Assert.IsTrue(storedProfile.AsSpan().IndexOf(Encoding.UTF8.GetBytes(privateName)) < 0);
        Assert.IsTrue(storedEvidence.AsSpan().IndexOf(Encoding.UTF8.GetBytes(privateReference)) < 0);

        await service.RevokeAsync(owner, profile.Id, ct);
        Assert.IsNull(await evidenceStore.GetAsync(owner, profile.Id, id.Value, ct));
        Assert.IsNull(await evidenceStore.AddAsync(owner, profile.Id, EvidenceCategory.Discovery, "Synthetic revoked", ct));

        await using var command = context.Database.GetDbConnection().CreateCommand();
        command.CommandText = """
            SELECT count(*) FILTER (WHERE "Outcome" = 1), count(*) FILTER (WHERE "Outcome" = 2)
            FROM privacypipe.protected_access_audit
            WHERE "ProfileId" = @id
            """;
        AddId(command, profile.Id.Value);
        await using var reader = await command.ExecuteReaderAsync(ct);
        Assert.IsTrue(await reader.ReadAsync(ct));
        Assert.IsGreaterThan(0, reader.GetInt64(0));
        Assert.IsGreaterThan(0, reader.GetInt64(1));
        string captured = string.Join('\n', logs);
        Assert.DoesNotContain(privateName, captured);
        Assert.DoesNotContain(privateReference, captured);
    }

    [TestMethod]
    public async Task MissingKeyRejectsStoredProfileAndRecordsFailure()
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        CancellationToken ct = timeout.Token;
        await using var context = await TestDatabase.OpenVerifiedAsync(ct);
        using var keys = TestProtectionKeys.Create(1);
        using var otherKeys = TestProtectionKeys.Create(2);
        var owner = new OperatorId(Guid.NewGuid());
        var original = new ProfileService(new ProfileRepository(context, new AuthenticatedPayloadProtector(keys),
            TimeProvider.System), TimeProvider.System);
        var lost = new ProfileService(new ProfileRepository(context, new AuthenticatedPayloadProtector(otherKeys),
            TimeProvider.System), TimeProvider.System);
        const string name = "Fixture Missing Key";
        var profile = await original.CreateAsync(owner, AuthorizationKind.Self, ProfileScope.Discovery,
            true, new ProfileDetails(name), ct);
        var error = await Assert.ThrowsExactlyAsync<ProtectedStorageException>(() => lost.GetAsync(owner, profile.Id, ct));
        Assert.DoesNotContain(name, error.ToString());

        await using var command = context.Database.GetDbConnection().CreateCommand();
        command.CommandText = """
            SELECT count(*) FROM privacypipe.protected_access_audit
            WHERE "ProfileId" = @id AND "Outcome" = 3
            """;
        AddId(command, profile.Id.Value);
        Assert.AreEqual(1L, (long)(await command.ExecuteScalarAsync(ct))!);
    }

    private static async Task<byte[]> ReadBytesAsync(PrivacyPipeDbContext context, string sql, Guid id, CancellationToken ct)
    {
        await using var command = context.Database.GetDbConnection().CreateCommand();
        command.CommandText = sql;
        AddId(command, id);
        return (byte[])(await command.ExecuteScalarAsync(ct))!;
    }

    private static void AddId(System.Data.Common.DbCommand command, Guid id)
    {
        var parameter = command.CreateParameter();
        parameter.ParameterName = "id";
        parameter.Value = id;
        command.Parameters.Add(parameter);
    }
}
