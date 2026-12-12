using System.Globalization;
using System.Text;
using AspNet.Security.OAuth.Discord;
using ExcelBotCs.Authorization;
using ExcelBotCs.Models.Config;
using ExcelBotCs.Models.Discord;
using ExcelBotCs.Services;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;

namespace ExcelBotCs.Extensions;

public static class AuthenticationExtensions
{
    public static IServiceCollection AddAppAuthentication(this IServiceCollection services,
        IConfiguration configuration)
    {
        var auth = services
            .AddAuthentication(options =>
            {
                options.DefaultScheme = CookieAuthenticationDefaults.AuthenticationScheme;
                options.DefaultChallengeScheme = DiscordAuthenticationDefaults.AuthenticationScheme;
            });

        auth.AddDiscord(options =>
        {
            var oauthProviders = configuration.GetSection("OAuthProviders").Get<OAuthProviders>();
            var discordOptions = oauthProviders!.Providers["Discord"];
            options.ClientId = discordOptions.ClientId;
            options.ClientSecret = discordOptions.ClientSecret;
            options.CallbackPath = discordOptions.CallBack;
            options.SaveTokens = true;

            options.CorrelationCookie.SameSite = SameSiteMode.Lax;
            options.CorrelationCookie.SecurePolicy = CookieSecurePolicy.SameAsRequest;

            options.ClaimActions.MapCustomJson("urn:discord:avatar:url", user =>
                string.Format(
                    CultureInfo.InvariantCulture,
                    "https://cdn.discordapp.com/avatars/{0}/{1}.{2}",
                    user.GetString("id"),
                    user.GetString("avatar"),
                    user.GetString("avatar")!.StartsWith("a_") ? "gif" : "png"));

            options.Scope.Add("identify");

            // Removed roles to read on which server users are and certain information since we don'T use that info.
            // Leaving this in for now in case we do end up needing it. 
            // options.Scope.Add("guilds");
            // options.Scope.Add("guilds.members.read");

            options.Events.OnRemoteFailure = ctx =>
            {
                ctx.HandleResponse();

                var logger = ctx.HttpContext.RequestServices
                    .GetRequiredService<ILoggerFactory>()
                    .CreateLogger("DiscordOAuth");

                var errorCode = ctx.Request.Query["error"].ToString();
                var errorDescription = ctx.Request.Query["error_description"].ToString();

                var cancelled = string.Equals(errorCode, "access_denied", StringComparison.OrdinalIgnoreCase);
                if (cancelled)
                    logger.LogInformation("User cancelled Discord OAuth login");
                else
                    logger.LogWarning(ctx.Failure,
                        "Discord OAuth remote failure. Error: {Error}, Description: {Description}",
                        string.IsNullOrEmpty(errorCode) ? "none" : errorCode,
                        string.IsNullOrEmpty(errorDescription) ? "none" : errorDescription);

                ctx.Response.Redirect(LoginErrors.LoginUrl(cancelled ? LoginErrors.AccessDenied : LoginErrors.OAuthFailed));
                return Task.CompletedTask;
            };
        });

        auth.AddCookie(options =>
        {
            options.Cookie.Name = "DiscordAuth";
            options.LoginPath = "/login";
            options.LogoutPath = "/logout";

            // Set the cookie expiration time to something long
            // so members don't have to re-authenticate every time they visit the website
            options.ExpireTimeSpan = TimeSpan.FromDays(24);

            // Keep the user logged in as long as they are active
            options.SlidingExpiration = true;

            options.Cookie.SameSite = SameSiteMode.Lax;
            // Use SameAsRequest to allow cookies over HTTP in local dev; consider Always for production behind HTTPS
            options.Cookie.SecurePolicy = CookieSecurePolicy.SameAsRequest;

            options.Events = new CookieAuthenticationEvents
            {
                OnRedirectToLogin = ctx =>
                {
                    // For API/AJAX, return 401; for normal browser navigations, redirect to root
                    var accept = ctx.Request.Headers["Accept"].ToString();
                    if (ctx.Request.Path.StartsWithSegments("/api") ||
                        accept.Contains("application/json", StringComparison.OrdinalIgnoreCase))
                    {
                        ctx.Response.StatusCode = StatusCodes.Status401Unauthorized;
                        return Task.CompletedTask;
                    }

                    ctx.Response.Redirect("/");
                    return Task.CompletedTask;
                },
                OnRedirectToAccessDenied = ctx =>
                {
                    var accept = ctx.Request.Headers["Accept"].ToString();
                    if (ctx.Request.Path.StartsWithSegments("/api") ||
                        accept.Contains("application/json", StringComparison.OrdinalIgnoreCase))
                    {
                        ctx.Response.StatusCode = StatusCodes.Status401Unauthorized;
                        return Task.CompletedTask;
                    }

                    ctx.Response.Redirect("/");
                    return Task.CompletedTask;
                }
            };
        });

        auth.AddJwtBearer(options =>
        {
            var env = Environment.GetEnvironmentVariable("ASPNETCORE_ENVIRONMENT")
                      ?? Environment.GetEnvironmentVariable("DOTNET_ENVIRONMENT");
            var isTesting = string.Equals(env, "Testing", StringComparison.OrdinalIgnoreCase);

            var jwtOptions = configuration.GetSection("Jwt").Get<JwtOptions>();
            if (jwtOptions is null) throw new InvalidOperationException("JwtOptions is not configured");

            if (isTesting)
            {
                // In tests, avoid any MongoDB access and use a simple symmetric key for JWT validation.
                // Tests use a custom auth scheme, so JWTs are typically not used, but we keep this safe.
                var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes("test-key-for-jwt-validation-32bytes"));
                options.TokenValidationParameters = new TokenValidationParameters
                {
                    ValidateIssuer = false,
                    ValidateAudience = false,
                    ValidateLifetime = false,
                    ValidateIssuerSigningKey = true,
                    IssuerSigningKey = key,
                    RequireSignedTokens = false
                };
                return;
            }

            // Ensure RSA key pair exists in MongoDB and use it for JWT validation (non-testing environments)
            var dbCfgLocal = configuration.GetSection("Database").Get<DatabaseOptions>()
                             ?? throw new InvalidOperationException("Database configuration missing");
            var rsaService = new RsaKeyService(new OptionsWrapper<DatabaseOptions>(dbCfgLocal));
            rsaService.EnsureRsaKeysPresent(jwtOptions, AppContext.BaseDirectory);
            var publicRsa = rsaService.GetPublicRsa();

            options.TokenValidationParameters = new TokenValidationParameters
            {
                ValidateIssuer = true,
                ValidateAudience = true,
                ValidateLifetime = true,
                ValidateIssuerSigningKey = true,
                ValidIssuer = jwtOptions.Issuer,
                ValidAudience = jwtOptions.Audience,
                IssuerSigningKey = new RsaSecurityKey(publicRsa),
                RequireSignedTokens = true
            };
        });

        return services;
    }
}