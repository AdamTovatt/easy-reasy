# EasyReasy.Auth.Google

Google Sign-In integration for the EasyReasy.Auth JWT authentication pipeline. Validates Google ID tokens and lets your application issue the same JWTs (and optional refresh tokens) as any other auth method.

## Quick Start

### 1. Install

```bash
dotnet add package EasyReasy.Auth.Google
```

### 2. Implement `IGoogleAuthHandler`

This is where you decide what happens after a Google user is verified - look them up, create them, assign claims and roles, and build the JWT:

```csharp
public class MyGoogleAuthHandler : IGoogleAuthHandler
{
    private readonly IUserRepository _users;

    public MyGoogleAuthHandler(IUserRepository users)
    {
        _users = users;
    }

    public async Task<AuthResponse?> HandleGoogleUserAsync(
        GoogleUserInfo userInfo,
        IJwtTokenService jwtTokenService,
        IRefreshTokenService? refreshTokenService,
        HttpContext? httpContext)
    {
        User user = await _users.FindOrCreateByGoogleSubjectAsync(
            userInfo.Subject, userInfo.Email, userInfo.Name);

        if (refreshTokenService != null)
        {
            // Starts the refresh token family and issues the first access token the way a refresh does.
            SessionStartResult session = await refreshTokenService.StartSessionAsync(
                jwtTokenService, user.Id.ToString(), "user", [], user.Roles);
            return session.AuthResponse;
        }

        // No refresh service registered: an access token alone.
        DateTime expiresAt = DateTime.UtcNow.AddHours(1);
        string token = jwtTokenService.CreateToken(
            subject: user.Id.ToString(),
            authType: "user",
            additionalClaims: [],
            roles: user.Roles,
            expiresAt: expiresAt);
        return new AuthResponse(token, expiresAt.ToString("o"));
    }
}
```

`StartSessionAsync` is described in [EasyReasy.Auth section 8](../EasyReasy.Auth/README.md#8-refresh-tokens).

### 3. Register Services

```csharp
// In Program.cs
builder.Services.AddEasyReasyAuth(jwtSecret);
builder.Services.AddEasyReasyGoogleAuth(googleClientId: "your-client-id.apps.googleusercontent.com");
builder.Services.AddScoped<IGoogleAuthHandler, MyGoogleAuthHandler>();

WebApplication app = builder.Build();

app.UseEasyReasyAuth();
app.AddGoogleAuthEndpoints();   // POST /api/auth/google
```

`AddGoogleAuthEndpoints` fails at startup when `AddEasyReasyGoogleAuth`'s services, your handler or EasyReasy.Auth's `IJwtTokenService` is not registered, naming every missing one in one exception.

The built-in EasyReasy.Auth endpoints are added separately with `app.AddAuthEndpoints(...)`, which needs an `IAuthRequestValidationService` for API key and username/password sign-in and an `IRefreshTokenService` for refresh and logout; see the EasyReasy.Auth README.

## Flow

1. Frontend uses Google's JavaScript SDK - user consents - frontend gets a Google ID token
2. Frontend sends `POST /api/auth/google` with `{ "idToken": "..." }`
3. Library validates the ID token against Google's public keys
4. Library enforces the hosted-domain allowlist and email-verification policy, then extracts `GoogleUserInfo` (subject, email, email-verified, name, picture URL)
5. Library calls your `IGoogleAuthHandler.HandleGoogleUserAsync`
6. You look up or create the user, issue a JWT via `IJwtTokenService`, optionally create a refresh token
7. `AuthResponse` (token, expiration, optional refresh token) is returned to the frontend

## Configuration

### Restrict to Google Workspace Domains

```csharp
builder.Services.AddEasyReasyGoogleAuth(
    googleClientId: "your-client-id.apps.googleusercontent.com",
    allowedHostedDomains: new[] { "yourcompany.com" });
```

When `allowedHostedDomains` is set, only users whose Google account belongs to one of those domains will be accepted. All other tokens are rejected. Domain matching is case-insensitive.

### Email Verification

By default, accounts whose email address is not verified by Google (the token's `email_verified` claim is `false`) are rejected, matching Google's guidance that an unverified email must not be trusted as an identifier. If your application does not rely on the email address for identity, opt out:

```csharp
builder.Services.AddEasyReasyGoogleAuth(
    googleClientId: "your-client-id.apps.googleusercontent.com",
    requireVerifiedEmail: false);
```

Either way, the verification state is exposed on `GoogleUserInfo.EmailVerified` so your `IGoogleAuthHandler` can make its own decision.

## Endpoint Behavior

`AddGoogleAuthEndpoints` maps `POST /api/auth/google`, sharing two properties with the built-in EasyReasy.Auth endpoints:

- It is **anonymous**, so it stays reachable even when the application applies a global authorization policy.
- It sets **`Cache-Control: no-store`**, so the issued token is never cached by browsers or proxies.

Beyond those two, read each endpoint's own contract rather than assuming parity: this endpoint passes the supplied `idToken` to the validator as it stands, and the EasyReasy.Auth credential endpoints document their own request handling in [that package's README](../EasyReasy.Auth/README.md).

`AddGoogleAuthEndpoints` returns `GoogleAuthEndpoints`, one builder per endpoint, so you can add a rate limiting policy or other metadata to the sign-in endpoint without matching its path:

```csharp
GoogleAuthEndpoints endpoints = app.AddGoogleAuthEndpoints();
endpoints.SignIn.RequireRateLimiting("sign-in");
```

### Access-token cookie

When `EasyReasyAuthOptions.CookieTokenPaths` is non-empty, a successful sign-in also sets the `__Secure-access_token` cookie through the same call the built-in login endpoint makes, so a user who signs in with Google can open a protected file in a new tab without waiting for the first refresh. A rejected sign-in sets no cookie, the JSON response is unchanged, and with the option empty nothing changes. A token too large for the cookie does not fail the sign-in: the cookie is expired instead and EasyReasy.Auth logs an error naming the size and the limit. Clearing the cookie on a failed refresh or on logout is the job of the EasyReasy.Auth refresh and logout endpoints. See "Opening Files in a New Tab" in the EasyReasy.Auth README for the rules and what stays with your application.

To keep a browser's refresh token in the `HttpOnly` `__Secure-refresh_token` cookie instead of the JSON response, set `EasyReasyAuthOptions.RefreshTokenCookie` and mark the sign-in endpoint: `app.AddGoogleAuthEndpoints().SignIn.WithRefreshTokenCookie();`. The sign-in then answers with the access token only, and the cookie lives until the stored refresh token's expiry, read from `IRefreshTokenStore`, so start the session in your handler through `IRefreshTokenService.StartSessionAsync`. Mapped this way, the route serves only browsers. See "Browser sessions: the refresh token in a cookie" in the EasyReasy.Auth README. `WithRefreshTokenCookie` comes with EasyReasy.Auth 5.20.0, so reference that version or later. From EasyReasy.Auth 5.23.0, the marked sign-in answers 403, before your handler runs, to any request but a `POST` whose `Origin` is one of `RefreshTokenCookieOptions.AllowedOrigins`.

## Audit Logging

Google sign-in flows into the same audit pipeline as every other EasyReasy.Auth event. If you register an `IAuthAuditLogger` (see the EasyReasy.Auth README, "Security Audit Logging"), the endpoint invokes `OnExternalAuthAsync` after every attempt — success or failure — before the response is written:

```csharp
public class MyAuditLogger : IAuthAuditLogger
{
    private readonly ILogger<MyAuditLogger> _logger;

    public MyAuditLogger(ILogger<MyAuditLogger> logger) { _logger = logger; }

    public Task OnExternalAuthAsync(HttpContext ctx, ExternalAuthResult result)
    {
        _logger.LogInformation(
            "auth.external {Provider} {Outcome} subject={Subject} reason={Reason} ip={Ip}",
            result.Provider,                                  // "google"
            result.Success ? "success" : "failure",
            result.AttemptedSubject,
            result.FailureReason,
            ctx.Connection.RemoteIpAddress);
        return Task.CompletedTask;
    }
}
```

The `ExternalAuthResult.FailureReason` is `InvalidToken` when the Google ID token fails validation (bad signature, expiry, audience mismatch, a disallowed hosted domain, or an unverified email) and `Rejected` when your `IGoogleAuthHandler` returns `null` to decline an otherwise-valid identity. As with the other result types, log the **metadata** shown above — never the whole result, because on success it embeds the issued bearer token.

## Models

### `GoogleUserInfo`

| Property | Type | Description |
|----------|------|-------------|
| `Subject` | `string` (required) | Google's stable unique user ID (the `sub` claim) |
| `Email` | `string` (required) | The user's email address |
| `EmailVerified` | `bool` (required) | Whether Google has verified the user owns this email (the `email_verified` claim) |
| `Name` | `string?` | Display name, or null |
| `PictureUrl` | `string?` | Profile picture URL, or null |

### `GoogleAuthRequest`

| Property | Type | Description |
|----------|------|-------------|
| `IdToken` | `string` | The Google ID token from the frontend |

Follows the standard EasyReasy serialization pattern: `ToJson()`, `FromJson(string)`, `ToString()`.

## Migration from 1.x

Version 2.0.0 returns the sign-in endpoint's builder from the endpoint mapping. It requires EasyReasy.Auth 5.19.0.

### Breaking: `AddGoogleAuthEndpoint` is now `AddGoogleAuthEndpoints`
- **Renamed, and returns `GoogleAuthEndpoints`** instead of the `WebApplication`. Its `SignIn` property is the `RouteHandlerBuilder` of `POST /api/auth/google`; see [Endpoint Behavior](#endpoint-behavior).
- **Replace** `app.AddGoogleAuthEndpoint();` with `app.AddGoogleAuthEndpoints();`. Code that chained another call on the returned `WebApplication` calls it on `app` instead.
- **Unchanged:** the endpoint's path, request body, response, anonymity, `Cache-Control: no-store`, access-token cookie and audit record, and the startup check, which still names every missing service in one exception (now naming `AddGoogleAuthEndpoints`).
