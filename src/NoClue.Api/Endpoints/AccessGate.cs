using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;

namespace NoClue.Api.Endpoints;

/// <summary>
/// One shared access password for the whole app (private preview). The password lives only in
/// configuration (<c>Access:Password</c> — appsettings.Local.json locally, app setting
/// <c>Access__Password</c> on Azure), never in git. A correct password issues a signed auth cookie;
/// every /api endpoint except /api/auth/* and /api/health requires it.
/// Without a configured password the gate is open in Development and closed everywhere else.
/// </summary>
public static class AccessGate
{
    const string Scheme = CookieAuthenticationDefaults.AuthenticationScheme;

    public static IServiceCollection AddAccessGate(this IServiceCollection services)
    {
        services.AddAuthentication(Scheme).AddCookie(Scheme, o =>
        {
            o.Cookie.Name = "noclue_access";
            o.Cookie.HttpOnly = true;
            o.Cookie.SameSite = SameSiteMode.Lax;
            o.Cookie.SecurePolicy = CookieSecurePolicy.SameAsRequest;
            o.ExpireTimeSpan = TimeSpan.FromDays(14);
            o.SlidingExpiration = true;
            // API: answer 401/403 instead of redirecting to a login page
            o.Events.OnRedirectToLogin = ctx => { ctx.Response.StatusCode = StatusCodes.Status401Unauthorized; return Task.CompletedTask; };
            o.Events.OnRedirectToAccessDenied = ctx => { ctx.Response.StatusCode = StatusCodes.Status403Forbidden; return Task.CompletedTask; };
        });
        services.AddAuthorization();
        return services;
    }

    static string? Password(IConfiguration cfg) => cfg["Access:Password"] is { Length: > 0 } p ? p : null;

    /// <summary>True when /api must be protected (a password is configured, or we are not in Development).</summary>
    public static bool Enabled(IConfiguration cfg, IWebHostEnvironment env) => Password(cfg) is not null || !env.IsDevelopment();

    public static void MapAccessEndpoints(this RouteGroupBuilder api, bool enabled)
    {
        var auth = api.MapGroup("/auth").AllowAnonymous();

        auth.MapGet("/me", (HttpContext http) =>
            Results.Ok(new { enabled, authenticated = !enabled || http.User.Identity?.IsAuthenticated == true }));

        auth.MapPost("/login", async (LoginRequest req, HttpContext http, IConfiguration cfg) =>
        {
            var expected = Password(cfg);
            if (expected is null)
                return Results.Problem("Access password is not configured on the server.", statusCode: 503);

            if (!SameSecret(req.Password ?? "", expected))
            {
                await Task.Delay(700); // slow down guessing
                return Results.Problem("Wrong password.", statusCode: 401);
            }

            var identity = new ClaimsIdentity([new Claim(ClaimTypes.Name, "bid-team")], Scheme);
            await http.SignInAsync(Scheme, new ClaimsPrincipal(identity), new AuthenticationProperties { IsPersistent = true });
            return Results.Ok(new { authenticated = true });
        });

        auth.MapPost("/logout", async (HttpContext http) =>
        {
            await http.SignOutAsync(Scheme);
            return Results.Ok(new { authenticated = false });
        });
    }

    static bool SameSecret(string given, string expected) =>
        CryptographicOperations.FixedTimeEquals(SHA256.HashData(Encoding.UTF8.GetBytes(given)), SHA256.HashData(Encoding.UTF8.GetBytes(expected)));

    public record LoginRequest(string? Password);
}
