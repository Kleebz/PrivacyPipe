using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.Configuration;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PrivacyPipe.Api.Auth;

[assembly: Parallelize(Scope = ExecutionScope.MethodLevel)]

namespace PrivacyPipe.Api.Tests;

[TestClass]
public sealed class LocalAuthTests
{
    [TestMethod]
    public void MissingCredentialsFailClosed()
    {
        var config = new ConfigurationBuilder().Build();
        Assert.ThrowsExactly<ApiConfigurationException>(() => LocalCredentials.Load(config));
    }

    [TestMethod]
    public void OperatorServiceAndInvalidTokensAreDistinct()
    {
        using var secrets = new ApiTestSecrets();
        using var credentials = LocalCredentials.Load(secrets.Configuration());
        Assert.AreEqual((secrets.OperatorId, LocalCredentials.OperatorRole), credentials.Authenticate(secrets.OperatorToken));
        Assert.AreEqual((secrets.ServiceId, LocalCredentials.ServiceRole), credentials.Authenticate(secrets.ServiceToken));
        Assert.IsNull(credentials.Authenticate(new string('0', 64)));
        Assert.IsNull(credentials.Authenticate("invalid"));
        secrets.Settings["PRIVACYPIPE_SERVICE_TOKEN_FILE"] = secrets.Settings["PRIVACYPIPE_OPERATOR_TOKEN_FILE"];
        Assert.ThrowsExactly<ApiConfigurationException>(() => LocalCredentials.Load(secrets.Configuration()));
    }

    [TestMethod]
    public void TokenFilesMustNotBeReadableByOtherUsers()
    {
        if (OperatingSystem.IsWindows())
        {
            Assert.ThrowsExactly<ApiConfigurationException>(() => LocalCredentials.Load(new ConfigurationBuilder().Build()));
            return;
        }

        using var secrets = new ApiTestSecrets();
        File.SetUnixFileMode(secrets.Settings["PRIVACYPIPE_OPERATOR_TOKEN_FILE"]!,
            UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.GroupRead);
        Assert.ThrowsExactly<ApiConfigurationException>(() => LocalCredentials.Load(secrets.Configuration()));
    }

    [TestMethod]
    public void DryRunCannotBeDisabled()
    {
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["PRIVACYPIPE_DRY_RUN"] = "false" }).Build();
        Assert.ThrowsExactly<ApiConfigurationException>(() => ApiHost.ValidateDryRun(config));
        ApiHost.ValidateDryRun(new ConfigurationBuilder().Build());
    }

    [TestMethod]
    public async Task NonLocalEndpointConfigurationIsRejectedBeforeStartup()
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = "Production" });
        builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Kestrel:Endpoints:External:Url"] = "http://0.0.0.0:8099",
        });
        var error = await Assert.ThrowsExactlyAsync<ApiConfigurationException>(() => ApiHost.BuildAsync(builder));
        StringAssert.Contains(error.Message, "External Kestrel endpoint configuration");
    }
}
