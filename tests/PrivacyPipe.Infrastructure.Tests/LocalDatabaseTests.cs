using Microsoft.EntityFrameworkCore;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Npgsql;
using PrivacyPipe.Infrastructure.Persistence;

[assembly: Parallelize(Scope = ExecutionScope.MethodLevel)]

namespace PrivacyPipe.Infrastructure.Tests;

[TestClass]
public sealed class LocalDatabaseTests
{
    [TestMethod]
    public async Task ConnectionIsBoundedAndLocal()
    {
        await using var context = new PrivacyPipeDbContext(
            LocalDatabase.CreateOptions(12345, "synthetic-development-fixture"));
        var builder = new NpgsqlConnectionStringBuilder(context.Database.GetConnectionString());

        Assert.AreEqual("127.0.0.1", builder.Host);
        Assert.AreEqual(12345, builder.Port);
        Assert.AreEqual(LocalDatabase.DatabaseName, builder.Database);
        Assert.AreEqual(LocalDatabase.AppRole, builder.Username);
        Assert.IsFalse(builder.IncludeErrorDetail);
        Assert.IsFalse(builder.LogParameters);
        Assert.IsFalse(builder.PersistSecurityInfo);
        Assert.AreEqual(5, builder.Timeout);
        Assert.AreEqual(30, builder.CommandTimeout);
    }

    [TestMethod]
    public void MissingPasswordFailsBeforeConnection()
    {
        var error = Assert.ThrowsExactly<InvalidOperationException>(
            () => LocalDatabase.CreateOptions(5432, ""));
        StringAssert.Contains(error.Message, "password is required");
    }
}
