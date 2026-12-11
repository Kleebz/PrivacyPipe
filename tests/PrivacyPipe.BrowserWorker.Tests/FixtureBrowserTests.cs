using Microsoft.VisualStudio.TestTools.UnitTesting;
using PrivacyPipe.Application.Browser;

namespace PrivacyPipe.BrowserWorker.Tests;

[TestClass]
[TestCategory("Integration")]
[TestCategory("BrowserIntegration")]
public sealed class FixtureBrowserTests
{
    [TestMethod]
    [DataRow(BrowserFixtureScenario.FormPreview, BrowserFixtureOutcome.PreviewPrepared)]
    [DataRow(BrowserFixtureScenario.Challenge, BrowserFixtureOutcome.ChallengeDetected)]
    [DataRow(BrowserFixtureScenario.UnexpectedNavigation, BrowserFixtureOutcome.NavigationDenied)]
    [DataRow(BrowserFixtureScenario.Unavailable, BrowserFixtureOutcome.RetryableFailure)]
    public async Task ActualHeadlessBrowserNeverNeedsExternalNetwork(BrowserFixtureScenario scenario, BrowserFixtureOutcome expected)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        var runner = new FixtureBrowserRunner(TimeProvider.System);
        var task = new BrowserFixtureTask(Guid.NewGuid(), scenario, Guid.NewGuid(), DateTimeOffset.UtcNow.AddMinutes(1));
        Assert.AreEqual(expected, await runner.PreviewAsync(task, timeout.Token));
        if (scenario == BrowserFixtureScenario.Unavailable)
        {
            // Explicit local retry of an inert task, using the same opaque checkpoint and a new context.
            Assert.AreEqual(expected, await runner.PreviewAsync(task, timeout.Token));
        }
    }

    [TestMethod]
    public async Task ExpiredCheckpointNeverStartsBrowser()
    {
        var task = new BrowserFixtureTask(Guid.NewGuid(), BrowserFixtureScenario.FormPreview, Guid.NewGuid(), DateTimeOffset.UtcNow.AddMinutes(-1));
        Assert.AreEqual(BrowserFixtureOutcome.NavigationDenied, await new FixtureBrowserRunner(TimeProvider.System).PreviewAsync(task, CancellationToken.None));
    }
}
