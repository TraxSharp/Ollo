using Trax.Api.Auth.ApiKey;

namespace Ollo.Auth;

/// <summary>The page's two non-GraphQL routes (the recording's upload, the live audio) take the user key and nothing else.</summary>
public static class UserEndpoints
{
    /// <summary>The user key or the sync key (the recording upload: the page, or the Mac's sync job for the inbox).</summary>
    public static TBuilder RequireUserOrSyncKey<TBuilder>(this TBuilder builder)
        where TBuilder : IEndpointConventionBuilder =>
        builder.RequireAuthorization(policy =>
            policy
                .AddAuthenticationSchemes(ApiKeyDefaults.SchemeName)
                .RequireAuthenticatedUser()
                .RequireRole(OlloRoles.User, OlloRoles.Sync)
        );

    /// <summary>The sync key only (the Mac's sync job moving notes).</summary>
    public static TBuilder RequireSyncKey<TBuilder>(this TBuilder builder)
        where TBuilder : IEndpointConventionBuilder =>
        builder.RequireAuthorization(policy =>
            policy
                .AddAuthenticationSchemes(ApiKeyDefaults.SchemeName)
                .RequireAuthenticatedUser()
                .RequireRole(OlloRoles.Sync)
        );

    public static TBuilder RequireUserKey<TBuilder>(this TBuilder builder)
        where TBuilder : IEndpointConventionBuilder =>
        builder.RequireAuthorization(policy =>
            policy
                .AddAuthenticationSchemes(ApiKeyDefaults.SchemeName)
                .RequireAuthenticatedUser()
                .RequireRole(OlloRoles.User)
        );
}
