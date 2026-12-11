using System.Net;
using System.Security.Claims;
using System.Text.Json;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.EntityFrameworkCore;
using Microsoft.OpenApi;
using Npgsql;
using PrivacyPipe.Api.Auth;
using PrivacyPipe.Api.Dashboard;
using PrivacyPipe.Api.Discovery;
using PrivacyPipe.Api.Mcp;
using PrivacyPipe.Api.Profiles;
using PrivacyPipe.Api.Review;
using PrivacyPipe.Application;
using PrivacyPipe.Application.Evidence;
using PrivacyPipe.Application.Policy;
using PrivacyPipe.Application.Profiles;
using PrivacyPipe.Domain.Profiles;
using PrivacyPipe.Infrastructure.Brokers;
using PrivacyPipe.Infrastructure.Dashboard;
using PrivacyPipe.Infrastructure.Discovery;
using PrivacyPipe.Infrastructure.Evidence;
using PrivacyPipe.Infrastructure.Maintenance;
using PrivacyPipe.Infrastructure.Monitoring;
using PrivacyPipe.Infrastructure.Notifications;
using PrivacyPipe.Infrastructure.Paperwork;
using PrivacyPipe.Infrastructure.Persistence;
using PrivacyPipe.Infrastructure.Policy;
using PrivacyPipe.Infrastructure.Profiles;
using PrivacyPipe.Infrastructure.Protection;
using PrivacyPipe.Infrastructure.Recovery;
using PrivacyPipe.Infrastructure.Retention;
using PrivacyPipe.Infrastructure.Review;

namespace PrivacyPipe.Api;

internal static class ApiHost
{
    internal static async Task<WebApplication> BuildAsync(WebApplicationBuilder builder,
        DbContextOptions<PrivacyPipeDbContext>? testDatabase = null)
    {
        var config = builder.Configuration;
        ValidateDryRun(config);
        if (builder.Environment.IsDevelopment())
        {
            throw new ApiConfigurationException("Development exception pages are not supported by the private API.");
        }

        if (config.GetSection("Kestrel:Endpoints").Exists())
        {
            throw new ApiConfigurationException("External Kestrel endpoint configuration is not supported.");
        }

        int port = ReadPort(config["PRIVACYPIPE_API_PORT"], 5080, testDatabase is not null);
        builder.WebHost.ConfigureKestrel(options =>
        {
            // Do not allow later configuration reloads to add public listeners.
            options.Configure(new ConfigurationBuilder().Build(), reloadOnChange: false);
            options.Listen(IPAddress.Loopback, port);
            options.Limits.MaxRequestBodySize = 128 * 1024;
            options.Limits.RequestHeadersTimeout = TimeSpan.FromSeconds(15);
        });

        // Request URLs, bodies, credentials and exception detail are not logged by this API.
        builder.Logging.AddFilter("Microsoft.AspNetCore", LogLevel.None);
        builder.Logging.AddFilter("Microsoft.EntityFrameworkCore", LogLevel.Warning);
        builder.Services.AddAuthentication("Bearer")
            .AddScheme<AuthenticationSchemeOptions, LocalBearerHandler>("Bearer", _ => { });
        builder.Services.AddAuthorization(options =>
        {
            options.FallbackPolicy = new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build();
            options.AddPolicy("McpReadOnly", policy => policy.RequireAuthenticatedUser().RequireRole(LocalCredentials.McpRole));
            options.AddPolicy("OperatorOnly", policy => policy.RequireAuthenticatedUser().RequireRole(LocalCredentials.OperatorRole));
        });
        builder.Services.AddSingleton(_ => LocalCredentials.Load(config));
        builder.Services.AddSingleton(_ => ProtectionKeyRing.LoadFromDirectory(
            config["PRIVACYPIPE_KEY_DIRECTORY"], config["PRIVACYPIPE_ACTIVE_KEY_VERSION"]));
        builder.Services.AddSingleton(TimeProvider.System);
        builder.Services.AddSingleton<AuthenticatedPayloadProtector>();
        builder.Services.AddSingleton<IProfilePayloadProtector>(services =>
            services.GetRequiredService<AuthenticatedPayloadProtector>());
        var database = testDatabase ?? ReadDatabase(config);
        builder.Services.AddScoped(_ => new PrivacyPipeDbContext(database));
        builder.Services.AddScoped<IProfileRepository, ProfileRepository>();
        builder.Services.AddScoped<ProfileService>();
        builder.Services.AddScoped<PendingActionStore>();
        builder.Services.AddScoped<RecurrenceJournal>();
        builder.Services.AddScoped<PaperworkService>();
        builder.Services.AddScoped<MaintenanceReportService>();
        builder.Services.AddScoped<LocalOpsStatusService>();
        builder.Services.AddScoped<DashboardReadService>();
        builder.Services.AddScoped<DashboardAuditService>();
        builder.Services.AddScoped<BrokerRegistryRepository>();
        builder.Services.AddScoped<DiscoveryRepository>();
        builder.Services.AddScoped<FixtureScanStore>();
        builder.Services.AddScoped<FixtureNotificationJournal>();
        builder.Services.AddSingleton(new PolicyLimits());
        builder.Services.AddScoped<LocalPolicyJournal>();
        builder.Services.AddScoped<ProfileExportService>();
        builder.Services.AddScoped<ProfilePurgeService>();
        var manifestDirectory = config["PRIVACYPIPE_DELETION_MANIFEST_DIRECTORY"];
        var manifestKey = config["PRIVACYPIPE_DELETION_MANIFEST_KEY_FILE"];
        if (manifestDirectory is not null || manifestKey is not null)
        {
            if (string.IsNullOrWhiteSpace(manifestDirectory) || string.IsNullOrWhiteSpace(manifestKey))
                throw new ApiConfigurationException("Independent deletion manifest needs private directory and key.");
            builder.Services.AddSingleton(new ProtectedDeletionManifestFile(manifestDirectory, manifestKey));
        }
        builder.Services.AddScoped<IEvidenceReferenceStore, ProtectedEvidenceStore>();

        builder.Services.AddOpenApi(options => options.AddDocumentTransformer((document, _, _) =>
        {
            document.Components ??= new OpenApiComponents();
            document.Components.SecuritySchemes ??= new Dictionary<string, IOpenApiSecurityScheme>();
            document.Components.SecuritySchemes["Bearer"] = new OpenApiSecurityScheme
            {
                Type = SecuritySchemeType.Http,
                Scheme = "bearer",
                Description = "Local operator or narrowly scoped service bearer credential.",
            };
            foreach (var path in document.Paths.Values)
            {
                if (path.Operations is null)
                {
                    continue;
                }

                foreach (var operation in path.Operations.Values)
                {
                    operation.Security ??= [];
                    operation.Security.Add(new OpenApiSecurityRequirement
                    {
                        [new OpenApiSecuritySchemeReference("Bearer", document)] = [],
                    });
                }
            }

            return Task.CompletedTask;
        }));

        var app = builder.Build();
        try
        {
            // Validate secrets before listening; the key material is disposed with the container.
            _ = app.Services.GetRequiredService<LocalCredentials>();
            _ = app.Services.GetRequiredService<ProtectionKeyRing>();
            await VerifyDatabaseAsync(app);
            if (app.Services.GetService<ProtectedDeletionManifestFile>() is { } manifest)
            {
                await using var scope = app.Services.CreateAsyncScope();
                using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
                await manifest.VerifySynchronizedAsync(scope.ServiceProvider.GetRequiredService<PrivacyPipeDbContext>(), timeout.Token);
            }
            ConfigurePipeline(app);
            return app;
        }
        catch
        {
            await app.DisposeAsync();
            throw;
        }
    }

    internal static void ValidateDryRun(IConfiguration config)
    {
        string? configured = config["PRIVACYPIPE_DRY_RUN"];
        if (configured is not null && (!bool.TryParse(configured, out bool enabled) || !enabled))
        {
            throw new ApiConfigurationException("Dry-run must remain enabled; outbound operations are not available.");
        }
    }

    private static int ReadPort(string? raw, int fallback, bool allowDynamic = false)
    {
        if (raw is null)
        {
            return fallback;
        }

        if (!int.TryParse(raw, out int port) || port < (allowDynamic ? 0 : 1) || port > 65535)
        {
            throw new ApiConfigurationException("Invalid local port configuration.");
        }

        return port;
    }

    internal static DbContextOptions<PrivacyPipeDbContext> ReadDatabase(IConfiguration config)
    {
        var path = config["PRIVACYPIPE_DB_APP_PASSWORD_FILE"];
        if (string.IsNullOrWhiteSpace(path))
        {
            throw new ApiConfigurationException("Configure a protected database application password file.");
        }

        if (OperatingSystem.IsWindows())
        {
            throw new ApiConfigurationException("Database credential file permissions require a supported Unix host.");
        }

        try
        {
            // Compose's bind-mounted password can be readable inside the container; its host directory must be private.
            LocalCredentials.RequirePrivate(Path.GetDirectoryName(Path.GetFullPath(path))!);
            var file = new FileInfo(path);
            if ((file.Attributes & FileAttributes.ReparsePoint) != 0 || file.Length is < 1 or > 4096)
            {
                throw new ApiConfigurationException("Database application password file is invalid.");
            }

            return LocalDatabase.CreateOptions(ReadPort(config["PRIVACYPIPE_DB_PORT"], 5432),
                File.ReadAllText(path).TrimEnd('\r', '\n'));
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException or InvalidOperationException)
        {
            throw new ApiConfigurationException("Database application credential or local configuration is invalid.");
        }
    }

    private static async Task VerifyDatabaseAsync(WebApplication app)
    {
        await using var scope = app.Services.CreateAsyncScope();
        var database = scope.ServiceProvider.GetRequiredService<PrivacyPipeDbContext>();
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        try
        {
            await database.Database.OpenConnectionAsync(timeout.Token);
            var applied = await database.Database.GetAppliedMigrationsAsync(timeout.Token);
            if (!database.Database.GetMigrations().SequenceEqual(applied))
            {
                throw new ApiConfigurationException("Database migration history differs from this API version. Review migrations before startup.");
            }
        }
        catch (Exception error) when (error is NpgsqlException or TimeoutException or OperationCanceledException)
        {
            throw new ApiConfigurationException("Could not verify the local database.");
        }
        finally
        {
            await database.Database.CloseConnectionAsync();
        }
    }

    private static void ConfigurePipeline(WebApplication app)
    {
        app.Use(async (context, next) =>
        {
            context.Response.Headers.CacheControl = "no-store";
            context.Response.Headers.XContentTypeOptions = "nosniff";
            if (context.Connection.RemoteIpAddress is not { } remote || !IPAddress.IsLoopback(remote) ||
                !(context.Request.Host.Host is "127.0.0.1" ||
                    string.Equals(context.Request.Host.Host, "localhost", StringComparison.OrdinalIgnoreCase)))
            {
                await Results.Problem(statusCode: StatusCodes.Status403Forbidden, title: "Local access only.").ExecuteAsync(context);
                return;
            }

            try
            {
                await next(context);
            }
            catch (OperationCanceledException) when (context.RequestAborted.IsCancellationRequested)
            {
                context.Abort();
            }
            catch (Exception error) when (!context.Response.HasStarted)
            {
                int status = error switch
                {
                    ProfileConflictException => StatusCodes.Status409Conflict,
                    ProtectedStorageException => StatusCodes.Status503ServiceUnavailable,
                    BadHttpRequestException bad => bad.StatusCode,
                    ArgumentException or JsonException => StatusCodes.Status400BadRequest,
                    _ => StatusCodes.Status500InternalServerError,
                };
                // Only an opaque request ID and error category, never exception strings or request data.
                if (status >= 500)
                {
                    app.Logger.LogWarning("API request failed ({Status}); request {RequestId}.", status, context.TraceIdentifier);
                }

                await Results.Problem(statusCode: status, title: Title(status)).ExecuteAsync(context);
            }
        });

        app.UseStatusCodePages(async status =>
            await Results.Problem(statusCode: status.HttpContext.Response.StatusCode,
                title: Title(status.HttpContext.Response.StatusCode)).ExecuteAsync(status.HttpContext));
        app.UseAuthentication();
        app.UseAuthorization();

        app.MapGet("/api/status", () => new ApiStatus(ProductInfo.Name, DryRun: true, OutboundEnabled: false))
            .RequireAuthorization();
        app.MapOpenApi().RequireAuthorization("OperatorOnly");
        app.MapProfileEndpoints();
        app.MapPendingActionEndpoints();
        app.MapDashboardEndpoints();
        app.MapOperationalEndpoints();
        app.MapFixtureDiscovery();
        app.MapMcpReadEndpoints();
        app.MapGet("/api/ops", async (LocalOpsStatusService ops, CancellationToken ct) => await ops.ReadAsync(ct))
            .RequireAuthorization("OperatorOnly");
        app.MapGet("/api/maintenance", async (ClaimsPrincipal user, MaintenanceReportService reports, int? days, CancellationToken ct) =>
            await reports.GenerateAsync(new OperatorId(Guid.Parse(user.FindFirstValue(ClaimTypes.NameIdentifier)!)), days ?? 30, ct))
            .RequireAuthorization("OperatorOnly");
    }

    private static string Title(int status) => status switch
    {
        400 => "Invalid request.",
        401 => "Authentication required.",
        403 => "Access denied.",
        404 => "Not found.",
        409 => "Profile changed. Reload before editing.",
        413 => "Request too large.",
        503 => "Protected storage unavailable.",
        _ => status >= 500 ? "Request failed." : "Request rejected.",
    };
}
