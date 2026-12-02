using System.Diagnostics.CodeAnalysis;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Npgsql;
using Tsr.Platform.Api.Domain;
using Tsr.Platform.Api.Features.AdminAccessLog;
using Tsr.Platform.Api.Features.AdminAccessLogDownload;
using Tsr.Platform.Api.Features.AdminFeedbackList;
using Tsr.Platform.Api.Features.AdminFeedbackMark;
using Tsr.Platform.Api.Features.AppVersion;
using Tsr.Platform.Api.Features.GeoCities;
using Tsr.Platform.Api.Features.GeoCountries;
using Tsr.Platform.Api.Features.GeoPostal;
using Tsr.Platform.Api.Features.Health;
using Tsr.Platform.Api.Features.ReleaseNotes;
using Tsr.Platform.Api.Features.SubmitFeedback;
using Tsr.Shared.Api;

namespace Tsr.Platform.Api;

/// <summary>
/// platform: app version, release notes, health, feedback, geo. Public interface of the module.
/// To add a slice: create features/&lt;slice&gt;/, register its handler in AddPlatform and map its
/// endpoint in MapPlatform (see .claude/skills/add-slice).
/// </summary>
public static class PlatformModule
{
    /// <summary>Other domain modules this one may use (domains/CLAUDE.md rule 7).</summary>
    public static readonly IReadOnlyList<string> Dependencies = ["access", "membership", "identity"];

    /// <summary>
    /// Registers platform's context and migrations for the migrate job only (Entity Framework is JIT only). The host calls it
    /// in migrate mode just before <see cref="AddPlatform"/>, so the migration order is unchanged.
    /// </summary>
    [RequiresUnreferencedCode("Entity Framework is JIT only: it reflects over the context.")]
    [RequiresDynamicCode("Entity Framework is JIT only: it reflects over the context.")]
    public static IServiceCollection AddPlatformMigrations(this IServiceCollection services)
    {
        services.AddDomainContext<PlatformContext>(PlatformContext.SchemaName);
        return services;
    }

    public static IServiceCollection AddPlatform(this IServiceCollection services)
    {
        services.AddTsrDataSource();
        services.AddScoped<SubmitFeedbackHandler>();
        services.AddSingleton<AppCatalogSource>();
        services.AddScoped<AppVersionHandler>();
        services.AddScoped<ReleaseNotesHandler>();
        services.TryAddSingleton<MemberRateLimit>();
        services.AddScoped<GeoGate>();
        services.AddScoped<GeoCountriesHandler>();
        services.AddScoped<GeoPostalHandler>();
        services.AddScoped<GeoCitiesHandler>();
        services.AddScoped(provider => new Lookups(provider.GetRequiredService<NpgsqlDataSource>()));
        services.AddScoped(provider => new Geo(provider.GetRequiredService<NpgsqlDataSource>(), provider.GetRequiredService<ILogger<Geo>>()));
        // The PDF renderer: Gotenberg over HTTP, 60 seconds and 50 MB at most per call (required setting TSR_GOTENBERG_URL, checked at start).
        GotenbergSettings.AddGotenbergSettings(services);
        services.AddHttpClient<IPdfRenderer, GotenbergRenderer>(client =>
        {
            client.Timeout = TimeSpan.FromSeconds(60);
            client.MaxResponseContentBufferSize = 50_000_000;
        });
        services.AddScoped(provider => new ReportExport(provider.GetRequiredService<IPdfRenderer>(), provider.GetRequiredService<ILogger<ReportExport>>()));
        return services;
    }

    public static IEndpointRouteBuilder MapPlatform(this IEndpointRouteBuilder routes)
    {
        routes.MapHealth();
        routes.MapSubmitFeedback();
        routes.MapAppVersion();
        routes.MapReleaseNotes();
        routes.MapGeoCountries();
        routes.MapGeoPostal();
        routes.MapGeoCities();
        routes.MapAdminAccessLog();
        routes.MapAdminAccessLogDownload();
        routes.MapAdminFeedbackList();
        routes.MapAdminFeedbackMark();
        return routes;
    }
}
