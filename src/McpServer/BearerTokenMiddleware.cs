using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;

namespace McpServer;

/// <summary>
/// Requires "Authorization: Bearer &lt;token&gt;" on every request except GET /health, which answers "ok" and nothing else.
/// </summary>
public static class BearerTokenMiddleware
{
    public static IApplicationBuilder UseBearerToken(this IApplicationBuilder app, string token)
    {
        // Both sides hashed, so the comparison is constant-time whatever the lengths.
        var expected = SHA256.HashData(Encoding.UTF8.GetBytes(token));

        return app.Use(async (context, next) =>
        {
            if (context.Request.Path == "/health" && HttpMethods.IsGet(context.Request.Method))
            {
                context.Response.ContentType = "text/plain";
                await context.Response.WriteAsync("ok");
                return;
            }

            if (!IsAuthorized(context.Request.Headers.Authorization.ToString(), expected))
            {
                context.Response.StatusCode = StatusCodes.Status401Unauthorized;
                context.Response.Headers.WWWAuthenticate = "Bearer";
                return;
            }

            await next(context);
        });
    }

    private static bool IsAuthorized(string header, byte[] expectedHash)
    {
        const string Prefix = "Bearer ";
        var provided = header.StartsWith(Prefix, StringComparison.OrdinalIgnoreCase) ? header[Prefix.Length..].Trim() : string.Empty;
        return CryptographicOperations.FixedTimeEquals(SHA256.HashData(Encoding.UTF8.GetBytes(provided)), expectedHash);
    }
}
