using System.Security.Claims;
using System.Text.RegularExpressions;
using PrivacyPipe.Application.Dashboard;
using PrivacyPipe.Domain.Profiles;
using PrivacyPipe.Infrastructure.Dashboard;

namespace PrivacyPipe.Api.Dashboard;

internal static partial class DashboardEndpoints
{
    internal static void MapDashboardEndpoints(this WebApplication app)
    {
        var group = app.MapGroup("/api/dashboard").RequireAuthorization("OperatorOnly");
        group.MapGet("", async (ClaimsPrincipal user, DashboardReadService service, CancellationToken ct) =>
            await service.OverviewAsync(Owner(user), ct)).Produces<DashboardOverview>();
        group.MapGet("/cases/{id:guid}", async (Guid id, ClaimsPrincipal user, DashboardReadService service, CancellationToken ct) =>
            await service.HistoryAsync(Owner(user), id, ct) is { } value ? Results.Ok(value) : Results.NotFound())
            .Produces<DashboardCaseHistory>().Produces(404);

        var root = Path.Combine(app.Environment.ContentRootPath, "wwwroot", "dashboard");
        if (!Directory.Exists(root)) root = Path.Combine(AppContext.BaseDirectory, "wwwroot", "dashboard");
        app.MapGet("/", (HttpContext context) =>
        {
            context.Response.Headers.ContentSecurityPolicy = "default-src 'none'; script-src 'self'; style-src 'self'; connect-src 'self'; img-src 'self'; base-uri 'none'; frame-ancestors 'none'; form-action 'none'";
            context.Response.Headers["Referrer-Policy"] = "no-referrer";
            return StaticFile(Path.Combine(root, "index.html"), "text/html; charset=utf-8");
        }).AllowAnonymous().ExcludeFromDescription();
        app.MapGet("/assets/{file}", (string file) =>
            Asset().IsMatch(file) ? StaticFile(Path.Combine(root, "assets", file),
                file.EndsWith(".js", StringComparison.Ordinal) ? "text/javascript; charset=utf-8" : "text/css; charset=utf-8") : Results.NotFound())
            .AllowAnonymous().ExcludeFromDescription();
    }

    private static IResult StaticFile(string path, string contentType)
    {
        var file = new FileInfo(path);
        return file.Exists && file.LinkTarget is null && file.Length <= 4 * 1024 * 1024
            ? Results.File(path, contentType) : Results.NotFound();
    }

    private static OperatorId Owner(ClaimsPrincipal user) => new(Guid.Parse(user.FindFirstValue(ClaimTypes.NameIdentifier)!));

    [GeneratedRegex("^index-[A-Za-z0-9_-]{8,32}\\.(js|css)$", RegexOptions.CultureInvariant)]
    private static partial Regex Asset();
}
