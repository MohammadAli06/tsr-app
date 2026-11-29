using System.Text;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Tsr.Search.Api.Domain;
using Tsr.Shared.Api;

namespace Tsr.Search.Api.Features.V1Events;

// Slice: POST /api/v1/events -> records one anonymous search_click event (the website's result-click beacon) in the index tsr-analytics, and answers 204.
// Public: no caller, no permission. A port of tsr-web web/src/app/api/v1/events/route.ts; that code is the rule, quirks kept:
//   - the rate limit runs first (120 a minute per client, its own bucket), then the body is read as TEXT whatever its content type (navigator.sendBeacon posts text/plain), then checked (domain/SearchAnalytics.cs, ClickEvent.TryParse).
//   - the answers have NO body: 204 accepted, 400 malformed, 429 too many (with Retry-After only). Not the {success, data} shapes: tsr-web sends none here.
//   - the write is fire and forget (SearchAnalytics): a failure of Elasticsearch is never the caller's. Nothing of the caller (address, cookie, user agent) is stored.
//   - bound the website does not have (deliberate, plan 3.10): a body over 16 KB is a 400 before it is parsed.
// Contract: spec/api.yaml. Behaviour: spec/tests/v1-events.hurl, domain/SearchAnalytics.Tests.cs.

internal static class V1EventsSlice
{
    public const string Bucket = "v1-events";

    public const int MaxRequests = 120;

    public const int WindowSeconds = 60;

    public const int MaxBodyBytes = 16 * 1024;

    public static IEndpointRouteBuilder MapV1Events(this IEndpointRouteBuilder routes)
    {
        routes.MapPost("/api/v1/events", HandleAsync).WithV1Failures();
        return routes;
    }

    private static async Task<IResult> HandleAsync(HttpContext context, MemberRateLimit limiter, SearchAnalytics analytics, CancellationToken ct)
    {
        WebsiteV1.AddFixedHeaders(context.Response);
        var key = ClientAddress.RateKey(context);
        if (!limiter.Allow(Bucket, key, MaxRequests, WindowSeconds))
        {
            context.Response.Headers.RetryAfter = limiter.RetryAfterSeconds(Bucket, key, WindowSeconds).ToString(System.Globalization.CultureInfo.InvariantCulture);
            return Results.StatusCode(StatusCodes.Status429TooManyRequests);
        }

        var body = await ReadBodyAsync(context.Request, ct);
        if (body is null || !ClickEvent.TryParse(body, out var click))
        {
            return Results.StatusCode(StatusCodes.Status400BadRequest);
        }

        analytics.RecordClick(click!);
        return Results.NoContent();
    }

    // The body as text, or null when it is longer than the limit (ours, or the server's: its read throws BadHttpRequestException, which must not become a 500).
    private static async Task<string?> ReadBodyAsync(HttpRequest request, CancellationToken ct)
    {
        var buffer = new byte[MaxBodyBytes + 1];
        var read = 0;
        try
        {
            while (read < buffer.Length)
            {
                var count = await request.Body.ReadAsync(buffer.AsMemory(read), ct);
                if (count == 0)
                {
                    return Encoding.UTF8.GetString(buffer, 0, read);
                }

                read += count;
            }
        }
        catch (BadHttpRequestException)
        {
            return null;
        }

        return null;
    }
}
