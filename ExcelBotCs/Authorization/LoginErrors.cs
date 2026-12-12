namespace ExcelBotCs.Authorization;

/// <summary>
///     Machine-readable reasons a sign-in can fail. They travel to the SPA as <c>/login?error=&lt;code&gt;</c>, where
///     LoginView.vue maps each code to a readable message, so keep the two in sync.
/// </summary>
public static class LoginErrors
{
    /// <summary>The user cancelled on Discord's consent screen.</summary>
    public const string AccessDenied = "access_denied";

    /// <summary>The Discord OAuth exchange failed (bad secret, expired code, lost correlation cookie, ...).</summary>
    public const string OAuthFailed = "oauth_failed";

    /// <summary>Discord approved the sign-in but no authentication cookie was established.</summary>
    public const string SessionMissing = "session_missing";

    /// <summary>Signed in, but the account has no member or admin role in the Discord server.</summary>
    public const string NotAMember = "not_a_member";

    /// <summary>Signed in, but the guild could not be read, so roles could not be imported.</summary>
    public const string GuildUnavailable = "guild_unavailable";

    public static string LoginUrl(string code) => $"/login?error={Uri.EscapeDataString(code)}";
}
