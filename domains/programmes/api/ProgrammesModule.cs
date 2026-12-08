using System.Diagnostics.CodeAnalysis;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Tsr.Access.Api;
using Tsr.Shared.Api;

namespace Tsr.Programmes.Api;

public static class ProgrammesModule
{
    public static readonly IReadOnlyList<string> Dependencies = ["access", "platform", "membership", "classes", "identity"];

    [RequiresDynamicCode("Entity Framework migrations run in the JIT host.")]
    [RequiresUnreferencedCode("Entity Framework migrations require reflection.")]
    public static void AddProgrammesMigrations(this IServiceCollection services) =>
        services.AddDomainContext<ProgrammesContext>(ProgrammesContext.SchemaName);

    public static IServiceCollection AddProgrammes(this IServiceCollection services)
    {
        services.ConfigureHttpJsonOptions(options => options.SerializerOptions.TypeInfoResolverChain.Insert(0, ProgrammeJson.Default));
        return services.AddScoped<Tsr.Identity.Api.IMemberErasure, ProgrammeErasure>();
    }

    public static IEndpointRouteBuilder MapProgrammes(this IEndpointRouteBuilder routes)
    {
        var api = routes.MapGroup("/admin/programmes/{gender:int}").RequireMember();
        api.AddEndpointFilter(async (invocation, next) =>
        {
            var http = invocation.HttpContext;
            if (http.GetCaller() is not { } caller) return Problem.Unauthenticated();
            var permissions = http.RequestServices.GetRequiredService<Permissions>();
            if (!int.TryParse(http.Request.RouteValues["gender"]?.ToString(), out var gender) || gender is not (1 or 2) ||
                !await permissions.CanAsync(caller, "programme-attendance:record", AccessTarget.ForGender(gender), http.RequestAborted))
                return Problem.Detail(403, "Programme attendance is outside your scope.");
            return await next(invocation);
        });
        api.MapGet("", ProgrammeSetup.ListAsync);
        api.MapPost("", ProgrammeSetup.CreateAsync);
        api.MapGet("/members", ProgrammeSetup.SearchAsync);
        api.MapGet("/members/{token:int}/history", ProgrammeSetup.HistoryAsync);
        api.MapPost("/{programmeId:int}/rosters", ProgrammeSetup.CreateRosterAsync);
        var roster = api.MapGroup("/rosters/{rosterId:int}");
        roster.MapGet("", ProgrammeSetup.DetailsAsync);
        roster.MapPut("/members", ProgrammeSetup.ReplaceMembersAsync);
        roster.MapPost("/sessions", ProgrammeSetup.SessionAsync);
        roster.MapGet("/workbook", WorkbookRoutes.DownloadAsync);
        roster.MapPost("/preview", WorkbookRoutes.PreviewAsync);
        roster.MapPost("/confirm", WorkbookRoutes.ConfirmAsync);
        return routes;
    }
}

internal sealed class ProgrammeErasure : Tsr.Identity.Api.IMemberErasure
{
    public async Task EraseAsync(DbTx tx, int token, CancellationToken ct)
    {
        await tx.ExecuteAsync($"delete from programmes.previews where roster_id in (select s.roster_id from programmes.attendance a join programmes.sessions s on s.id=a.session_id where a.token={token}) or user_id in (select user_id from membership.v_members where token={token})", ct);
        await tx.ExecuteAsync($"delete from programmes.attendance where token={token}", ct);
        await tx.ExecuteAsync($"delete from programmes.members where token={token}", ct);
    }
}
