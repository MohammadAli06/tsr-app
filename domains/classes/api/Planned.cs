using Microsoft.AspNetCore.Routing;
using Tsr.Shared.Api;

namespace Tsr.Classes.Api;

/// <summary>
/// classes's operations whose slice is not built yet: placeholders that sign the caller in and answer 501 (shared/api/PlannedRoutes.cs).
/// Building a slice: delete its line here, set its state to built in docs/specs/initial-build/operations.csv. Deleted with the last line (issue 177, the claim link).
/// </summary>
internal static class Planned
{
    public static IEndpointRouteBuilder MapPlannedRoutes(this IEndpointRouteBuilder routes)
    {
        routes.MapPlanned(
            ("POST", "/admin/extra-students/{token}/claim-link"),
            ("GET", "/admin/extra-students/{token}/claim-link"),
            ("GET", "/claims/{code}"),
            ("POST", "/claims/{code}/accept"));
        return routes;
    }
}
