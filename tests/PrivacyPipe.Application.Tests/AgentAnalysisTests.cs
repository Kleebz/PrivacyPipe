using Microsoft.VisualStudio.TestTools.UnitTesting;
using PrivacyPipe.Application.Agents;

namespace PrivacyPipe.Application.Tests;

[TestClass]
public sealed class AgentAnalysisTests
{
    [TestMethod]
    [DataRow("{\"recommendation\":1,\"reason\":1}", AgentAnalysisStatus.Advisory)]
    [DataRow("{\"recommendation\":2,\"reason\":2}", AgentAnalysisStatus.Advisory)]
    [DataRow("{\"recommendation\":3,\"reason\":3}", AgentAnalysisStatus.InvalidOutput)]
    [DataRow("{\"recommendation\":1,\"reason\":1,\"command\":\"run arbitrary command\"}", AgentAnalysisStatus.InvalidOutput)]
    [DataRow("{\"recommendation\":1,\"reason\":1,\"reason\":1}", AgentAnalysisStatus.InvalidOutput)]
    [DataRow("{\"recommendation\":1,\"reason\":999}", AgentAnalysisStatus.InvalidOutput)]
    [DataRow("{\"recommendation\":\"send\",\"reason\":1}", AgentAnalysisStatus.InvalidOutput)]
    [DataRow("not-json", AgentAnalysisStatus.InvalidOutput)]
    public void OutputIsAnExactBoundedAdvisorySchema(string text, AgentAnalysisStatus expected)
    {
        var result = AgentOutputValidation.Parse(AgentAnalysisKind.MatchReview, new(AgentProviderStatus.Responded, text), 1024);
        Assert.AreEqual(expected, result.Status);
        Assert.AreEqual(expected == AgentAnalysisStatus.Advisory, result.Proposal is not null);
    }

    [TestMethod]
    public void BoundsAndProviderStatesAreExplicit()
    {
        Assert.AreEqual(AgentAnalysisStatus.InvalidOutput, AgentOutputValidation.Parse(AgentAnalysisKind.MatchReview,
            new(AgentProviderStatus.Responded, new string('a', 1025)), 1024).Status);
        Assert.AreEqual(AgentAnalysisStatus.Unavailable, AgentOutputValidation.Parse(AgentAnalysisKind.MatchReview,
            new(AgentProviderStatus.Unavailable), 1024).Status);
        Assert.AreEqual(AgentAnalysisStatus.ProviderQuota, AgentOutputValidation.Parse(AgentAnalysisKind.MatchReview,
            new(AgentProviderStatus.QuotaExceeded), 1024).Status);
        Assert.ThrowsExactly<ArgumentException>(() => new AgentLimits(perProfileDaily: 4, globalDaily: 3));
    }
}
