using Microsoft.Playwright;
using PrivacyPipe.Application.Browser;

namespace PrivacyPipe.BrowserWorker;

/// <summary>Inert, fixed fictional page previews. No caller-supplied URL, script, identity, session cookie, submit or upload.</summary>
public sealed class FixtureBrowserRunner(TimeProvider clock)
{
    private const string FixtureUrl = "https://browser.fixture.invalid/preview";

    public async Task<BrowserFixtureOutcome> PreviewAsync(BrowserFixtureTask task, CancellationToken ct)
    {
        if (task.Id == Guid.Empty || task.SessionReference == Guid.Empty || !Enum.IsDefined(task.Scenario) ||
            task.ExpiresAt <= clock.GetUtcNow())
            return BrowserFixtureOutcome.NavigationDenied;

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(15));
        var token = timeout.Token;
        int denied = 0;
        try
        {
            using var playwright = await Playwright.CreateAsync().WaitAsync(token);
            await using var browser = await playwright.Chromium.LaunchAsync(new()
            {
                Headless = true,
                Timeout = 10000,
            }).WaitAsync(token);
            await using var context = await browser.NewContextAsync(new()
            {
                Offline = true,
                JavaScriptEnabled = false,
                ServiceWorkers = ServiceWorkerPolicy.Block,
                AcceptDownloads = false
            }).WaitAsync(token);
            context.SetDefaultTimeout(4000);
            await context.RouteAsync("**/*", async route =>
            {
                if (route.Request.Url != FixtureUrl || route.Request.Method != "GET" || !route.Request.IsNavigationRequest)
                {
                    Interlocked.Exchange(ref denied, 1);
                    await route.AbortAsync();
                    return;
                }
                if (task.Scenario == BrowserFixtureScenario.Unavailable)
                    await route.AbortAsync();
                else
                    await route.FulfillAsync(new()
                    {
                        ContentType = "text/html",
                        Body = PageFor(task.Scenario),
                        Headers = new Dictionary<string, string> { ["Content-Security-Policy"] = "default-src 'none'; form-action 'none'; base-uri 'none'" }
                    });
            }).WaitAsync(token);
            var page = await context.NewPageAsync().WaitAsync(token);
            await page.GotoAsync(FixtureUrl).WaitAsync(token);
            if (await page.Locator("[data-fixture-challenge]").CountAsync().WaitAsync(token) != 0)
                return BrowserFixtureOutcome.ChallengeDetected; // Stop, never enter or solve challenge.
            if (task.Scenario == BrowserFixtureScenario.UnexpectedNavigation)
            {
                // One deliberately disallowed fictional navigation exercises the closed route guard.
                await page.GotoAsync("https://blocked.fixture.invalid/").WaitAsync(token);
                return BrowserFixtureOutcome.NavigationDenied;
            }

            var field = page.GetByLabel("Fixture reference");
            await field.FillAsync("SYNTHETIC-ONLY").WaitAsync(token);
            return await field.InputValueAsync().WaitAsync(token) == "SYNTHETIC-ONLY" && denied == 0
                ? BrowserFixtureOutcome.PreviewPrepared : BrowserFixtureOutcome.NavigationDenied;
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
        catch (OperationCanceledException) { return BrowserFixtureOutcome.RetryableFailure; }
        catch (PlaywrightException)
        {
            // Never surface browser exception strings; they may include a URL or page text.
            return denied != 0 ? BrowserFixtureOutcome.NavigationDenied : BrowserFixtureOutcome.RetryableFailure;
        }
    }

    private static string PageFor(BrowserFixtureScenario scenario) => scenario switch
    {
        BrowserFixtureScenario.Challenge => "<!doctype html><main data-fixture-challenge>Fictional human action required.</main>",
        BrowserFixtureScenario.UnexpectedNavigation => "<!doctype html><main>Fictional unexpected redirect.</main>",
        _ => "<!doctype html><main><label>Fixture reference<input type='text'></label></main>"
    };
}
