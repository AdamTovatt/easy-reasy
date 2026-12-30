# EasyReasy.Auth

[← Back to EasyReasy System](../README.md)

[![NuGet](https://img.shields.io/badge/nuget-EasyReasy.Auth-blue.svg)](https://www.nuget.org/packages/EasyReasy.Auth)

A lightweight .NET library for internal JWT authentication and claims handling, designed for simplicity and security.

## Overview

EasyReasy.Auth makes it easy to issue, validate, and work with JWT tokens in your .NET applications, with built-in support for roles, custom claims, and progressive brute-force protection.

**Why Use EasyReasy.Auth?**

- **Simple JWT issuing**: Create signed tokens with standard and custom claims
- **Claims injection**: Access user and tenant IDs easily in your controllers
- **Role access**: Retrieve all roles for the current user with a single call
- **Claim access**: Retrieve any claim value by key or enum with a single call
- **Progressive delay**: Built-in middleware to slow down brute-force attacks (enabled by default)
- **Refresh token rotation**: Opt-in refresh tokens with automatic theft detection via token family tracking
- **MFA primitives**: RFC 6238 TOTP generator (secret generation, `otpauth://` provisioning URI, code validation), RFC 4648 base32 codec, and AES-256-GCM secret cipher with key rotation — storage-agnostic building blocks for time-based one-time-password and encrypt-at-rest flows
- **WebAuthn second factor and passkey sign-in**: Server-side verification of both FIDO2 ceremonies — security keys, Touch ID, Face ID and Windows Hello — for a user who has already passed a first factor, and usernameless passkey sign-in (discoverable credentials, user verification always required) as a separate, explicitly named mode
- **WebSocket authentication**: Opt-in, per-path acceptance of the token in the `access_token` query string, for the browser `WebSocket` that cannot send an `Authorization` header
- **Refresh token in an `HttpOnly` cookie**: Opt-in browser sessions that keep the refresh token where no script can read it, honoured only on a `POST` from an origin you list, beside the body routes that return it in the body for native clients (section 8)
- **Files in a new tab**: Opt-in, per-path acceptance of the token in a host-only, `HttpOnly`, `SameSite=Strict` cookie on `GET` and `HEAD`, set and cleared by the built-in endpoints, so opening a protected file needs the user's own browser session rather than a public link
- **Testable clock**: One `TimeProvider` registered in DI drives token issuing, refreshing and validation, so tests can mint expired or not-yet-valid tokens
- **OAuth 2.1 authorization server**: MCP clients and other systems connect once a person approves on your own consent page — authorization code with PKCE, rotating refresh tokens with reuse detection, revocation by token or by grant, discovery, a 403 that asks a client for more scopes, client ID metadata documents and opt-in dynamic client registration, over a store you implement (section 17)
- **Building blocks for sign-in packages**: the binding cookie that ties a browser-redirect sign-in to the browser that began it, a sealer for what a flow carries through the browser, the random values and PKCE challenge a client sends, and the rule for how fresh a sign-in's authentication must be (section 18)
- **Flexible configuration**: Options pattern for JWT settings (issuer, audience, clock skew) and progressive delay tuning
- **Clear error messages**: Enforces minimum secret length for security

## Quick Start

### 1. Add to your project

Install via NuGet:
```sh
# In your web/API project
dotnet add package EasyReasy.Auth
```

### 2. Configure in Program.cs

```csharp
string jwtSecret = Environment.GetEnvironmentVariable("JWT_SIGNING_SECRET")!;
builder.Services.AddEasyReasyAuth(jwtSecret, options =>
{
    options.Issuer = "my-issuer";
});

WebApplication app = builder.Build();
app.UseEasyReasyAuth(); // Progressive delay enabled by default
```

### 3. Issue tokens

#### Option A: Manual Token Creation **(Not recommended, see Option B for recommended way)**
> You probably want to get an instance of IJWtTokenService via dependency injection in your controller class and create an endpoint in that is responsible for issuing tokens if they should be issued.
```csharp
IJwtTokenService tokenService = new JwtTokenService(jwtSecret, issuer: "my-issuer", audience: "my-api");
string token = tokenService.CreateToken(
    subject: "user-123",
    authType: "apikey",
    additionalClaims: new[] { new Claim(EasyReasyClaimTypes.TenantId, "tenant-42") },
    roles: new[] { "admin", "user" },
    expiresAt: DateTime.UtcNow.AddHours(1));
```

#### Option B: Automatic Auth Endpoints (Recommended)
The library can automatically create authentication endpoints for you. First, implement the validation service:

```csharp
public class MyAuthService : IAuthRequestValidationService
{
    private readonly IUserRepository _userRepository;
    private readonly IPasswordHasher _passwordHasher;

    public MyAuthService(IUserRepository userRepository, IPasswordHasher passwordHasher)
    {
        _userRepository = userRepository;
        _passwordHasher = passwordHasher;
    }

    public async Task<ApiKeyAuthResult> ValidateApiKeyRequestAsync(ApiKeyAuthRequest request, IJwtTokenService jwtTokenService, HttpContext? httpContext = null)
    {
        // Validate API key (e.g., check database, external service, etc.)
        User? user = await _userRepository.GetByApiKeyAsync(request.ApiKey);
        if (user == null)
        {
            return ApiKeyAuthResult.Failed(ApiKeyAuthFailureReason.UnknownKey);
        }

        // Extract tenant ID from header if available
        string? tenantId = user.TenantId;
        if (httpContext?.Request.Headers.TryGetValue("X-Tenant-ID", out StringValues headerTenantId) == true)
        {
            tenantId = headerTenantId.ToString();
        }

        // Create JWT token — only include the tenant_id claim if we actually have a value.
        List<Claim> claims = new List<Claim>();
        if (tenantId != null)
        {
            claims.Add(new Claim(EasyReasyClaimTypes.TenantId, tenantId));
        }

        DateTime expiresAt = DateTime.UtcNow.AddHours(1);
        string token = jwtTokenService.CreateToken(
            subject: user.Id,
            authType: "apikey",
            additionalClaims: claims,
            roles: user.Roles.ToArray(),
            expiresAt: expiresAt);

        return ApiKeyAuthResult.Succeeded(new AuthResponse(token, expiresAt.ToString("o")), user.Id);
    }

    public async Task<LoginResult> ValidateLoginRequestAsync(LoginAuthRequest request, IJwtTokenService jwtTokenService, HttpContext? httpContext = null)
    {
        // Validate username/password
        User? user = await _userRepository.GetByUsernameAsync(request.Username);
        if (user == null)
        {
            // Populate AttemptedSubject so audit logs can attribute the failed attempt.
            return LoginResult.Failed(LoginFailureReason.UnknownUser, attemptedSubject: request.Username);
        }

        if (!_passwordHasher.ValidatePassword(request.Password, user.PasswordHash))
        {
            return LoginResult.Failed(LoginFailureReason.InvalidCredentials, attemptedSubject: user.Id);
        }

        // Extract tenant ID from header if available
        string? tenantId = user.TenantId;
        if (httpContext?.Request.Headers.TryGetValue("X-Tenant-ID", out StringValues headerTenantId) == true)
        {
            tenantId = headerTenantId.ToString();
        }

        // Create JWT token — only include the tenant_id claim if we actually have a value.
        List<Claim> claims = new List<Claim>();
        if (tenantId != null)
        {
            claims.Add(new Claim(EasyReasyClaimTypes.TenantId, tenantId));
        }

        DateTime expiresAt = DateTime.UtcNow.AddHours(1);
        string token = jwtTokenService.CreateToken(
            subject: user.Id,
            authType: "user",
            additionalClaims: claims,
            roles: user.Roles.ToArray(),
            expiresAt: expiresAt);

        return LoginResult.Succeeded(new AuthResponse(token, expiresAt.ToString("o")), user.Id);
    }
}
```

Then register the service and add endpoints in `Program.cs`. Here's a complete setup example:
```csharp
string jwtSecret = Environment.GetEnvironmentVariable("JWT_SIGNING_SECRET")!;

// 1. Register authentication
builder.Services.AddEasyReasyAuth(jwtSecret, options =>
{
    options.Issuer = "my-issuer";
});

// 2. Register dependencies
builder.Services.AddScoped<IUserRepository, UserRepository>();
builder.Services.AddSingleton<IPasswordHasher, SecurePasswordHasher>();

// 3. Register validation service (use AddScoped for services with database dependencies)
builder.Services.AddScoped<IAuthRequestValidationService, MyAuthService>();

WebApplication app = builder.Build();

// 4. Configure middleware (UseEasyReasyAuth includes UseAuthentication/UseAuthorization)
app.UseEasyReasyAuth();

// 5. Add auth endpoints (resolved from DI automatically per-request)
app.AddAuthEndpoints(
    allowApiKeys: true,
    allowUsernamePassword: true);

app.MapControllers();
```

**Note:** `IAuthRequestValidationService` is resolved from DI per-request when auth endpoints are called. Use `AddScoped` when your validation service has database dependencies.

This will automatically create:
- `POST /api/auth/apikey` - For API key authentication
- `POST /api/auth/login` - For username/password authentication

Both endpoints return:
- `200 OK` with `AuthResponse` (token, expiration, and optional refresh token) on success
- `400 Bad Request` with a validation problem when a required credential field is absent or empty, keyed by the wire field names the endpoint publishes (`username`, `password`, `apiKey`). See "Requests missing a credential" below.
- `401 Unauthorized` on invalid credentials

**Requests missing a credential.** A request with an absent or empty `username`, `password` or `apiKey` never becomes an authentication attempt, so it is answered as a `400`, not the `401` that means "wrong credentials" — including when it supplies one field and omits the other, such as a `username` with no `password`. `IAuthRequestValidationService` is not called on that path. A whitespace-only value is a value the caller supplied, so it goes on to the validation service and takes the ordinary 401. A body that fails to bind at all (empty, unparseable, or a bare `null`) is rejected by the framework before the endpoint runs, so it gets a bare `400` with no audit row and no `Cache-Control` header.

### 4. Accessing HTTP Context in Validation

The `IAuthRequestValidationService` methods receive an optional `HttpContext` parameter, allowing you to access request headers, query parameters, and other HTTP context information during authentication. This is particularly useful for multi-tenant applications.

**Example: Extracting Tenant ID from Headers**
```csharp
public async Task<ApiKeyAuthResult> ValidateApiKeyRequestAsync(ApiKeyAuthRequest request, IJwtTokenService jwtTokenService, HttpContext? httpContext = null)
{
    // Validate API key
    User? user = await _userRepository.GetByApiKeyAsync(request.ApiKey);
    if (user == null)
    {
        return ApiKeyAuthResult.Failed(ApiKeyAuthFailureReason.UnknownKey);
    }

    // Extract tenant ID from header
    string? tenantId = null;
    if (httpContext?.Request.Headers.TryGetValue("X-Tenant-ID", out StringValues headerTenantId) == true)
    {
        tenantId = headerTenantId.ToString();
    }

    // Only include the tenant_id claim if we have a value — avoid writing empty-string claims.
    List<Claim> claims = new List<Claim>();
    if (tenantId != null)
    {
        claims.Add(new Claim(EasyReasyClaimTypes.TenantId, tenantId));
    }

    DateTime expiresAt = DateTime.UtcNow.AddHours(1);
    string token = jwtTokenService.CreateToken(
        subject: user.Id,
        authType: "apikey",
        additionalClaims: claims,
        roles: user.Roles.ToArray(),
        expiresAt: expiresAt);

    return ApiKeyAuthResult.Succeeded(new AuthResponse(token, expiresAt.ToString("o")), user.Id);
}
```

**Example: Accessing Query Parameters**
```csharp
public async Task<LoginResult> ValidateLoginRequestAsync(LoginAuthRequest request, IJwtTokenService jwtTokenService, HttpContext? httpContext = null)
{
    // Validate credentials
    User? user = await _userRepository.GetByUsernameAsync(request.Username);
    if (user == null)
    {
        return LoginResult.Failed(LoginFailureReason.UnknownUser, attemptedSubject: request.Username);
    }

    if (!_passwordHasher.ValidatePassword(request.Password, user.PasswordHash))
    {
        return LoginResult.Failed(LoginFailureReason.InvalidCredentials, attemptedSubject: user.Id);
    }

    // Extract organization from query parameter
    string? organization = httpContext?.Request.Query["org"].ToString();

    // Only include claims for values we actually have.
    List<Claim> claims = new List<Claim>();
    if (user.TenantId != null)
    {
        claims.Add(new Claim(EasyReasyClaimTypes.TenantId, user.TenantId));
    }
    if (organization != null)
    {
        claims.Add(new Claim("organization", organization));
    }

    DateTime expiresAt = DateTime.UtcNow.AddHours(1);
    string token = jwtTokenService.CreateToken(
        subject: user.Id,
        authType: "user",
        additionalClaims: claims,
        roles: user.Roles.ToArray(),
        expiresAt: expiresAt);

    return LoginResult.Succeeded(new AuthResponse(token, expiresAt.ToString("o")), user.Id);
}
```

**Note:** The `HttpContext` parameter is optional and defaults to `null`, so implementations that don't need HTTP context can simply omit it.

### 5. Access claims and roles in controllers

```csharp
string? userId = HttpContext.GetUserId();
string? tenantId = HttpContext.GetTenantId();
IEnumerable<string> roles = HttpContext.GetRoles();
string? email = HttpContext.GetClaimValue("email");

// Type-safe claim access using the EasyReasyClaim enum
string? userId2 = HttpContext.GetClaimValue(EasyReasyClaim.UserId);
string? tenantId2 = HttpContext.GetClaimValue(EasyReasyClaim.TenantId);
string? issuer = HttpContext.GetClaimValue(EasyReasyClaim.Issuer);

// The refresh token family id rides on the access token as the "family_id" claim (see Section 9).
string? familyId = HttpContext.GetRefreshFamilyId();
string? familyId2 = HttpContext.GetClaimValue(EasyReasyClaim.RefreshFamilyId);

// An OAuth client's token carries its "client_id"; a first-party token has none (see Section 17).
string? clientId = HttpContext.GetOAuthClientId();
string? clientId2 = HttpContext.GetClaimValue(EasyReasyClaim.ClientId);
```

The claim types the library writes are constants on `EasyReasyClaimTypes` (`RefreshFamilyId`, `TenantId`, `AuthType`, `ClientId`), for code that reads a claim by its type or writes one the library reads, such as the tenant claim: `new Claim(EasyReasyClaimTypes.TenantId, tenantId)`. The auth types the library's policies require are constants on `EasyReasyAuthTypes`: `User` (`"user"`, what `UserOnly` requires and the only one that can approve an OAuth connection) and `ApiKey` (`"apikey"`, what `ApiKeyOnly` requires).

### 6. Password Hashing

The library includes a secure password hasher using PBKDF2 with HMAC-SHA512. The `IPasswordHasher` interface provides these methods:

```csharp
public interface IPasswordHasher
{
    string HashPassword(string password);
    bool ValidatePassword(string password, string passwordHash);
}
```

Use it in your `IAuthRequestValidationService` implementation (see the main example above for a complete implementation with constructor injection). Register the password hasher in `Program.cs`:

```csharp
builder.Services.AddSingleton<IPasswordHasher, SecurePasswordHasher>();
```

**Key Features:**
- Uses PBKDF2 with HMAC-SHA512 and 100,000 iterations
- 128-bit cryptographic random salt per hash
- Maximum password length enforcement (1024 UTF-8 bytes) to prevent CPU DoS
- Minimum iteration count enforcement during verification to reject tampered hashes
- Constant-time comparison to prevent timing attacks

### 7. Password Reset Tokens

The library provides a secure password reset token handler for implementing password reset flows. The handler manages the cryptographic operations; you are responsible for storage, expiration enforcement, and delivery (e.g., email).

```csharp
public interface IPasswordResetTokenHandler
{
    PasswordResetToken GenerateResetToken();
    bool ValidateResetToken(string token, string storedTokenHash);
}

public readonly struct PasswordResetToken
{
    public required string Token { get; init; }      // base64url, send to user via email
    public required string TokenHash { get; init; }  // SHA-256 hash, store in database
}
```

Register in `Program.cs`:
```csharp
builder.Services.AddPasswordResetTokenHandler();
// Or manually: builder.Services.AddSingleton<IPasswordResetTokenHandler, SecurePasswordResetTokenHandler>();
```

**Usage example:**
```csharp
// User requests a password reset
PasswordResetToken resetToken = _tokenHandler.GenerateResetToken();
await _db.StoreResetRequest(user.Id, resetToken.TokenHash, DateTime.UtcNow);
await _emailService.SendResetEmail(user.Email, resetToken.Token);

// User returns with the token from the email
ResetRequest request = await _db.GetResetRequest(userId);
if (request.CreatedAt.AddHours(1) < DateTime.UtcNow)
    return "expired"; // expiration is your responsibility

if (!_tokenHandler.ValidateResetToken(incomingToken, request.TokenHash))
    return "invalid";

// Token is valid — set new password
user.PasswordHash = _passwordHasher.HashPassword(newPassword);
await _db.Save(user);
```

**Key Features:**
- 256-bit cryptographically random tokens (base64url-encoded)
- SHA-256 hashing for storage (never store plaintext tokens)
- Stateless and thread-safe (registered as singleton)

### 8. Refresh Tokens

EasyReasy.Auth supports refresh token rotation with automatic theft detection via token family tracking. The library is database-agnostic — you implement `IRefreshTokenStore` to persist tokens however you like.

#### Setup

1. **Implement `IRefreshTokenStore`** to connect to your database:
```csharp
public class MyRefreshTokenStore : IRefreshTokenStore
{
    public Task StoreAsync(StoredRefreshToken refreshToken, CancellationToken cancellationToken = default) { /* INSERT into DB */ }
    public Task<StoredRefreshToken?> GetByTokenHashAsync(string tokenHash, CancellationToken cancellationToken = default) { /* SELECT by hash */ }
    public Task ConsumeSupersededAsync(string familyId, string presentedTokenHash, DateTime consumedAt, CancellationToken cancellationToken = default) { /* see "What the Store Must Do" below */ }
    public Task InvalidateFamilyAsync(string familyId, CancellationToken cancellationToken = default) { /* UPDATE SET invalidated WHERE family_id = ... */ }
    public Task<int> InvalidateAllFamiliesForUserAsync(string subject, CancellationToken cancellationToken = default) { /* UPDATE SET invalidated WHERE subject = ... AND invalidated = false; return affected-family count */ }
}
```

The first four members come from `IRefreshTokenRotationStore`, which `IRefreshTokenStore` extends: the operations creating and rotating a family need. The OAuth server's client refresh tokens implement that interface too, so they rotate through the same code.

2. **Register in `Program.cs`:**
```csharp
builder.Services.AddRefreshTokenService<MyRefreshTokenStore>(
    refreshTokenLifetime: TimeSpan.FromDays(30),  // default
    accessTokenLifetime: TimeSpan.FromHours(1),   // default
    concurrentSessionPolicy: ConcurrentSessionPolicy.AllowMultiple);  // default — see Section 9 for single-session enforcement

// Enable the refresh endpoint alongside your auth endpoints
app.AddAuthEndpoints(allowRefresh: true);
// Or standalone: app.AddRefreshEndpoint();
```
This creates `POST /api/auth/refresh` which accepts `{ "refreshToken": "..." }` and returns a new access + refresh token pair, or a 401 that can carry your resolver's reason (see [`IRefreshClaimsResolver`](#mid-session-re-evaluation-irefreshclaimsresolver)).

The logout endpoint (`POST /api/auth/logout`) is enabled by default when you call `AddAuthEndpoints` — see the Logout section below.

3. **Start the session in your validation service** by injecting `IRefreshTokenService` alongside whatever user repository / password hasher you already use:
```csharp
public class MyAuthService : IAuthRequestValidationService
{
    private readonly IUserRepository _userRepository;
    private readonly IPasswordHasher _passwordHasher;
    private readonly IRefreshTokenService _refreshTokenService;

    public MyAuthService(
        IUserRepository userRepository,
        IPasswordHasher passwordHasher,
        IRefreshTokenService refreshTokenService)
    {
        _userRepository = userRepository;
        _passwordHasher = passwordHasher;
        _refreshTokenService = refreshTokenService;
    }

    public async Task<LoginResult> ValidateLoginRequestAsync(
        LoginAuthRequest request, IJwtTokenService jwtTokenService, HttpContext? httpContext = null)
    {
        User? user = await _userRepository.GetByUsernameAsync(request.Username);
        if (user == null)
        {
            // Populate AttemptedSubject so audit logs can attribute the failed attempt.
            return LoginResult.Failed(LoginFailureReason.UnknownUser, attemptedSubject: request.Username);
        }

        if (!_passwordHasher.ValidatePassword(request.Password, user.PasswordHash))
        {
            return LoginResult.Failed(LoginFailureReason.InvalidCredentials, attemptedSubject: user.Id);
        }

        List<Claim> claims = [new Claim(EasyReasyClaimTypes.TenantId, user.TenantId)];

        SessionStartResult session = await _refreshTokenService.StartSessionAsync(
            jwtTokenService,
            subject: user.Id,
            authType: "user",
            claims: claims,
            roles: user.Roles);

        return LoginResult.Succeeded(session.AuthResponse, user.Id);
    }
}
```

**`StartSessionAsync` is the way to start a session from any sign-in of your own**: a password check, a passkey, an identity provider, a magic link. It creates the refresh token family holding the claims and roles, and issues the first access token the way a refresh issues the next one: the same `accessTokenLifetime` on the same clock, the same `"O"` expiry format, and the family id as the `family_id` claim (`EasyReasyClaimTypes.RefreshFamilyId`). A `family_id` among your claims is dropped from the token and the stored family alike, and the real one takes its place. The configured `ConcurrentSessionPolicy` applies, as it does to every family created.

- **It does not run your `IRefreshClaimsResolver`.** You resolved the claims as part of the sign-in. With no resolver registered, a refreshed token carries the same claims and roles as the first one; a registered resolver changes later tokens by design.
- **It fires no sign-in or refresh audit hook.** The session start is the success tail of a sign-in, which you already report (`OnLoginAsync` from the built-in login endpoint, `OnExternalAuthAsync`, `OnWebAuthnAuthenticationAsync`). Under `SingleSession`, `OnConcurrentSessionsRevokedAsync` still fires when it revokes earlier sessions (Section 9).
- **Claims keep their type and value, not their value type.** The family stores each claim as type and value, and the first token is built from that stored form, as every refreshed token is. A claim passed as `ClaimValueTypes.Integer32` therefore reaches the token as a string. A sign-in that built its first token by hand with typed claims sees this change on that token.
- **A check you make after the session starts** (re-reading the password hash to catch a change made during the sign-in, say) retires the session it started when it fails: `await refreshTokenService.RetireFamilyAsync(session.FamilyId, user.Id);`.
- **With no refresh service registered**, there is no family to start: create the access token with `IJwtTokenService.CreateToken` and return it without a refresh token, as the sign-in examples below do.

`CreateRefreshTokenAsync` and `CreateRefreshTokenWithFamilyAsync` create a family without a first token; a sign-in that returns a token pair starts the session with `StartSessionAsync` instead. They take the claims and roles as JSON; produce it with `RefreshTokenClaims.SerializeClaims(claims)` and `RefreshTokenClaims.SerializeRoles(roles)`, the format the refresh path reads back.

#### How It Works

- Refresh tokens are 32-byte cryptographic random strings, stored as SHA-256 hashes
- Each token belongs to a **family** — when a token is used, a new one is issued in the same family (rotation), and its row records the token it replaced
- **A replaced token stays usable until its replacement is used.** Presenting the replacement proves the client received it, and only then is the old token consumed. A client whose reply was lost (a dropped connection, a closed laptop, a crash before it saved the new token) therefore presents the old token again and gets a new pair, whether a second or a week later, for as long as that token has not expired
- If a consumed token is presented, the library detects theft and **invalidates the entire family**
- A refresh that a theft detection, logout or revocation lands in the middle of gives its new token up: after storing the new token it reads the presented one again. If that one's family was invalidated meanwhile, it invalidates the new token too and fails with `TokenInvalidated`; if the presented token was consumed meanwhile, that is reuse and it fails with `TheftDetected`
- Everything is opt-in: you must register the service, enable the endpoint, and inject `IRefreshTokenService` in your validation service

#### When Reuse Is Detected

Presenting a token `T` twice gives two successors, `A` and `B`. The first of them to be presented wins: it consumes `T` and the other successor, and whoever presents either of those afterwards ends the session for both.

| Presented | Result |
|---|---|
| `T`, then `T` again | Both succeed. Nobody has used `A` or `B` yet |
| `A` | Succeeds. `T` and `B` are consumed |
| `B` or `T` after that | `TheftDetected`, and the whole family is invalidated |
| `A` and `B` at once | No live token is left once both have been handled, or the next one presented is refused as reuse |
| `T` again, while `A` is being used | Usually refused as reuse. Under a database's `READ COMMITTED` isolation there can be two live tokens until one is used, then reuse is caught (reasoned from the isolation rules, not covered by a test) |

**The cost: theft is detected later.** When a thief and the client share a token, both can exchange it, and the library finds out only once one of them has used what it got and the other then presents the shared token or its own successor. When each goes on with its new token, that is one refresh later than if the shared token were consumed at once. Until a successor is used, the shared token can be exchanged any number of times, each time for a new access token and one more stored row, until it expires; delete expired rows regularly. A client that never comes back leaves its last token valid until that token's own expiry, because nothing ever proves the reply arrived. Choose `refreshTokenLifetime` with that in mind, and end sessions with logout or `InvalidateAllSessionsAsync` when you know they are over.

**This differs from RFC 9700 on purpose.** Section 4.14.2 describes the previous refresh token as invalidated when a new one is issued. The server cannot tell a thief's second use from a client that never got its reply, so that rule signs people out for losing a response. Consuming the token when its replacement is used keeps the detection, since two holders of one session still cannot both go on, and gives up only how early it comes.

#### Mid-session re-evaluation: `IRefreshClaimsResolver`

By default, the refresh path inherits the claims and roles from the previous token in the family. That works fine for stable sessions, but it does not let policy changes ride into the new access token: a password that expires mid-session, a role that gets revoked, an account that gets disabled — none of these reach the user until they log in again.

Register an `IRefreshClaimsResolver` and the library calls it on every refresh, before anything is written. The resolver either returns the claims and roles to put on the new tokens (replacing what was stored) or denies the refresh outright with `RefreshFailureReason.DeniedByResolver`. When no resolver is registered, refresh behaviour is identical to today.

The intended pattern is **re-derive from the current user state on every refresh**, not "take what's stored and patch it." Anything the resolver outputs replaces the stored claims and roles on both the new access token and the new stored refresh row, so any value you want to ride forward must be returned each time.

The context carries the `Subject` and `AuthType` the session was issued to, its `StoredClaims` and `StoredRoles`, the `HttpContext` (null outside a request) and `FamilyId`: the family of the refresh token that just validated, never null or empty. The family is the session, the same id the access token carries as its `family_id` claim, so a rule kept per session, such as an idle timeout, is judged here and refuses the refresh before a new token is issued. The example below does both: it refuses a session that has gone idle, then re-derives the claims from the current user.

```csharp
public class PolicyAwareRefreshResolver : IRefreshClaimsResolver
{
    private static readonly TimeSpan IdleTimeout = TimeSpan.FromMinutes(30);

    private readonly IUserRepository _users;
    // Last activity per family: recorded by your own middleware from the family_id claim of each
    // signed-in request, and by this resolver on a family's first refresh.
    private readonly ISessionActivity _activity;
    private readonly TimeProvider _timeProvider;

    public PolicyAwareRefreshResolver(IUserRepository users, ISessionActivity activity, TimeProvider timeProvider)
    {
        _users = users;
        _activity = activity;
        _timeProvider = timeProvider;
    }

    public async Task<RefreshClaimsDecision> ResolveAsync(
        RefreshClaimsContext context, CancellationToken cancellationToken)
    {
        // A family with no activity yet has just signed in (a sign-in request carries no family_id
        // claim), so its first refresh starts the clock instead of being refused.
        DateTimeOffset now = _timeProvider.GetUtcNow();
        DateTimeOffset? lastActivity = await _activity.GetLastActivityAsync(context.FamilyId, cancellationToken);
        if (lastActivity == null)
        {
            await _activity.RecordAsync(context.FamilyId, now, cancellationToken);
        }
        else if (now - lastActivity.Value > IdleTimeout)
        {
            // Refused before anything is written: no new token is issued, the audit logger records
            // a DeniedByResolver refresh, and the client is told why (see below).
            return RefreshClaimsDecision.Deny("session_idle");
        }

        User? user = await _users.GetByIdAsync(context.Subject, cancellationToken);
        if (user == null || user.IsDisabled)
        {
            return RefreshClaimsDecision.Deny(); // a bare 401: nothing to tell
        }

        if (user.IsLocked)
        {
            return RefreshClaimsDecision.Deny("account_locked");
        }

        // Build claims fresh from the current user, not from context.StoredClaims —
        // re-deriving each refresh is the whole point of the resolver. (Use
        // context.StoredClaims only for facts that genuinely cannot be re-derived.)
        List<Claim> claims = new List<Claim>
        {
            new Claim(EasyReasyClaimTypes.TenantId, user.TenantId),
            new Claim("email", user.Email),
        };
        if (user.PasswordExpiresAt <= now)
        {
            claims.Add(new Claim("pwd_expired", "true"));
        }

        return RefreshClaimsDecision.Allow(claims, user.CurrentRoles);
    }
}

// Program.cs — register before AddRefreshTokenService<TStore>
builder.Services.AddScoped<IRefreshClaimsResolver, PolicyAwareRefreshResolver>();
builder.Services.AddRefreshTokenService<MyRefreshTokenStore>();
```

**A denial can say why.** `RefreshClaimsDecision.Deny()` is answered with a bare 401, the same as an expired or reused token. `RefreshClaimsDecision.Deny(reason)` takes a stable code your application chooses (non-empty; it is sent to the client as it is, so never a message for a person or anything the caller should not learn), and the body refresh route, the cookie refresh route and `BrowserSessionRefreshResult.ToHttpResult()` answer it with a 401 problem details body carrying the code as `reason`. With no `AddProblemDetails()` in your app it is exactly this; with it, the body also carries what your problem details service adds, such as a `traceId`:

```http
HTTP/1.1 401 Unauthorized
Content-Type: application/problem+json

{"type":"https://tools.ietf.org/html/rfc9110#section-15.5.2","title":"Unauthorized","status":401,"reason":"session_idle"}
```

```js
const refreshed = await fetch("/api/auth/session/refresh", { method: "POST" });
if (refreshed.status === 401 && refreshed.headers.get("Content-Type")?.startsWith("application/problem+json")) {
  const { reason } = await refreshed.json(); // "session_idle": tell the user the session timed out
}
```

A .NET client on EasyReasy.Auth.Client 2.2.0 or later gets the code as `SessionNotRenewableException.Reason`.

The refusal is on `RefreshResult.Refusal` and `BrowserSessionRefreshResult.Refusal` (null unless the resolver gave a reason), and an endpoint of your own answers a refused refresh as the built-in ones do through `RefreshResult.ToRefusalHttpResult()`, or `BrowserSessionRefreshResult.ToHttpResult()` for the cookie. A reasoned denial leaves the token usable, a cookie refresh still expires the cookie, and it counts toward the brute-force delay exactly as `Deny()` does. The OAuth server's token endpoint answers any refused refresh in RFC 6749's error format, without the reason; an `IOAuthGrantHandler`'s reason reaches `IAuthAuditLogger.OnOAuthTokenAsync` as `OAuthTokenResult.Refusal`. An `IRefreshTokenService` of your own passes on a resolver's denial with `RefreshResult.Denied(decision.Refusal, ...)`.

A few contract notes worth knowing:

- **Resolver runs before the first write.** A `Deny()` or a thrown resolver leaves the family exactly as it was: the presented token stays usable, and nothing it would have superseded is consumed. The client can retry once the consumer fixes the underlying issue. A token that is already consumed is refused as reuse before the resolver is called.
- **Throws propagate, with an audit row first.** If your resolver fails (DB blip, transient error), the exception bubbles out of `RefreshAsync` — but before it propagates, the audit logger receives a synthetic `RefreshFailureReason.ResolverError` result so the audit trail remains the authoritative record of every refresh outcome (ISO 27001 A.12.4.1). Consumers that prefer a graceful denial without surfacing an exception should catch internally and return `RefreshClaimsDecision.Deny()`.
- **Side effects must be idempotent.** A client that lost its reply refreshes with the same token again, so the resolver can run more than once for one token. Even on `Allow`, the refresh can still be refused afterwards (a concurrent logout → `TokenInvalidated`, concurrent reuse → `TheftDetected`). Any side effects the resolver already committed will persist.
- **Keep it fast.** A client that gives up on a slow refresh and retries leaves the first request running. If it uses the retry's token while that request still runs, the request finds its own token consumed, which counts as reuse and ends the session. Cache hot lookups; avoid per-refresh network calls.
- **`DeniedByResolver` flows through `IAuthAuditLogger.OnRefreshAsync`** like any other refresh failure — your existing audit pipeline picks it up automatically. Log `result.Refusal?.Reason` beside it to record why.

#### Important: What the Store Must Do

A store that gets one of these wrong still passes every ordinary sign-in and refresh. It shows only when a stolen token goes undetected or a session ends for no reason.

- **Store and return `ReplacesTokenHash`**, the hash of the token each one was issued in exchange for: null on a family's first token. Give the column no foreign key, since the row it names may be deleted first.
- **`ConsumeSupersededAsync` consumes every unconsumed token of the family except the presented one and its own successors**, in one atomic write. A token already consumed keeps its time.
- **`InvalidateFamilyAsync` marks every token of the family**, consumed ones included.
- **Every write is committed when its call returns**, since a refresh reads its token again to see what other requests did.
- **Expired rows can be deleted whatever their state.** No live token depends on the row it replaced.

```csharp
public Task ConsumeSupersededAsync(string familyId, string presentedTokenHash, DateTime consumedAt, CancellationToken cancellationToken = default)
{
    return db.ExecuteAsync(
        """
        UPDATE refresh_tokens SET consumed_at = @consumedAt
        WHERE family_id = @familyId
          AND consumed_at IS NULL
          AND token_hash <> @presentedTokenHash
          AND replaces_token_hash IS DISTINCT FROM @presentedTokenHash
        """,
        new { familyId, presentedTokenHash, consumedAt });
}
```

**The last condition must be null-safe.** `<>` is never true of null, so with `replaces_token_hash <> @presentedTokenHash` a family's first token is never consumed and its theft never detected. `IS DISTINCT FROM` works in PostgreSQL, SQLite 3.39 and SQL Server 2022; anywhere, `(replaces_token_hash IS NULL OR replaces_token_hash <> @presentedTokenHash)` does the same.

**Check your store against the contract** in an integration test over the real database, with EasyReasy.Auth.Testing. It throws with everything the store gets wrong:

```csharp
await StoreContract.CheckRefreshTokenStoreAsync(new MyRefreshTokenStore(connection), subject: existingUserId);
```

#### Browser sessions: the refresh token in a cookie

A single-page app that gets the refresh token in a JSON body has nowhere to keep it but `localStorage` or `sessionStorage`, where any script in the page can read it. One cross-site scripting bug then carries it away, and the attacker can mint access tokens long after the tab is closed. Turn on the refresh-token cookie, and the browser keeps the refresh token in an `HttpOnly` cookie no script can read, while the page keeps only the access token, in memory:

```csharp
builder.Services.AddEasyReasyAuth(jwtSecret, options =>
{
    options.RefreshTokenCookie = new RefreshTokenCookieOptions
    {
        Path = "/api/auth/session",
        AllowedOrigins = ["https://app.example.com"],
    };
});
builder.Services.AddRefreshTokenService<MyRefreshTokenStore>();

app.UseEasyReasyAuth();
app.AddAuthEndpoints(allowRefresh: true);  // body routes, refresh token in the body, for native clients
app.AddRefreshTokenCookieEndpoints();      // POST /api/auth/session/login, /refresh, /logout for the browser
```

```js
// Sign in: the response sets the cookie and carries { token, expiresAt }, never the refresh token.
const signIn = await fetch("/api/auth/session/login", {
  method: "POST",
  headers: { "Content-Type": "application/json" },
  body: JSON.stringify({ username, password }),
}); // 403 when this page's origin is not in AllowedOrigins
let accessToken = (await signIn.json()).token; // keep it in memory, not in storage

// Refresh: no body, the browser sends the cookie.
const refreshed = await fetch("/api/auth/session/refresh", { method: "POST" });
if (refreshed.ok) accessToken = (await refreshed.json()).token; // 400 (no cookie) or 401: sign in again

// Sign out: revokes the session and expires the cookie.
await fetch("/api/auth/session/logout", { method: "POST" });
```

`AddRefreshTokenCookieEndpoints` returns a `RefreshTokenCookieEndpoints` with one builder per route, `Login`, `Refresh` and `Logout`, so metadata such as a rate limiting policy can go on one route alone:

```csharp
RefreshTokenCookieEndpoints session = app.AddRefreshTokenCookieEndpoints();
session.Refresh.RequireRateLimiting("refresh");
```

An application whose sessions start only from a provider sign-in or an endpoint of its own passes `allowUsernamePassword: false`: the username/password sign-in is not mapped, `Login` is `null`, and `IAuthRequestValidationService` need not be registered.

**The cookie:**
- **Named `__Secure-refresh_token`**, `HttpOnly`, `Secure` (browsers accept it on `http://localhost`), `SameSite=Strict` and host-only (no `Domain`), written as a raw `Set-Cookie` header so a cookie policy middleware cannot drop it or strip `Secure`.
- **`Path` is `PathBase` plus `RefreshTokenCookieOptions.Path`**, so the browser sends it to the refresh and sign-out under that path and nowhere else. A sign-in need not sit under the path, since its `Set-Cookie` carries it.
- **`Max-Age` runs to the stored refresh token's expiry**, measured on the registered `TimeProvider`, and every refresh replaces the cookie with the rotated token's.
- **A sign-in that issues no refresh token expires the cookie**, so a refresh cannot bring back the session an earlier sign-in in the same browser left there.

**The read guards against cross-site requests itself.** The cookie is honoured only on a `POST` whose `Origin` header is one of `AllowedOrigins`, exactly as a browser serializes it: scheme, host, and a port only when it is not the default. `SameSite=Strict` already keeps other sites out, and the `Origin` check also refuses a same-site page such as a sibling subdomain. The origins are only ever what you list, never derived from `Host` or forwarded headers. There is no way to read the cookie past this check, an endpoint of your own included. A refused request changes nothing: refresh answers 403 and sign-out 204, and the cookie stays as it was, so another page can neither use the session nor end it.

**The write follows the same rule.** A cookie set for a page outside `AllowedOrigins` could never be read back, so its session would end at the first refresh. The sign-in at `{Path}/login` and every sign-in marked with `WithRefreshTokenCookie` answer such a request 403 before their handler runs: no credential is checked, no session is started and no audit hook fires. The check runs once the request body is bound, so a body that does not bind still gets its 400. Nothing can write the cookie past the rule: `SetRefreshTokenCookieAsync` on such a request throws `InvalidOperationException`. An endpoint of your own asks `HttpContext.CanSetRefreshTokenCookie()` before it starts the session, and refuses the request when it is `false` (see the sign-in below).

**Refresh answers each outcome with its own status,** as `BrowserSessionRefreshStatus` names them: 200 with the body; 403 for a request the `Origin` check refuses; 400 for a request without the cookie, as from a signed-out browser, which also expires the cookie; and 401 for a token the service refuses, which also expires it (with a problem details body carrying the reason when the resolver gave one, see [`IRefreshClaimsResolver`](#mid-session-re-evaluation-irefreshclaimsresolver)). Only the 401 counts toward the brute-force delay ([Progressive Delay Middleware](#progressive-delay-middleware)): a page that checks for a session on every load tries no credential, so it cannot push its users' shared address into the delay.

**Checked at startup:**
- When `AddEasyReasyAuth` is called: `Path` follows the rules of `CookieTokenPaths` (starts with `/`, does not end with one), and `AllowedOrigins` lists at least one origin, each one a browser could send.
- When `AddRefreshTokenCookieEndpoints` maps: the option is set, and `IRefreshTokenService` and (for the sign-in) `IAuthRequestValidationService` are registered.
- When the application starts: a route this package maps (the body routes, the OAuth server's) that holds, equals or lies inside `Path` fails the start, as does an endpoint marked for the cookie with the option unset, or the cookie's own routes or an endpoint marked for it with no `IRefreshTokenStore` registered. A provider package's route may sit under the path and is not checked: it never reads the cookie, and the `Origin` check holds wherever the cookie travels, for reading and writing alike. An endpoint of your own may sit under the path too.

**Transport is chosen per endpoint when it is mapped, never guessed from the request.** The body routes answer with the refresh token in the body, so a native client and a browser can share one server. A provider package's sign-in keeps the refresh token in the cookie when its endpoint is marked:

```csharp
app.AddGoogleAuthEndpoints().SignIn.WithRefreshTokenCookie();
```

Map a provider's sign-in once in one transport or the other: its route is fixed. Login and every provider sign-in hand over only an `AuthResponse`, so the cookie reads the refresh token's expiry from `IRefreshTokenStore`, and a session not in the store fails the sign-in with a 500. Start sessions through `IRefreshTokenService.StartSessionAsync`. When `CookieTokenPaths` is non-empty, the access-token cookie (section 15) is set and cleared alongside, as on the body routes.

**Endpoints of your own** that start or refresh sessions use the helpers, and never handle the refresh token's string. Each throws `InvalidOperationException` when the option is unset; ask `HttpContext.IsRefreshTokenCookieEnabled()` in code that runs either way. `SetRefreshTokenCookieAsync` also throws on a request `HttpContext.CanSetRefreshTokenCookie()` refuses, before writing anything but after your session or refresh is made, so ask that first: a session or refresh already made leaves a live token behind that nobody receives. The refresh and sign-out helpers also throw when the endpoint lies outside the cookie's path, where the browser never sends it.

```csharp
// Sign-in: writes the cookie and returns the body to answer with.
app.MapPost("/api/my-sign-in", async (IRefreshTokenService sessions, IJwtTokenService jwt, HttpContext context) =>
{
    if (!context.CanSetRefreshTokenCookie())
    {
        return Results.StatusCode(StatusCodes.Status403Forbidden); // not a POST from an allowed origin
    }

    // ... authenticate the caller
    SessionStartResult session = await sessions.StartSessionAsync(jwt, userId, "user", claims, roles);
    return Results.Ok(await context.SetRefreshTokenCookieAsync(session));
});

// Refresh, under the cookie's path: rotates the cookie's token and answers as the built-in refresh does.
app.MapPost("/api/auth/session/my-refresh", async (IJwtTokenService jwt, HttpContext context) =>
{
    BrowserSessionRefreshResult result = await context.RefreshWithRefreshTokenCookieAsync(jwt);
    return result.ToHttpResult(); // or read result.Status and result.Session
});

// Sign-out, under the cookie's path: revokes the family and expires the cookie.
app.MapPost("/api/auth/session/my-logout", async (HttpContext context) =>
{
    await context.LogoutWithRefreshTokenCookieAsync();
    return Results.NoContent();
});
```

`SetRefreshTokenCookieAsync` also takes a successful `RefreshResult`, for a refresh you made yourself. The helpers that issue a session mark the request with `MarkAuthenticationSucceeded`. `BrowserSessionResponse` has no public constructor: only these helpers and the built-in endpoints make one. A refresh the service refuses, or one without the cookie, expires the cookie. The audit hooks fire only for a request that reaches the service: a refresh or sign-out the `Origin` check refuses, or a refresh without the cookie, fires none (section 10). `SessionStartResult.RefreshTokenExpiresAt` and `RefreshResult.RefreshTokenExpiresAt` carry the stored expiry, which the built-in service always sets.

**What stays with your application:**
- **Serialize refreshes across tabs.** Every tab shares the one cookie, and the cookie's token rotates and is checked for reuse like any refresh token. Two tabs refreshing at once both succeed, but only the cookie written last is kept, and a refresh still running when another tab uses a newer token counts as reuse and ends the session. Let one tab refresh at a time, for example with the Web Locks API (`navigator.locks.request("refresh", ...)`), and have the others wait for its result.
- **Keep the access token in memory.** The cookie protects the refresh token only; an access token written to storage is readable by any script in the page for as long as it lives.
- **Send `credentials: "include"` on a cross-origin call.** Same-origin `fetch` sends the cookie by default; a page on another origin of the same site needs `credentials: "include"` and CORS that allows credentials from that origin.
- **Keep the cookie out of your own logs,** as for the access-token cookie: requests under the path carry it in `Cookie`, and sign-in and refresh responses in `Set-Cookie`.

### 9. Logout and Bulk Session Revocation

**Logout endpoint (`POST /api/auth/logout`)** — revokes the refresh token family for a supplied token so that even a captured refresh token can no longer mint new access tokens.

- Enabled by default when you call `AddAuthEndpoints`. Because it's on by default you **must** register `IRefreshTokenService` (e.g. `builder.Services.AddRefreshTokenService<MyStore>()`) — otherwise `AddAuthEndpoints` throws at startup. Disable with `allowLogout: false` if you don't need logout.
- Accepts `{ "refreshToken": "..." }` (same shape as `/refresh`).
- Anonymous — no access token required. This makes logout-on-expired-access-token still work.
- Always returns `204 No Content`, even for unknown, null, or already-invalidated tokens — the response body does not reveal whether the token was known to the server. A theoretical timing side channel exists (a hit performs one extra write) but with 256-bit random tokens it is not a practical attack surface.
- Stateless JWT access tokens remain valid until their `exp`. If you need immediate access-token invalidation, shorten the access token lifetime (e.g. 15 minutes) — that is the accepted industry trade-off and keeps the library design clean. Adding a JWT revocation list is explicitly out of scope.
- **Anonymous logout trade-off**: because the endpoint requires only a refresh token, anyone who obtains any refresh token from a given family (including an expired or already-consumed one, e.g. from logs) can force-log-out that session. This is a deliberate choice — requiring an access token would block logout when the access token has expired, which is a common case. Callers who need stronger assurance should keep refresh tokens out of logs and treat them as secrets at least as sensitive as access tokens.
- **A browser session's sign-out** with the refresh-token cookie is `POST {Path}/logout` (section 8), not this route. It takes no body, also needs no access token and always answers 204, but it revokes only the family of the token in the cookie, and only on a `POST` from an allowed origin, so another page cannot sign the user out.

```csharp
// The logout endpoint is on by default; allowRefresh must be opted in explicitly.
app.AddAuthEndpoints(allowRefresh: true);
// Or standalone: app.AddLogoutEndpoint();
```

**Bulk session revocation (`IRefreshTokenService.InvalidateAllSessionsAsync`)** — invalidates every refresh token family for a subject at once. Intended for flows where all existing sessions must be kicked:

- Password change
- Role demotion
- Admin-forced logout

```csharp
public class AccountService
{
    private readonly IRefreshTokenService _refreshTokenService;

    public AccountService(IRefreshTokenService refreshTokenService)
    {
        _refreshTokenService = refreshTokenService;
    }

    public async Task ChangePasswordAsync(string userId, string newPassword)
    {
        // ... hash and persist new password ...

        // Kick every existing session for this user.
        await _refreshTokenService.InvalidateAllSessionsAsync(userId);
    }
}
```

The library does not expose an HTTP endpoint for admins to revoke other users' sessions — build your own around `InvalidateAllSessionsAsync` if you need one.

**Single-session enforcement (`ConcurrentSessionPolicy.SingleSession`)** — makes every new login automatically revoke the subject's existing sessions, so only the newest login stays live. Opt in on the service registration:

```csharp
builder.Services.AddRefreshTokenService<MyStore>(
    concurrentSessionPolicy: ConcurrentSessionPolicy.SingleSession);
```

- The default, `ConcurrentSessionPolicy.AllowMultiple`, places no limit on concurrent sessions — each login coexists with any existing ones.
- Under `SingleSession`, every new session (`StartSessionAsync`, `CreateRefreshTokenAsync`, `CreateRefreshTokenWithFamilyAsync`) invalidates every existing family for the subject before storing the new one. Earlier sessions can no longer refresh, and any still-live access token expires within its (short) lifetime. Use it for "no shared accounts" / single-session requirements such as EU GMP Annex 11 or 21 CFR Part 11 §11.200.
- This is the automatic, per-login counterpart to the manual `InvalidateAllSessionsAsync`. Reach for `SingleSession` when "newest login wins" should be a standing policy; call `InvalidateAllSessionsAsync` for one-off, event-driven kicks (password change, role demotion, admin-forced logout). Both go through the same `IRefreshTokenStore.InvalidateAllFamiliesForUserAsync` primitive and surface the same `SessionRevocationResult` shape.
- When enforcement actually revokes at least one prior session, the service fires `IAuthAuditLogger.OnConcurrentSessionsRevokedAsync` — distinct from `OnSessionsInvalidatedAsync` so you can audit automatic, login-driven revocations separately. See Section 10.
- **Concurrency caveat**: enforcement is two store calls (invalidate, then store), not one transaction. Two logins for the same subject racing concurrently can each miss the other's not-yet-stored family and both stay live. If you need a hard guarantee, serialize concurrent logins for the same subject in your store (a per-subject lock or a unique constraint) — the library cannot, because `IRefreshTokenStore` has no atomic store-and-invalidate-others operation.

**Targeted session supersession on re-issue (`IRefreshTokenService.RetireFamilyAsync`)** — when an endpoint re-mints a fresh token pair for an *already-authenticated* subject (for example an "active organization switch" that re-issues the access token with a changed claim), it mints a **new** refresh-token family while the caller's **prior** family stays live until it expires. To retire *exactly that prior family* as part of the re-mint — and only it, leaving the subject's other devices live — without the misleading `Logout` record that `LogoutAsync` would produce, use `RetireFamilyAsync`:

```csharp
// At the re-issue endpoint (the caller is already authenticated):
string? priorFamilyId = HttpContext.GetRefreshFamilyId();

// Mint the new pair carrying the changed claim. StartSessionAsync puts the new family id on its
// first access token, so the new session can be retired the same way later.
SessionStartResult session = await _refreshTokenService.StartSessionAsync(
    jwtTokenService, HttpContext.GetUserId()!, "user", claimsWithNewActiveOrganization, roles);

// Retire the caller's prior family. Other devices stay live; the event is audited as a
// supersession (OnSessionSupersededAsync), not a logout.
await _refreshTokenService.RetireFamilyAsync(priorFamilyId, HttpContext.GetUserId());
```

- **How the prior family is named.** The refresh token family id is carried on every access token the refresh token service issues, the first one from `StartSessionAsync` and every refreshed one, as the `family_id` claim (`EasyReasyClaimTypes.RefreshFamilyId`), readable with `HttpContext.GetRefreshFamilyId()` (or `EasyReasyClaim.RefreshFamilyId`). The claim is injected authoritatively from the server-side family id, so it is stable across a family's rotations and cannot be spoofed via stored claims. Exposing it in the signed, client-readable JWT is intended and safe: it is the client's own opaque session id, and possessing it grants no ability to revoke the session — retirement is a server-only operation.
- **`subject` is for the audit row only.** The service cannot derive the subject from a family id, so pass it from the access token (`HttpContext.GetUserId()`). It is recorded on the `FamilyRetirementResult`; it does not affect which family is retired.
- **Null/whitespace is a clean no-op** — no store call, no audit hook, no throw. An access token issued without a refresh token family (by an app with no refresh service, or built by hand) carries no `family_id`, so `GetRefreshFamilyId()` returns `null` and `RetireFamilyAsync(null)` simply does nothing; a re-issue endpoint can pass the claim straight through.
- This is the targeted, audited counterpart to `IRefreshTokenStore.InvalidateFamilyAsync` — distinct from the global `SingleSession` policy (which kills every other session) and from the bulk `InvalidateAllSessionsAsync`. When a non-empty family id is retired, the service fires `IAuthAuditLogger.OnSessionSupersededAsync`. See Section 10.
- **Assumes `ConcurrentSessionPolicy.AllowMultiple` (the default).** Under `SingleSession`, minting the new pair already revokes the subject's *other* families during creation, so the prior family is gone before `RetireFamilyAsync` runs and "other devices stay live" no longer applies — targeted retirement is redundant there.

### 10. Security Audit Logging (ISO 27001 A.9 / A.12)

Every authentication event the library surfaces — success or failure — is reported through a single optional DI service: `IAuthAuditLogger`. Register an implementation and the built-in endpoints (plus the programmatic triggers `RefreshTokenService.InvalidateAllSessionsAsync` and single-session enforcement on login) will invoke it with a structured result object. Provider integration packages route through the same service: each provider package's sign-in endpoint (such as `EasyReasy.Auth.Google`'s) invokes `OnExternalAuthAsync`, so external sign-ins land in the same audit sink as everything else. A provider package builds that endpoint on `ExternalSignInEndpoint.HandleAsync`, which writes the audit record, then on success sets the access-token cookie and calls `MarkAuthenticationSucceeded`, and answers 200 or 401, the same way for every provider. `ExternalAuthResult.FailureReason` sorts every provider's refusals into the same few categories; `FailureDetail` carries the provider package's own name for the refusal (for example `TenantNotAllowed` from EasyReasy.Auth.Microsoft) when it reports one, so the record can tell refusals within a category apart.

| Event | Hook | Control | Typical data to log |
|---|---|---|---|
| Successful / failed username+password login, and a request that carried no credentials (`MissingCredentials`) | `OnLoginAsync(httpContext, LoginResult)` | ISO 27001 A.12.4.1 | outcome, `AttemptedSubject`, `FailureReason`, IP, User-Agent, time |
| Successful / failed API key auth, and a request that carried no key (`MissingKey`) | `OnApiKeyAuthAsync(httpContext, ApiKeyAuthResult)` | ISO 27001 A.12.4.1 | outcome, `AttemptedClientId`, `FailureReason`, IP, User-Agent, time |
| Successful / failed external identity-provider sign-in (e.g. Google, Microsoft) | `OnExternalAuthAsync(httpContext, ExternalAuthResult)` | ISO 27001 A.12.4.1 | outcome, `Provider`, `AttemptedSubject`, `FailureReason`, `FailureDetail`, IP, User-Agent, time |
| Refresh (incl. `TheftDetected`, `DeniedByResolver`, `ResolverError`) | `OnRefreshAsync(httpContext, RefreshResult)` | ISO 27001 A.12.4.1 | outcome, `Subject`, `FamilyId`, `FailureReason`, IP, time |
| Logout | `OnLogoutAsync(httpContext, LogoutResult)` | ISO 27001 A.9.2.6 | `WasKnown`, `Subject`, `FamilyId`, IP, time |
| Bulk session revocation | `OnSessionsInvalidatedAsync(SessionRevocationResult)` | ISO 27001 A.9.2.6 | `Subject`, `InvalidatedFamilyCount`, time |
| Concurrent session revoked on login (`SingleSession` policy) | `OnConcurrentSessionsRevokedAsync(SessionRevocationResult)` | ISO 27001 A.9.2.6 | `Subject`, `InvalidatedFamilyCount`, time |
| Targeted session supersession on re-issue (`RetireFamilyAsync`) | `OnSessionSupersededAsync(httpContext, FamilyRetirementResult)` | ISO 27001 A.9.2.6 | `FamilyId`, `Subject`, IP, time |
| Verified / declined WebAuthn enrollment (**you invoke this**, see below) | `OnWebAuthnRegistrationAsync(httpContext, WebAuthnRegistrationResult)` | ISO 27001 A.12.4.1 | outcome, `FailureReason`, credential id, IP, time |
| Verified / declined WebAuthn second factor or passkey sign-in (**you invoke this**, see below) | `OnWebAuthnAuthenticationAsync(httpContext, WebAuthnAuthenticationResult)` | ISO 27001 A.12.4.1 | outcome, `Mode`, `FailureReason`, `SignCounterState`, credential id, IP, time |
| OAuth client registration, recorded or refused (section 17) | `OnOAuthClientRegistrationAsync(httpContext, OAuthClientRegistrationResult)` | ISO 27001 A.12.4.1 | outcome, `ClientId`, `ClientName`, `FailureCode`, IP, time |
| OAuth approval, a grant handler's refusal, or a denial | `OnOAuthAuthorizationAsync(httpContext, OAuthAuthorizationResult)` | ISO 27001 A.9.2.2 | `Outcome`, `Client`, `GrantId`, `Subject`, `RefusalDetail`, IP, time |
| OAuth token request, issued or refused (incl. `CodeReused`, `RefreshTokenReused`) | `OnOAuthTokenAsync(httpContext, OAuthTokenResult)` | ISO 27001 A.12.4.1 | outcome, `GrantType`, `ClientId`, `GrantId`, `Subject`, `FamilyId`, `FailureReason`, IP, time |
| OAuth revocation by a client | `OnOAuthRevocationAsync(httpContext, OAuthRevocationResult)` | ISO 27001 A.9.2.6 | `ClientId`, `WasKnown`, `GrantId`, `FamilyId`, IP, time |

A client's refresh at `/oauth/token` is reported to `OnOAuthTokenAsync` only, never to `OnRefreshAsync`, so first-party refresh records stay about browser sessions.

A sign-in that keeps the refresh token in the cookie (section 8) and is refused by the `Origin` check fires neither `OnLoginAsync` nor `OnExternalAuthAsync`: it is answered 403 before any credential is checked. The refresh-token cookie's refresh and sign-out report to `OnRefreshAsync` and `OnLogoutAsync` only when the request reaches the service. A request the `Origin` check refuses, from another page, fires neither hook, and nor does a refresh without the cookie, as from a signed-out browser checking for a session: neither tried a credential. The body logout, by contrast, fires `OnLogoutAsync` for every request.

⚠️ **The two WebAuthn hooks are the exception to the sentence above this table.** Half of each ceremony runs in the browser, so this library ships no endpoint for either one and `WebAuthnVerifier` is a pure function that takes neither an `HttpContext` nor a logger — nothing fires these for you. Resolve `IAuthAuditLogger` and call the hook yourself after verifying, as [section 13](#13-webauthn--fido2-second-factor-and-passkey-sign-in) shows. A second factor that was presented and rejected is the record an intrusion is most likely to appear in, and `WebAuthnAuthenticationFailureReason.SignCounterRegressed` in particular is WebAuthn's one signal of a cloned credential — worth alerting on rather than counting. Record `Mode` with it: a declined `Discoverable` result is a first-factor login attempt with no known user, which belongs with failed password logins, not with failed second factors.

All methods have default no-op implementations — implement only the events you care about. The result objects deliberately never carry a raw password or a raw API key, so failure records are safe to serialise to your log store.

⚠️ **Not every reported event is an authentication attempt.** A request missing a required credential field is answered with a `400` (see Section 3), and `OnLoginAsync` / `OnApiKeyAuthAsync` still fire once for it so the attempt stays attributable — with `LoginFailureReason.MissingCredentials` / `ApiKeyAuthFailureReason.MissingKey`, and `Success == false` like any other failure. **A consumer counting failed attempts per account must exclude the reasons that report a request which never became an attempt**, or anyone can lock any account they can name without ever guessing a credential. `AttemptedSubject` / `AttemptedClientId` is populated when the request supplied an identifier and `null` when the identifier is what was missing.

⚠️ **That path is not rate limited.** A `400` neither increments nor clears the progressive-delay failure count, so an anonymous caller can drive audit writes through your `IAuthAuditLogger` as fast as it can post. This is deliberate — a request that never became an attempt should not count as a failed one — but if your audit sink is a database, budget for it or rate limit ahead of the endpoint.

⚠️ **Do not serialise the whole result object on the success path.** `LoginResult`, `ApiKeyAuthResult`, and `ExternalAuthResult` embed an `AuthResponse` that carries the issued JWT access token and (when refresh tokens are enabled) the raw refresh token — both are bearer credentials. Log **metadata** from the result (`Success`, `AttemptedSubject` / `AttemptedClientId`, `FailureReason`, `FailureDetail`) — never log `result.AuthResponse` with a structured logger's destructuring syntax (e.g. Serilog `{@result}`) or `JsonSerializer.Serialize(result)`. The example below follows the right pattern.

```csharp
public class MyAuditLogger : IAuthAuditLogger
{
    private readonly ILogger<MyAuditLogger> _logger;

    public MyAuditLogger(ILogger<MyAuditLogger> logger) { _logger = logger; }

    public Task OnLoginAsync(HttpContext ctx, LoginResult result)
    {
        _logger.LogInformation(
            "auth.login {Outcome} subject={Subject} reason={Reason} ip={Ip}",
            result.Success ? "success" : "failure",
            result.AttemptedSubject,
            result.FailureReason,
            ctx.Connection.RemoteIpAddress);
        return Task.CompletedTask;
    }

    public Task OnRefreshAsync(HttpContext? ctx, RefreshResult result)
    {
        // TheftDetected and DeniedByResolver are particularly worth alerting on —
        // both can indicate a compromised session or a policy state change (password
        // expiry, role revocation, account disable) that just blocked a refresh.
        _logger.LogInformation(
            "auth.refresh {Outcome} subject={Subject} family={Family} reason={Reason}",
            result.Success ? "success" : "failure",
            result.Subject, result.FamilyId, result.FailureReason);
        return Task.CompletedTask;
    }

    public Task OnLogoutAsync(HttpContext? ctx, LogoutResult result)
    {
        if (result.WasKnown)
        {
            _logger.LogInformation(
                "auth.logout subject={Subject} family={Family}",
                result.Subject, result.FamilyId);
        }
        return Task.CompletedTask;
    }

    public Task OnSessionsInvalidatedAsync(SessionRevocationResult result)
    {
        _logger.LogInformation(
            "auth.sessions_revoked subject={Subject} count={Count}",
            result.Subject, result.InvalidatedFamilyCount);
        return Task.CompletedTask;
    }

    public Task OnSessionSupersededAsync(HttpContext? ctx, FamilyRetirementResult result)
    {
        // A specific prior session was retired by a re-issue (see Section 9) — distinct from a
        // logout and from global single-session enforcement.
        _logger.LogInformation(
            "auth.session_superseded subject={Subject} family={Family}",
            result.Subject, result.FamilyId);
        return Task.CompletedTask;
    }

    public Task OnOAuthTokenAsync(HttpContext ctx, OAuthTokenResult result)
    {
        // CodeReused and RefreshTokenReused mean one of two presenters was not the client: alert on them.
        _logger.LogInformation(
            "auth.oauth_token {Outcome} grant_type={GrantType} client={Client} grant={Grant} subject={Subject} reason={Reason}",
            result.Success ? "success" : "failure",
            result.GrantType, result.ClientId, result.GrantId, result.Subject, result.FailureReason);
        return Task.CompletedTask;
    }
}

// Program.cs
builder.Services.AddSingleton<IAuthAuditLogger, MyAuditLogger>();
```

The audit logger runs in the request scope, so implementations may resolve scoped dependencies. Implementations must not throw — an exception will propagate out of the endpoint and turn a successful auth into a 500.

### 11. Sensitive Request Bodies (do not log)

Four endpoints accept secrets in the request body. Exclude them from any body-logging middleware you run:

| Path | Secret in body |
|---|---|
| `POST /api/auth/login` | password |
| `POST /api/auth/apikey` | API key |
| `POST /api/auth/refresh` | refresh token |
| `POST /api/auth/logout` | refresh token |

The library already redacts these via `ToString()` on the request DTOs (so structured logging that serialises the DTO object is safe). The risk is raw-stream logging that reads the request body before model binding.

Define a shared path-matching helper and reuse it everywhere you exclude sensitive paths. In a top-level `Program.cs` this is a local function; inside a class it should be a `private static` method.

```csharp
// Program.cs (top-level statements) — local function
static bool IsSensitiveAuthPath(PathString path) =>
    path.StartsWithSegments("/api/auth/login") ||
    path.StartsWithSegments("/api/auth/apikey") ||
    path.StartsWithSegments("/api/auth/refresh") ||
    path.StartsWithSegments("/api/auth/logout");
```

**`Microsoft.AspNetCore.HttpLogging`**

```csharp
builder.Services.AddHttpLogging(options =>
{
    options.LoggingFields = HttpLoggingFields.All;
    options.MediaTypeOptions.AddText("application/json");
});

app.UseWhen(
    ctx => !IsSensitiveAuthPath(ctx.Request.Path),
    branch => branch.UseHttpLogging());
```

**Serilog request logging**

```csharp
app.UseSerilogRequestLogging(options =>
{
    options.EnrichDiagnosticContext = (diag, ctx) =>
    {
        if (IsSensitiveAuthPath(ctx.Request.Path)) return;
        // only enrich with body contents for non-sensitive paths
    };
});
```

**OpenTelemetry** — ensure any `AspNetCoreInstrumentationOptions.EnrichWithHttpRequest` callback that captures request bodies checks the same path list.

### 12. TOTP and Secret Encryption Primitives

Low-level, storage-agnostic building blocks for multi-factor authentication: an RFC 6238 (TOTP) code generator covering the whole enrollment-to-validation path, a base32 codec, and an AES-256-GCM cipher for holding the shared secret encrypted at rest, whose key can be rotated without downtime. They hold nothing — no clock, no persistence, no DI required (the only ambient dependency anywhere is the system CSPRNG the secret and the cipher's nonces come from) — so the enrollment, storage, and replay-protection policy stay entirely in your application.

```csharp
public sealed class Rfc6238TotpGenerator
{
    // Defaults (6 digits, 30-second steps) match mainstream authenticator apps; digits must be 6–8.
    Rfc6238TotpGenerator(int digits = 6, int stepSeconds = 30);
    // A fresh 20-byte secret: RFC 4226 §4 requires ≥128 bits and recommends 160, an HMAC-SHA1 output.
    static byte[] GenerateSecret();
    // The otpauth:// URI an authenticator app scans, carrying this instance's digits and period.
    string BuildProvisioningUri(string issuer, string accountName, ReadOnlySpan<byte> secret);
    long GetTimeStep(DateTimeOffset timestamp);
    string Generate(ReadOnlySpan<byte> secret, long timeStep);
    // Reports the matched step so you can persist it and reject replay.
    bool TryValidate(ReadOnlySpan<byte> secret, string code, long currentStep, int window, out long matchedStep);
}

public static class Base32   // RFC 4648, encodes without padding
{
    static string Encode(ReadOnlySpan<byte> data);
    // Ignores whitespace, tolerates trailing '=', case-insensitive; throws on a bad character or count.
    static byte[] Decode(string input);
}

public interface ISecretCipher   // AesGcmSecretCipher is the AES-256-GCM implementation
{
    byte EnvelopeVersion { get; }                   // leading envelope byte; identifies the layout Encrypt writes
    byte[] Encrypt(ReadOnlySpan<byte> plaintext);   // self-describing envelope, led by its version byte
    byte[] Decrypt(ReadOnlySpan<byte> envelope);    // throws on tamper / wrong key
}
```

`BuildProvisioningUri` emits the digit count and time-step **of the instance you call it on**, so the URI an authenticator app provisions from cannot disagree with the codes that same instance validates. A hand-built URI can, and the mismatch surfaces only as codes that never match. The third thing an app reads from the URI, `algorithm`, is written as a fixed `SHA1` — correct because the generator is HMAC-SHA1 and offers no choice of anything else. It rejects an empty or whitespace issuer or account name, an empty secret, and a `:` in either string — the colon separates the two halves of the URI's label, so one inside a component silently corrupts how the app splits it.

`Base32` is a generic RFC 4648 codec. TOTP enrollment uses `Encode` for both halves of what you show the user — the `secret=` parameter of the URI and the secret they type in by hand — and `Decode` for the reverse direction: taking a secret a user pastes back in, from an existing enrollment being imported or a recovery flow.

`Decode` is lenient about **presentation**, because a human types or pastes the input: whitespace is ignored wherever it appears (so the space-grouped layout authenticator apps display, `MZXW 6YTB OI`, decodes as shown), trailing `=` padding is tolerated, and the alphabet is matched case-insensitively. Input carrying no base32 characters at all — empty, only whitespace, only padding — decodes to an empty array. It is strict about the **characters themselves**, which is the opposite concern: a character outside the alphabet, a character count no encoding could have produced, and a final character carrying bits past the last whole byte all raise `FormatException` rather than being skipped or truncated. Between them those catch most single-character slips — but not all of them, since a dropped character can still land on a producible count with zero-looking pad bits. Treat it as a guard against decoding into a silently different secret, not as a checksum: it is what stops a typo becoming an unexplained wrong code later.

Register the cipher with a 32-byte key kept **outside** your datastore (e.g. an environment variable), so a database or backup dump alone can't recover the secret:

```csharp
byte[] key = Convert.FromBase64String(Environment.GetEnvironmentVariable("MFA_SECRET_ENCRYPTION_KEY")!);
builder.Services.AddSingleton<ISecretCipher>(new AesGcmSecretCipher(key));
builder.Services.AddSingleton<Rfc6238TotpGenerator>();
```

**Enrollment** — generate a secret, store the ciphertext, show the user a QR code and the typable secret:
```csharp
string provisioningUri;
string manualEntrySecret;

byte[] secret = Rfc6238TotpGenerator.GenerateSecret();
try
{
    // Build what the user has to receive first: BuildProvisioningUri rejects a bad issuer or account
    // name, and a throw after the write would leave an enrollment stored that nobody can complete.
    provisioningUri = _totp.BuildProvisioningUri("Acme Corp", user.Email, secret); // render as a QR code
    manualEntrySecret = Base32.Encode(secret);                                     // for typing in by hand

    // Persisting EnvelopeVersion alongside the ciphertext lets you find rows on an older format to re-encrypt.
    // To rotate keys, store CurrentKeyId too (see "Rotating the encryption key" below).
    await _store.SaveEnrollment(userId, _cipher.Encrypt(secret), _cipher.EnvelopeVersion);
}
finally
{
    // Don't leave the plaintext secret lingering in a managed buffer longer than needed.
    CryptographicOperations.ZeroMemory(secret);
}
```

**Verification** — decrypt, validate within a ±1-step skew window, then advance the replay high-water-mark:
```csharp
byte[] secret = _cipher.Decrypt(await _store.GetCiphertext(userId));
try
{
    long currentStep = _totp.GetTimeStep(DateTimeOffset.UtcNow);
    if (_totp.TryValidate(secret, presentedCode, currentStep, window: 1, out long matchedStep)
        // RFC 6238 §5.2: atomically require matchedStep > the stored last-used step, then store it. This
        // rejects any code at or below the last accepted step, including a still-in-window neighbour.
        && await _store.TryAdvanceLastUsedStep(userId, matchedStep))
    {
        // code accepted
    }
}
finally
{
    CryptographicOperations.ZeroMemory(secret);
}
```

**Replay protection is yours to enforce — and it is the part that gets written wrong.** The library deliberately ships no coordinator for it, because the step it has to claim lives in your datastore. The shape above is the whole pattern, and every clause of it matters:

- **`TryValidate` alone is not acceptance.** It answers whether the code matches *some* step in the skew window; a code stays valid for the whole window, so the same one replays successfully until it falls out. Acceptance is `TryValidate` **and** winning the step.
- **Claim the step atomically, in the store.** `TryAdvanceLastUsedStep` should be a single conditional write — `UPDATE … SET last_used_step = @matchedStep WHERE user_id = @userId AND (last_used_step IS NULL OR last_used_step < @matchedStep)` — accepting only if it updated a row. Read-then-write in application code leaves a window where two concurrent requests both read the old value and both accept the same code.
- **Advance to a high-water-mark, not a used-code set.** Requiring `matchedStep` to be strictly greater than the stored step rejects a still-in-window *neighbouring* step too, which per-code consumption alone would leave open.
- **The same call is what confirms enrollment.** Validating the confirmation code through this path claims its step, so the code the user just typed cannot be replayed at the next step-up moments later.
- **Zero the plaintext secret in a `finally`.** `CryptographicOperations.ZeroMemory` on every path out, including the rejection paths. It reaches the `byte[]` and nothing else: the provisioning URI and the manual-entry string are immutable managed strings holding the same secret, and .NET gives you no way to erase them — they live until they are collected. That is unavoidable, so treat it as the reason to build them once, at enrollment, and never to log or cache either one.

#### Rotating the encryption key

`new AesGcmSecretCipher(key)` writes version 1 envelopes, which do not record which key sealed them. To rotate the key, build the cipher from a keyring instead. Each key carries an id you choose, from 0 to 255, and every envelope it seals is version 2 and records that id: `[version=2][keyId][nonce][tag][ciphertext]`. The version byte and the key id are authenticated along with the ciphertext, so a rewritten id fails the tag check rather than opening under another key.

```csharp
public sealed class SecretCipherKey
{
    SecretCipherKey(byte id, byte[] key);   // the key bytes are copied
    byte Id { get; }
}

public interface IRotatableSecretCipher : ISecretCipher   // AesGcmSecretCipher implements it
{
    byte? CurrentKeyId { get; }                      // the id Encrypt seals with; null for the single-key constructor
    bool IsStale(ReadOnlySpan<byte> envelope);       // reads the header: an older version or another key than Encrypt writes now
    byte[] ReEncrypt(ReadOnlySpan<byte> envelope);   // opens and reseals under the current key; a current envelope comes back unchanged
}

// Every problem is reported in one ArgumentException: no keys, a duplicate id, a key that is not
// 32 bytes, or a currentKeyId or versionOneKeyId that names no held key.
AesGcmSecretCipher(IEnumerable<SecretCipherKey> keys, byte currentKeyId, byte? versionOneKeyId);
```

`currentKeyId` is the key `Encrypt` seals with. `Decrypt` opens envelopes sealed by any held key. `versionOneKeyId` names the held key that opens version 1 envelopes, which carry no id: the key you used before rotation. Pass `null` once no version 1 values remain, after which one fails to decrypt. An envelope naming a key the cipher does not hold throws a `CryptographicException` that names the id, so a key retired too early is easy to spot.

Ids are yours to assign, so they stay the same across restarts and deployments. Never reuse an id for a different key while values sealed by the old one may remain. Build the keyring in code, for example from environment variables:

```csharp
SecretCipherKey[] keys =
{
    new SecretCipherKey(1, Convert.FromBase64String(Environment.GetEnvironmentVariable("MFA_SECRET_ENCRYPTION_KEY_1")!)),
    new SecretCipherKey(2, Convert.FromBase64String(Environment.GetEnvironmentVariable("MFA_SECRET_ENCRYPTION_KEY_2")!)),
};
byte currentKeyId = byte.Parse(Environment.GetEnvironmentVariable("MFA_SECRET_ENCRYPTION_CURRENT_KEY_ID")!);

AesGcmSecretCipher cipher = new AesGcmSecretCipher(keys, currentKeyId, versionOneKeyId: 1);
builder.Services.AddSingleton<IRotatableSecretCipher>(cipher);
builder.Services.AddSingleton<ISecretCipher>(cipher);
```

**Finding stale values.** A value is stale when it was written in an older envelope version or under a key other than the current one. Version 1 values are always stale under a keyring, even when the key that opens them is current, because they don't record their key and so would keep it from ever being retired. There are two ways to find them:

- **Store `CurrentKeyId` beside the ciphertext**, next to the `EnvelopeVersion` the enrollment example stores. With the cipher injected as `IRotatableSecretCipher`, that write becomes `SaveEnrollment(userId, _cipher.Encrypt(secret), _cipher.EnvelopeVersion, _cipher.CurrentKeyId)`. Then query: `WHERE envelope_version <> @envelopeVersion OR key_id <> @currentKeyId`. A version 1 row has no key id, and the first clause catches it.
- **Call `IsStale` on each stored envelope**, if you didn't store the id. It reads the header only and decrypts nothing.

**The walkthrough**, starting from a single key that has been writing version 1 values:

1. **Add the new key, held but not current.** Give the existing key id 1 and the new key id 2, with `currentKeyId: 1` and `versionOneKeyId: 1`, and deploy that to every instance. Nothing new is sealed by key 2 yet, but every instance can now open what it will seal.
2. **Make the new key current.** Set `currentKeyId: 2` and deploy. New values are sealed by key 2. Doing step 1 everywhere first is what keeps a multi-instance rollout safe: skip it, and an instance still running the old keyring meets key id 2 mid-rollout and fails to open it. The library can't enforce this order across instances, so the deployment has to.
3. **Re-encrypt in the background.** `ReEncrypt` opens a stale value and seals it under the current key without the plaintext passing through your code:

    ```csharp
    foreach (StoredSecret row in await _store.GetStaleSecrets(_cipher.EnvelopeVersion, _cipher.CurrentKeyId))
    {
        byte[] reEncrypted = _cipher.ReEncrypt(row.Ciphertext);
        // Write back only if the row still holds the ciphertext you read, so a user who re-enrolled
        // while the job ran keeps the new secret instead of getting the old one back.
        await _store.TryReplaceCiphertext(row.UserId, row.Ciphertext, reEncrypted, _cipher.EnvelopeVersion, _cipher.CurrentKeyId);
    }
    ```

4. **Drop the old key** once no stale value remains: hold only key 2, with `versionOneKeyId: null`, and deploy. A value key 1 sealed now fails to decrypt with an exception naming key id 1.

The next rotation repeats steps 1 to 4 with a key 3.

**Upgrade every instance to 5.11.0 before step 1.** From 5.11.0 the single-key cipher opens version 2 envelopes with its one key whatever their id, so an instance still on `new AesGcmSecretCipher(key)` reads what step 1 instances write under that same key. The same rule makes rolling back from a keyring to `new AesGcmSecretCipher(key)` safe, since values written in between stay readable. An envelope sealed by a different key still fails the tag check, because the id is authenticated. The single-key cipher can't tell that apart from tampering, so it throws a plain `AuthenticationTagMismatchException` that names no key id, unlike a keyring meeting an id it does not hold. Earlier versions of the package reject version 2 envelopes outright, so neither guarantee covers an instance running one, nor a rollback to one once version 2 values exist.

**Key Features:**
- RFC 6238 TOTP over RFC 4226 HOTP with HMAC-SHA1 (what mainstream authenticator apps implement), configurable digit count and time-step
- Enrollment covered end to end: a correctly-sized random secret, the `otpauth://` provisioning URI, and the base32 encoding both the URI and manual entry need
- The provisioning URI advertises the instance's own digits and period, so it cannot drift out of agreement with what that instance validates
- Constant-time code comparison; validation reports the matched step so the caller can reject any code at or below the last accepted step (RFC 6238 §5.2 high-water-mark)
- AES-256-GCM authenticated encryption — a tampered or wrong-key ciphertext fails closed rather than returning garbage
- Self-describing ciphertext envelope with a leading, integrity-protected version byte for future format evolution
- Key rotation without downtime: each envelope records the id of the key that sealed it, the cipher opens envelopes sealed by any key it holds, and `ReEncrypt` moves old values to the current key so the old key can be retired
- Stateless: the application owns the clock, the secret store, and the atomic replay high-water-mark

### 13. WebAuthn / FIDO2: Second Factor and Passkey Sign-in

Server-side verification of the two WebAuthn ceremonies (security keys, Touch ID, Face ID, Windows Hello and synced passkeys), in two modes: a second factor for a user who has **already** passed a first one, and [usernameless passkey sign-in](#passkey-sign-in-usernameless), where the passkey is the whole login. Like the TOTP primitives above, these types hold nothing: `WebAuthnVerifier` is a pure function of its arguments, so the credential store, the enrollment state machine and the policy for a declined ceremony all stay in your application.

Scope, deliberately: **two modes, each reached only through its own methods** — the second factor, whose options always ask for a `discouraged` resident key and refuse an empty allow-list, and [usernameless passkey sign-in](#passkey-sign-in-usernameless), whose methods carry `Discoverable` in their names, ask for a `required` resident key and always require user verification; neither exposes a resident-key setting; **attestation `none` only** — the ceremony proves possession of a key, not which authenticator model holds it; **ES256 and RS256 only**, the two algorithms every authenticator in use implements.

```csharp
public sealed class WebAuthnRelyingParty   // validated at construction; every error reported at once
{
    // id is the domain credentials are scoped to; every origin must be that domain or a subdomain of it.
    WebAuthnRelyingParty(string id, string name, IEnumerable<string> origins);
    string Id { get; }
    string Name { get; }
    IReadOnlySet<string> Origins { get; }   // non-empty; https, or http for a loopback host
}

public sealed class WebAuthnOptionsGenerator   // what the browser is handed
{
    const int ChallengeSizeInBytes = 32;
    const int DefaultTimeoutMilliseconds = 60_000;
    WebAuthnOptionsGenerator(WebAuthnRelyingParty relyingParty);
    PublicKeyCredentialCreationOptions CreateRegistrationOptions(
        PublicKeyCredentialUserEntity user,
        WebAuthnUserVerificationRequirement userVerification,
        IEnumerable<string>? excludeCredentialIds = null,      // the user's existing credentials
        WebAuthnAuthenticatorAttachment? authenticatorAttachment = null,
        int timeoutMilliseconds = DefaultTimeoutMilliseconds);
    // The same, with each credential's stored transports written into its excludeCredentials entry.
    PublicKeyCredentialCreationOptions CreateRegistrationOptions(
        PublicKeyCredentialUserEntity user,
        WebAuthnUserVerificationRequirement userVerification,
        IEnumerable<WebAuthnCredentialReference> excludeCredentials,
        WebAuthnAuthenticatorAttachment? authenticatorAttachment = null,
        int timeoutMilliseconds = DefaultTimeoutMilliseconds);
    // allowCredentialIds must be non-empty: an empty allow-list is passkey sign-in, which is
    // CreateDiscoverableAuthenticationOptions below.
    PublicKeyCredentialRequestOptions CreateAuthenticationOptions(
        IEnumerable<string> allowCredentialIds,
        WebAuthnUserVerificationRequirement userVerification,
        int timeoutMilliseconds = DefaultTimeoutMilliseconds);
    // The same, with each credential's stored transports written into its allowCredentials entry, so
    // the browser can go straight to the authenticator the user enrolled.
    PublicKeyCredentialRequestOptions CreateAuthenticationOptions(
        IEnumerable<WebAuthnCredentialReference> allowCredentials,
        WebAuthnUserVerificationRequirement userVerification,
        int timeoutMilliseconds = DefaultTimeoutMilliseconds);

    // Passkey sign-in (usernameless). residentKey "required", user verification always required.
    PublicKeyCredentialCreationOptions CreateDiscoverableRegistrationOptions(
        PublicKeyCredentialUserEntity user,                    // id: the stable, opaque user id
        IEnumerable<WebAuthnCredentialReference> excludeCredentials,
        WebAuthnAuthenticatorAttachment? authenticatorAttachment = null,
        int timeoutMilliseconds = DefaultTimeoutMilliseconds);
    // allowCredentials: [], user verification always required.
    PublicKeyCredentialRequestOptions CreateDiscoverableAuthenticationOptions(
        int timeoutMilliseconds = DefaultTimeoutMilliseconds);
}

// A stored credential handed back to the generator. Pass both values exactly as registration reported
// them; null or empty transports leave the field out, as the credential-id overloads do.
public sealed class WebAuthnCredentialReference
{
    WebAuthnCredentialReference(string credentialId, IReadOnlyList<string>? transports = null);
    string CredentialId { get; }
    IReadOnlyList<string>? Transports { get; }
}

public sealed class WebAuthnVerifier   // pure; no HTTP context, no DI, no storage
{
    WebAuthnVerifier(WebAuthnRelyingParty relyingParty);
    WebAuthnRegistrationResult VerifyRegistration(
        WebAuthnRegistrationResponse response, string expectedChallenge,
        WebAuthnUserVerificationRequirement userVerification);
    WebAuthnAuthenticationResult VerifyAuthentication(            // second factor; ignores the user handle
        WebAuthnAuthenticationResponse response, string expectedChallenge,
        WebAuthnStoredCredential storedCredential,
        WebAuthnUserVerificationRequirement userVerification);

    // Passkey sign-in. User verification is fixed at Required; there is no parameter for it.
    WebAuthnRegistrationResult VerifyDiscoverableRegistration(
        WebAuthnRegistrationResponse response, string expectedChallenge);
    WebAuthnAuthenticationResult VerifyDiscoverableAuthentication(
        WebAuthnAuthenticationResponse response, string expectedChallenge,
        WebAuthnStoredCredential storedCredential,
        byte[] storedUserHandle);                                 // the owner's id bytes, as registered
}

// What registration reports, and what authentication takes back. Both binary values are base64url
// strings in the encoding this library hands them out in, so they go into a database column and come
// back out of one without your application choosing an encoding.
public sealed class WebAuthnRegisteredCredential
{
    string CredentialId { get; }   // look the credential up by this
    string PublicKey { get; }      // COSE key, base64url
    CoseAlgorithm Algorithm { get; }
    uint SignCount { get; }
    Guid Aaguid { get; }                       // authenticator model, reported for you to store
    bool BackupEligible { get; }               // fixed for the credential's life
    bool BackedUp { get; }                     // can change; re-read it from every assertion
    IReadOnlyList<string>? Transports { get; } // recoverable from nowhere else — store it, hand it back
}

public sealed class WebAuthnStoredCredential
{
    WebAuthnStoredCredential(string credentialId, string publicKey, uint signCount);
}

public sealed class PublicKeyCredentialUserEntity
{
    // id is stored on the authenticator and readable back from it by anyone holding the device, so it
    // must be your stable, opaque user id (the bytes of a GUID) and never the email or anything else a
    // person could recognise or that can change. It is the only one of the three with a length limit
    // (64 bytes); a name that does not fit is truncated by whoever cannot store it, not refused.
    PublicKeyCredentialUserEntity(byte[] id, string name, string displayName);
}

// Both results: a declined ceremony is a reason on the result, not an exception.
public sealed class WebAuthnRegistrationResult
{
    bool Success { get; }
    WebAuthnRegisteredCredential? Credential { get; }        // null unless Success
    bool UserVerified { get; }
    WebAuthnRegistrationFailureReason? FailureReason { get; } // null unless declined
    string? FailureMessage { get; }                           // for logs, not for the user
}

public sealed class WebAuthnAuthenticationResult
{
    bool Success { get; }
    WebAuthnAuthenticationMode Mode { get; }                  // set by the verifier, accepted or declined
    uint SignCount { get; }                                   // write this back on every success
    WebAuthnSignCounterState? SignCounterState { get; }       // null on a declined assertion
    bool UserVerified { get; }
    bool BackedUp { get; }
    WebAuthnAuthenticationFailureReason? FailureReason { get; }
    string? FailureMessage { get; }
}

public enum WebAuthnSignCounterState { NotSupported, Advanced }
public enum WebAuthnAuthenticationMode { SecondFactor, Discoverable }
```

Both ceremonies answer with a result carrying a reason, never an exception — a security key that failed a check is an outcome of authentication, not an error in it. An `ArgumentException` from these methods means the *request body* was not a WebAuthn credential, or that an argument your application supplied was wrong; it never means a ceremony was declined.

**The WebAuthn types are members of your own request and response models.** Each carries a System.Text.Json converter. The options write exactly the bytes of their `ToJson()`, whatever serializer options your app uses (naming policy, null handling, enum converters, indentation), and they are never read back. A credential binds through the same parser as `FromJson`, with the same rules and the same 64 KiB bound, and a credential that is present but malformed becomes a `JsonException` carrying the parser's message, so model binding answers it with 400 before your handler runs. A `null` or missing `credential` member never reaches the parser and binds as `null`, so check for it, as below. `ToJson()` and `FromJson(string)` are for code that holds the JSON as text.

```csharp
// Your models: the page reads the options from "options" and posts the credential as "credential".
public sealed record RegistrationOptionsResponse(PublicKeyCredentialCreationOptions Options);
public sealed record RegistrationRequest(WebAuthnRegistrationResponse Credential);
public sealed record AuthenticationOptionsResponse(PublicKeyCredentialRequestOptions Options);
public sealed record AuthenticationRequest(WebAuthnAuthenticationResponse Credential);
```

```csharp
// 1. Enrolling an authenticator, for a user who is already signed in. Their existing credentials go
//    back as they were stored: each one's id and the transports its registration reported.
IEnumerable<WebAuthnCredentialReference> existingCredentials = (await store.GetCredentialsAsync(userId))
    .Select(credential => new WebAuthnCredentialReference(credential.CredentialId, credential.Transports));

PublicKeyCredentialCreationOptions options = generator.CreateRegistrationOptions(
    new PublicKeyCredentialUserEntity(userIdBytes, "ada@example.com", "Ada Lovelace"),
    WebAuthnUserVerificationRequirement.Required,
    excludeCredentials: existingCredentials);

await sessions.StoreChallengeAsync(sessionId, options.Challenge);   // yours to keep
return Results.Ok(new RegistrationOptionsResponse(options));          // parseCreationOptionsFromJSON(body.options)

// 2. Verifying what the browser posts back, bound from the body as a RegistrationRequest.
if (request.Credential == null) return Results.BadRequest();         // a null or missing member binds as null
WebAuthnRegistrationResult result = verifier.VerifyRegistration(
    request.Credential,
    await sessions.TakeChallengeAsync(sessionId),
    WebAuthnUserVerificationRequirement.Required);

await auditLogger.OnWebAuthnRegistrationAsync(httpContext, result);
if (!result.Success) return Results.BadRequest();
await store.AddCredentialAsync(userId, result.Credential!);          // against this user

// 3. Stepping up: hand out an allow-list of that user's credentials, built the same way as in step 1.
//    The transports are what let the browser go straight to the authenticator they enrolled.
IEnumerable<WebAuthnCredentialReference> allowCredentials = (await store.GetCredentialsAsync(userId))
    .Select(credential => new WebAuthnCredentialReference(credential.CredentialId, credential.Transports));

PublicKeyCredentialRequestOptions requestOptions = generator.CreateAuthenticationOptions(
    allowCredentials, WebAuthnUserVerificationRequirement.Required);

await sessions.StoreChallengeAsync(sessionId, requestOptions.Challenge);
return Results.Ok(new AuthenticationOptionsResponse(requestOptions)); // parseRequestOptionsFromJSON(body.options)

// 4. Verifying the assertion the browser posts back, bound from the body as an AuthenticationRequest.
if (request.Credential == null) return Results.BadRequest();
WebAuthnAuthenticationResponse response = request.Credential;

WebAuthnStoredCredential stored = await store.GetCredentialAsync(userId, response.Id)
    ?? throw new InvalidOperationException("no such credential for this user");

WebAuthnAuthenticationResult assertion = verifier.VerifyAuthentication(
    response, await sessions.TakeChallengeAsync(sessionId), stored, WebAuthnUserVerificationRequirement.Required);

await auditLogger.OnWebAuthnAuthenticationAsync(httpContext, assertion);
if (!assertion.Success) return Results.BadRequest();
await store.UpdateSignCountAsync(stored.CredentialId, assertion.SignCount);   // unconditionally
await store.UpdateBackedUpAsync(stored.CredentialId, assertion.BackedUp);     // it can have changed
```

**The page's side of this is three browser APIs, and a page without them converts the values itself.** The options travel to the browser as the JSON `PublicKeyCredential.parseCreationOptionsFromJSON()` and `parseRequestOptionsFromJSON()` consume, and what a ceremony posts back is what `PublicKeyCredential.toJSON()` writes. A page that has all three needs no encoding code of its own, which is why nothing above asks an application to encode anything.

Feature-detect them rather than assuming them — as `window.PublicKeyCredential?.parseCreationOptionsFromJSON`, not `typeof PublicKeyCredential.…`, which raises a `ReferenceError` in exactly the browsers the check is there to find — because where one is missing, the page converts between this JSON and the `ArrayBuffer`s `navigator.credentials` takes and returns. Both ceremonies also want the options nested under `publicKey`, as `navigator.credentials.create({ publicKey: options })`; the parse helpers return that inner object rather than the wrapper. These are the fields needing conversion, and there are no others:

- **Decode**, base64url to `ArrayBuffer`, before `navigator.credentials.create()`: `challenge`, `user.id`, and each `excludeCredentials[].id`. Before `navigator.credentials.get()`: `challenge` and each `allowCredentials[].id`.
- **Encode**, `ArrayBuffer` to base64url, into the body posted back: `response.clientDataJSON` for both ceremonies; `response.attestationObject` for a registration; and for an assertion `response.authenticatorData`, `response.signature`, and `response.userHandle` when the authenticator sent one.
- **Copy across unchanged**: `type`, `authenticatorAttachment`, and `id` — which the browser already exposes as the base64url of `rawId`, so `rawId` carries that same string. Parsing rejects a body whose two ids stand for different bytes, and does it with an `ArgumentException` (a `JsonException`, so a 400, when the credential is bound from a model): disagreeing ids are a malformed body rather than a declined ceremony.
- **Include `response.transports` on a registration**, the plain string array `getTransports()` returns. `toJSON()` sends it, and a body that leaves it out silently drops `WebAuthnRegisteredCredential.Transports` — the one value no later ceremony reports again.
- **Leave `transports` on each `allowCredentials[]` and `excludeCredentials[]` entry as it is.** It is already the string array `navigator.credentials` takes, and it only appears for a credential handed in as a `WebAuthnCredentialReference` with transports stored.

**Hand the transports back, not only the ids.** A credential whose `allowCredentials` entry names no transports may get the browser's full chooser — security key, phone, this device — instead of going straight to the Touch ID the user enrolled. The `WebAuthnCredentialReference` overloads write what registration reported into the entry, unchanged: there is no vocabulary check, so a transport newer than this library still goes back, and the only bounds are the ones registration applied (`WebAuthnAttestationResponse.MaximumTransportCount` and `MaximumTransportLength`), so anything registration accepted is accepted here. A credential with null or empty transports gets the entry the credential-id overloads write. Use the same overload for `excludeCredentials` at registration, so a stored credential goes back the same way in both ceremonies.

Padding is tolerated on every field the library decodes, so an encoder written in the page does not fail a ceremony over a spelling. `id` is the exception, and not because a check rejects it: it is kept exactly as sent, because it is the string your application looks the credential up by. A padded `id` therefore passes everything here and then matches nothing in your store, surfacing as a credential that does not exist. Send it canonical — the URL-safe alphabet, no padding — which is already what the browser's own `credential.id` is.

**What this library cannot do for you (second factor).** Verification answers whether the authenticator holding a given public key signed a given challenge. It never sees your session, so five things are yours, and getting any of them wrong leaves the factor looking like it works:

- **Look the credential up among *that user's* credentials.** A successful assertion proves someone holds the private key for the credential you passed in — not that it belongs to the user who passed the first factor. Fetching by credential id alone, across all users, turns the second factor into a check that anyone with any enrolled key can pass. The lookup is what ties the two factors to one person.
- **Store the challenge against the session and use it once.** `CreateRegistrationOptions` and `CreateAuthenticationOptions` return a fresh 32-byte challenge; a challenge that outlives its ceremony, or is shared between sessions, is what a replayed assertion needs. Hand back exactly the string you stored — it is checked strictly, so a value truncated by a narrow column is reported as your storage bug rather than as an attack.
- **Write the sign counter back on every success**, including when `SignCounterState` is `NotSupported`. It is 0 there, so storing it changes nothing — and having one unconditional write is what stops an authenticator that *starts* counting (a firmware update, or a different authenticator) from being compared forever against a value that stopped being updated.
- **Decide what a `SignCounterRegressed` result means.** WebAuthn's counter is its only clone signal, and a regression is evidence rather than proof: an authenticator restored from a backup regresses too. The library reports it and stops; locking the account, forcing re-enrollment, or alerting is policy.
- **Decide what a backed-up credential means for your threat model.** A synced credential proves access to the user's account rather than possession of one device, and whether that still counts as a second factor is yours to decide. A `discouraged` resident key does not settle it: discoverability and syncing are separate authenticator choices. Re-read `BackedUp` on every assertion and update what you stored — an eligible credential can become backed up later.

**The counter rule is not the strict comparison it looks like.** An authenticator that keeps no counter reports 0 on every assertion — Touch ID and Face ID among them, which is the factor most of your users will have — so the comparison is skipped when the stored and reported counts are *both* zero, and only then. That case is a successful result with `SignCounterState.NotSupported`; a counter that should have advanced and did not is a failure reason. The two look identical in the data and mean opposite things, so they are never reported alike: on any declined assertion `SignCounterState` is null.

**A development deployment gets its own relying party, with id `localhost`** — not a `http://localhost:5173` origin added to the production one. The relying-party id must be the registered domain of every origin it serves or a parent of it, so `localhost` and `example.com` cannot share one; browsers reject the pairing outright. A set of origins is for the case it exists for: several origins under one domain, such as `https://app.example.com` and `https://www.example.com` under the id `example.com`. Credentials are scoped to the relying-party id, so a credential enrolled against `localhost` is a development credential and never verifies in production, which is the correct outcome rather than a limitation.

#### Passkey sign-in (usernameless)

A "Sign in with passkey" button that needs no typing: the browser offers the passkeys it holds for your site, the user unlocks one with Face ID, Touch ID, a fingerprint or a PIN, and the assertion is the whole login. The security model is the one Apple, Google and GitHub use: usernameless, with user verification always required. It is a separate mode with its own four methods, and a second-factor flow cannot drift into it: `CreateAuthenticationOptions` refuses an empty allow-list, and `VerifyAuthentication` does not read the user handle.

Endpoints, the credential store and the challenge store stay yours, as for the second factor. Issuing the session is written out by hand below, because this is a first-factor login: it does not go through `ExternalSignInEndpoint.HandleAsync`, which would record a passkey login with `OnExternalAuthAsync` as an external-provider sign-in next to the WebAuthn record.

```csharp
// The request and response models are the second factor's, above.

// 1. Register a passkey, for a user who is already signed in. The user handle is their stable,
//    opaque id (here the bytes of their GUID), never their email.
IEnumerable<WebAuthnCredentialReference> existingCredentials = (await store.GetCredentialsAsync(user.Id))
    .Select(credential => new WebAuthnCredentialReference(credential.CredentialId, credential.Transports));

PublicKeyCredentialCreationOptions options = generator.CreateDiscoverableRegistrationOptions(
    new PublicKeyCredentialUserEntity(user.Id.ToByteArray(), user.Email, user.DisplayName),
    existingCredentials);

await sessions.StoreChallengeAsync(sessionId, options.Challenge);
return Results.Ok(new RegistrationOptionsResponse(options));

// ...and verify what the browser posts back, bound from the body as a RegistrationRequest.
if (request.Credential == null) return Results.BadRequest();
WebAuthnRegistrationResult registration = verifier.VerifyDiscoverableRegistration(
    request.Credential, await sessions.TakeChallengeAsync(sessionId));

await auditLogger.OnWebAuthnRegistrationAsync(httpContext, registration);
if (!registration.Success) return Results.BadRequest();
await store.AddCredentialAsync(user.Id, registration.Credential!,
    kind: CredentialKind.Passkey);            // which mode registered it: your column

// 2. Options, for anyone who asks: no user is known yet. The challenge goes under a random ceremony
//    id, bound to no user, and expires with the timeout.
PublicKeyCredentialRequestOptions requestOptions = generator.CreateDiscoverableAuthenticationOptions();
string ceremonyId = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
TimeSpan lifetime = TimeSpan.FromMilliseconds(requestOptions.Timeout);

await challenges.StoreAsync(ceremonyId, requestOptions.Challenge, lifetime);
httpContext.Response.Cookies.Append("passkey_ceremony", ceremonyId, new CookieOptions
{
    HttpOnly = true, Secure = true, SameSite = SameSiteMode.Strict, MaxAge = lifetime,
});
return Results.Ok(new AuthenticationOptionsResponse(requestOptions));   // parseRequestOptionsFromJSON(body.options)

// 3. Look up, with the assertion bound from the body as an AuthenticationRequest. Spend the challenge
//    first: read and delete it in one atomic step, before verifying.
httpContext.SetNoStoreCacheControl();
string? ceremonyIdFromCookie = httpContext.Request.Cookies["passkey_ceremony"];
string? challenge = ceremonyIdFromCookie == null ? null : await challenges.TakeAsync(ceremonyIdFromCookie);
if (challenge == null) return Results.Unauthorized();
if (request.Credential == null) return Results.BadRequest();

WebAuthnAuthenticationResponse response = request.Credential;
StoredCredentialRow? passkey = await store.FindByCredentialIdAsync(response.Id, CredentialKind.Passkey);
if (passkey == null) return Results.Unauthorized();   // across all users, passkeys only

// 4. Verify against the owner the lookup named, with their user handle derived as at registration,
//    and write back.
User owner = await users.GetAsync(passkey.UserId);
WebAuthnAuthenticationResult assertion = verifier.VerifyDiscoverableAuthentication(
    response,
    challenge,
    new WebAuthnStoredCredential(passkey.CredentialId, passkey.PublicKey, passkey.SignCount),
    owner.Id.ToByteArray());

await auditLogger.OnWebAuthnAuthenticationAsync(httpContext, assertion);   // Mode is Discoverable
if (!assertion.Success) return Results.Unauthorized();
await store.UpdateSignCountAsync(passkey.CredentialId, assertion.SignCount);   // unconditionally
await store.UpdateBackedUpAsync(passkey.CredentialId, assertion.BackedUp);

// 5. Issue the session to the credential's owner, never to anyone the request names.
IJwtTokenService jwtTokenService = httpContext.RequestServices.GetRequiredService<IJwtTokenService>();
IRefreshTokenService? refreshTokenService = httpContext.RequestServices.GetService<IRefreshTokenService>();
AuthResponse session;
if (refreshTokenService != null)
{
    SessionStartResult started = await refreshTokenService.StartSessionAsync(jwtTokenService, owner.Id.ToString(), "user", [], owner.Roles);
    session = started.AuthResponse;
}
else
{
    DateTime expiresAt = DateTime.UtcNow.AddHours(1);
    session = new AuthResponse(jwtTokenService.CreateToken(owner.Id.ToString(), "user", [], owner.Roles, expiresAt), expiresAt.ToString("o"));
}

if (httpContext.IsAccessTokenCookieEnabled())
{
    httpContext.TrySetAccessTokenCookie(session.Token);
}

httpContext.MarkAuthenticationSucceeded();   // after a verified assertion, never before
return Results.Ok(session);
```

**What you must do, and each one, done wrong, leaves login looking like it works:**

- **Look the credential up by its id across all users.** Credential ids are globally unique, so store them under a unique index. In this mode no user is known yet: the lookup is what names the user, so the user is the stored credential's owner, never anything the request claims.
- **Check the user handle.** Pass the owner's handle to `VerifyDiscoverableAuthentication`, derived from the owner the lookup named exactly as at registration (`owner.Id.ToByteArray()` above). Never skip it by calling the second-factor `VerifyAuthentication` in this flow: that one does not read the user handle.
- **Spend the challenge once, bound to no user.** No session or user exists when the options are issued. Store the challenge server-side under a random ceremony id (an `HttpOnly` cookie, as above, or an opaque value returned with the options), let it expire with the timeout, and delete it atomically when it is read, before verifying, whether the verify then passes or fails.
- **Write the sign counter back on every success**, and `BackedUp` too, the same as the second-factor flow. Synced passkeys usually report 0.
- **Rate-limit both unauthenticated endpoints.** The options endpoint writes a challenge for anyone who asks, so cap it per client and cap the number of live challenges. The verify endpoint is a login endpoint, so apply the same limits as password login: `ProgressiveDelayMiddleware` counts its 401s, or use your app's own limiter.
- **Record which mode registered each credential, and in this flow look up only passkey ones.** Platform authenticators (iCloud Keychain, Google Password Manager) create a discoverable credential even when asked for `discouraged`. In an app with both modes, a key enrolled as a second factor would otherwise sign someone in on its own. The library is stateless and cannot know which path made a stored credential, so this is your column and your filter.
- **Mark the login successful only on success.** Call `MarkAuthenticationSucceeded()` after a verified assertion, never before, so failed attempts keep counting toward the progressive delay.
- **The user handle is your stable, opaque user id, never the email.** The authenticator stores it and returns it on every assertion, and anyone holding the device can read it. Because it is a stable id you already hold, it needs no column of its own: derive the same bytes at registration and at sign-in. If your handles are random rather than derived, store the bytes against the user and pass those.

The page's side is the second factor's with two differences: `allowCredentials` is empty, so there are no ids to decode before `navigator.credentials.get()`, and the posted assertion must include `response.userHandle`, which `toJSON()` does. Conditional mediation (passkey autofill in the username field) uses these same options; only the page changes, by passing `mediation: "conditional"`.

#### Testing your endpoints

To test your registration and sign-in endpoints in both modes without a browser, reference [EasyReasy.Auth.Testing](../EasyReasy.Auth.Testing/README.md) from your test project. Its `WebAuthnTestAuthenticator` answers the options your endpoint returns with the body the browser would post, signed by a real key and accepted by this verifier. You can also set it to skip user verification, send another user's handle or wind its counter back, to show your endpoint refuses each one. Never reference it from production code.

**Key Features:**
- Both ceremonies verified in the order WebAuthn Level 3 §7.1 and §7.2 state their checks, with the checks common to both written once so neither path can be hardened without the other
- Options generated in the JSON shape the browser's `parseCreationOptionsFromJSON()` and `parseRequestOptionsFromJSON()` consume, with a 32-byte CSPRNG challenge
- System.Text.Json converters on the options and response types, so they nest in your own models: the WebAuthn JSON is written with fixed settings of its own, independent of `JsonSerializerSettings.CurrentOptions` and of your app's serializer options, and a credential that is present but malformed is a `JsonException` (400 from model binding)
- Stored transports handed back on each `allowCredentials` and `excludeCredentials` entry, bounded as registration bounded them, so the browser can go straight to the enrolled authenticator
- Result objects with a failure-reason enum naming the individual check that rejected a ceremony, for the audit record — never an exception for a declined ceremony
- The signature-counter rule including the both-zero exemption platform authenticators need, and a counter regression reported distinctly from an authenticator that keeps no counter
- Base64url owned on both sides of the JSON contract: lax about the spelling a browser sends, strict about the values your application stored and hands back
- Relying-party id, name and a non-empty origin **set** validated at construction, every error reported at once — including the subdomain rule, which rejects the `notexample.com` and `example.com.evil.net` that a naive `EndsWith` would accept
- On the second-factor methods, `userVerification` is a required parameter with no default, and an empty allow-list is rejected rather than silently meaning "any discoverable credential"; that meaning is reached only through `CreateDiscoverableAuthenticationOptions`
- Usernameless passkey sign-in as its own four `Discoverable` methods: a `required` resident key, user verification fixed at required with no parameter to weaken it, and the assertion's user handle required and compared in fixed time against the credential owner's, after the signature so an unsigned value never decides the reported reason
- `WebAuthnAuthenticationResult.Mode`, set by the verifier, so an audit record tells a passkey login attempt from a failed second factor
- CBOR decoded with `System.Formats.Cbor`, which ships in the ASP.NET Core shared framework — no new package dependency
- Audit hooks `OnWebAuthnRegistrationAsync` and `OnWebAuthnAuthenticationAsync` on `IAuthAuditLogger`, both defaulted
- Stateless: your application owns the credential store, the challenge, the session, and the response to a cloned-credential signal or a synced credential

### 14. WebSocket Connections (token in the query string)

A browser's `WebSocket` cannot send an `Authorization` header, so a token for a WebSocket connection has to travel in the URL. List the path prefixes where that is allowed, and the bearer handler will read the token from the `access_token` query-string parameter there, which is the convention SignalR and its clients use. (For a plain navigation such as a file opened in a new tab, the token can instead arrive in a cookie; see [section 15](#15-opening-files-in-a-new-tab-token-in-a-cookie).)

```csharp
builder.Services.AddEasyReasyAuth(jwtSecret, options =>
{
    options.QueryStringTokenPaths = ["/ws"];
});

app.UseEasyReasyAuth();
app.UseWebSockets();

app.Map("/ws/city", async (HttpContext context) =>
{
    using WebSocket socket = await context.WebSockets.AcceptWebSocketAsync();
    string? userId = context.GetUserId(); // claims arrive exactly as with a header token
    // ...
}).RequireAuthorization();
```

```js
const socket = new WebSocket(`wss://example.com/ws/city?access_token=${encodeURIComponent(accessToken)}`);
```

**The rules:**
- **Off by default.** With `QueryStringTokenPaths` empty, a token in the query string is ignored everywhere, as it was before 5.8.0.
- **Prefixes match by whole path segments, ignoring case** as routing does. `/ws` matches `/ws`, `/ws/city` and `/WS/city`, not `/wsx`. The prefix is compared against `HttpRequest.Path`, which excludes any `PathBase` — and, if you call `UseEasyReasyAuth()` inside an `app.Map("/prefix", ...)` branch, excludes that branch's prefix too. A prefix must start with `/` and must not end with one; `/ws/` or `/` would never match a WebSocket path, so either is rejected by `AddEasyReasyAuth` at startup.
- **Any request on a listed path, not only WebSocket upgrades.** The listed path is the opt-in. This also means the order of `UseWebSockets()` and `UseEasyReasyAuth()` does not matter.
- **The header wins.** The query string is read only when the request carries no `Authorization` header at all. A request with any `Authorization` header, Bearer or not, is authenticated from the header alone.
- **A repeated `access_token` is ignored**, since it is ambiguous which token the client meant.
- **Validation is unchanged.** A query-string token is checked against the same signature, lifetime, issuer and audience as a header token.
- **Your own `JwtBearerEvents` keep working, in `Configure` or `PostConfigure`.** The library wraps the events you assign in `Configure<JwtBearerOptions>` — whether you set the `On...` delegates or subclass and override the methods — and passes every event through to them, without modifying your instance. A `PostConfigure` of your own registered after `AddEasyReasyAuth` sees the wrapper as `options.Events`; set or chain its `On...` delegates there (read `options.Events.OnMessageReceived`, wrap it, assign it back) and they run after your `Configure` handlers, unless those already decided the outcome (set a result, or called `HandleResponse()` in `Challenge`). A result set in `Forbidden` counts too, although the bearer handler itself ignores it there, so one rule holds for every event. In `MessageReceived`, your handlers run first, and the query string is consulted only if they set no token and no result.
- **Losing the fallback fails at startup.** A later `PostConfigure` that assigns new `Events` or wraps the wrapper in events of its own, or `JwtBearerOptions.EventsType` set anywhere (the handler then ignores `Events`), would drop the fallback, so the app stops at startup with an `OptionsValidationException` naming the option that needs it. Add handlers to the existing events instead, or assign `Events` in `Configure`. With this option set, the bearer options are therefore built when the app starts, so your `Configure<JwtBearerOptions>` runs then rather than on the first request.

**What stays with your application:**
- **Redact `access_token` from your own logs.** The library records no URL — bearer validation calls no `IAuthAuditLogger` hook — but your reverse proxy's access log, `Microsoft.AspNetCore.HttpLogging` with `HttpLoggingFields.RequestQuery`, and request-logging middleware all may. A token in a URL can also end up in browser history, so keep these tokens short-lived.
- **Close a connection whose token has expired.** The token is validated once, at the handshake; a WebSocket connection outlives it. If a session must end when its access token expires or is revoked, read the `exp` claim when the connection opens and close the socket yourself.

### 15. Opening Files in a New Tab (token in a cookie)

A new tab is a plain navigation, so it cannot send an `Authorization` header. The usual workaround, a short-lived public download link, lets anyone who gets hold of the URL open the file. List the path prefixes where the token may instead arrive in a cookie, and opening a file there needs the user's own browser session; a copied URL is useless to anyone else:

```csharp
builder.Services.AddEasyReasyAuth(jwtSecret, options =>
{
    options.CookieTokenPaths = ["/files"];
});

app.UseEasyReasyAuth();
app.AddAuthEndpoints(allowRefresh: true); // login, refresh and logout now also set and clear the cookie

app.MapGet("/files/{id}", async (string id, HttpContext context) =>
{
    context.Response.Headers.CacheControl = "private";
    // ... stream the file for context.GetUserId()
}).RequireAuthorization();
```

```js
// Same-site, top-level navigation: the browser sends the cookie.
window.open(`/files/${fileId}`, "_blank");
```

**The cookie:**
- **Named `__Secure-access_token`**, fixed like the `access_token` query parameter.
- **Fixed attributes:** `HttpOnly`, `Secure` (browsers accept it on `http://localhost`), `SameSite=Strict`, no `Domain` (host-only), one cookie per listed prefix with `Path` set to `PathBase` plus the prefix (so behind a proxy that strips a path prefix, restore it as `PathBase`, for example with `UsePathBase`, or the cookie's `Path` will not match the URL the browser sees and the cookie is never sent), and `Max-Age` set to the token's own `exp` minus now on the registered `TimeProvider`. `Max-Age` rather than `Expires`, so a client clock that is off cannot move the expiry.
- **Written as a raw `Set-Cookie` header**, so a cookie policy middleware cannot drop it for consent or strip `Secure`.

**The rules:**
- **Off by default.** With `CookieTokenPaths` empty, no cookie is read or written anywhere.
- **Prefixes match as in section 14:** by whole path segments, ignoring case, against `HttpRequest.Path`. A prefix must start with `/` and must not end with one. **A prefix inside another listed one, or the same prefix listed twice in any case, is rejected at startup**, since the browser would send two cookies of the same name there and a repeated cookie is ignored, so it could never authenticate.
- **Only `GET` and `HEAD`, and never a protocol upgrade.** On any other method the cookie is ignored, and so it is on a WebSocket handshake (or any request with an `Upgrade` header), which is a `GET` but opens a two-way channel. A WebSocket on a cookie path authenticates with a header or the query string (section 14) as before; a header token still works on every method.
- **Precedence: `Authorization` header, then the query string, then the cookie.** The cookie is read only when the request carries no `Authorization` header at all and the query-string fallback supplied no token. An explicit token on the request beats the ambient one.
- **A repeated cookie is ignored.** The reader counts the name in the raw `Cookie` header(s), since `Request.Cookies` keeps only one of several.
- **Validation is unchanged,** and your own `JwtBearerEvents` keep working exactly as in section 14, set in `Configure` or `PostConfigure`. Both fallbacks share one events wrapper, so losing it fails at startup for either, as described in section 14.

**The built-in endpoints, when `CookieTokenPaths` is non-empty:**
- **Login** (`/api/auth/login`) and each provider package's sign-in endpoint (such as `/api/auth/google` from EasyReasy.Auth.Google) set the cookie on success, the provider packages through `ExternalSignInEndpoint.HandleAsync`.
- **Refresh** sets it on success and clears it on failure.
- **The refresh-token cookie routes** (section 8) set and clear it the same way, beside the refresh-token cookie.
- **Logout** clears it on every 204, so the response still does not reveal whether the token was known.
- **The API-key endpoint never sets it**: it serves programs, not browsers.
- **The JSON responses are unchanged**, so your app's API calls keep sending the header.
- **A token too large for the cookie does not fail the sign-in.** When the cookie's name and value together would exceed 4096 bytes, login, provider sign-ins and refresh still answer 200 with the token, expire the cookie instead of writing it, and log an error naming the size and the limit under the category `EasyReasy.Auth.AccessTokenCookie`. By then the session is already committed, so a 500 would keep its tokens from the client. That browser cannot open cookie-path tabs until a token fits, so watch for that error. A token without `exp` is a bug in the issuer and still fails the request.

**Endpoints of your own** get none of this automatically. Call `HttpContext.SetAccessTokenCookie(accessToken)` wherever you hand a browser an access token, and `HttpContext.ClearAccessTokenCookie()` wherever you end or refuse a session: every failed or refused refresh (an idle-timeout refusal included) and your own logout. Where the session is already committed when you write the cookie, as after a refresh, call `HttpContext.TrySetAccessTokenCookie(accessToken)` instead: it behaves as the built-in endpoints do for an oversized token and returns `false`. All three throw `InvalidOperationException` when `CookieTokenPaths` is empty rather than silently doing nothing, so code that runs either way asks `HttpContext.IsAccessTokenCookieEnabled()` first:

```csharp
if (context.IsAccessTokenCookieEnabled())
{
    context.SetAccessTokenCookie(authResponse.Token);
}
```

`SetAccessTokenCookie` reads `exp` from the token without validating it, rather than trusting `AuthResponse.ExpiresAt`, whose format the library does not control. It throws `ArgumentException` for a token without `exp`, and `InvalidOperationException`, naming the size and the limit, when the cookie's name and value together would exceed 4096 bytes: browsers drop an oversized cookie silently, so a token carrying many claims would otherwise sign in fine and then fail to open any tab, with no error anywhere.

**Lifetime and revocation:**
- **The cookie lives exactly as long as the access token it carries**, and every successful refresh replaces it. Between the token's expiry and the app's next refresh, a newly opened tab gets 401.
- **Logout clears this browser's cookie.** As with a header token, the access token itself stays valid until `exp`, so a value already copied out of the browser keeps working until then. `ConcurrentSessionPolicy.SingleSession`, `InvalidateAllSessionsAsync` and theft detection revoke other browsers' refresh families, but the server cannot clear those browsers' cookies; each lasts no longer than its access token, the same bound header tokens have, and the failed refresh that follows clears it at the built-in endpoint. There is no access-token revocation list (see section 9).
- **The cookie belongs to the browser, not to a tab.** An app that keeps a separate session per tab (tokens in `sessionStorage`) shares one cookie across them: after signing in as another user in tab B, files opened from tab A are served as tab B's user until tab A refreshes, and a failed refresh or a logout in one tab clears the cookie the others rely on.

**Why it is safe, and where the edges are:**
- **`SameSite=Strict`** keeps a cross-site page from making the browser send the cookie: links, forms, images and fetches started from another site all arrive without it. A link to a file followed from another site (an email, a chat) therefore gets a 401. That is the intended trade.
- **"Same-site" still includes sibling subdomains** of the same registrable domain. Honouring the cookie only on `GET` and `HEAD`, and never on a WebSocket handshake (which has no CORS check), bounds what such a request can do to a read.
- **Cookie tossing:** a sibling subdomain can plant its own cookie with the same name and path. When both arrive, the duplicate rule ignores the request. A tossed cookie alone, in a browser that has none, authenticates a read as the attacker's own account. That exposes none of the user's data, unless the app renders that account's uploads inline: then the attacker's own HTML or SVG runs in the app's origin (see below). A `__Host-` prefix would block tossing but requires `Path=/`, which would send the token on every request to the host.

**What stays with your application:**
- **Keep every `GET` endpoint on a cookie path free of side effects.** A same-site page can make the browser send the cookie on a `GET`.
- **Refresh before opening a tab when the token is near expiry.** The library cannot do this from the server.
- **Mark responses from cookie paths `Cache-Control: private`.** They are per-user, and a shared cache must not serve one user's file to another.
- **Serve uploaded files as attachments, or under a sandboxing `Content-Security-Policy`.** Uploaded HTML or SVG rendered inline on a cookie path runs as script in your origin, and a tossed cookie can choose whose upload is rendered. `Content-Disposition: attachment`, or `Content-Security-Policy: sandbox` with `X-Content-Type-Options: nosniff`, keeps it inert.
- **Keep the token out of your own logs.** Every request on a cookie path carries it in `Cookie`, and login and refresh responses carry it in `Set-Cookie`. ASP.NET Core's built-in HTTP logging redacts both headers by default, but a header-logging middleware of your own, a reverse proxy configured to log headers, or OpenTelemetry header capture may not.

### 16. Controlling the Clock (`TimeProvider`)

The services the library registers read one clock when they issue, refresh and validate tokens: the `TimeProvider` registered in DI, which defaults to `TimeProvider.System`. Register a fake one in a test and you can mint an expired or not-yet-valid token, then watch the server reject it:

```csharp
// Microsoft.Extensions.TimeProvider.Testing
FakeTimeProvider clock = new FakeTimeProvider(new DateTimeOffset(2030, 1, 1, 9, 0, 0, TimeSpan.Zero));

builder.Services.AddEasyReasyAuth(jwtSecret);
builder.Services.AddSingleton<TimeProvider>(clock);  // before or after AddEasyReasyAuth

// ...
IJwtTokenService tokens = app.Services.GetRequiredService<IJwtTokenService>();
string token = tokens.CreateToken("user-1", "user", [], [], clock.GetUtcNow().UtcDateTime.AddHours(1));
// accepted now
clock.Advance(TimeSpan.FromHours(2));
// rejected: expired on the same clock that issued it
```

**What follows the registered clock:**
- **`JwtTokenService`** stamps each token's `nbf` and `iat` from it. Constructed directly, `new JwtTokenService(secret, issuer, audience, timeProvider)` takes it; the existing constructor reads the system clock. `RefreshAsync` mints with whichever `IJwtTokenService` you pass it, so a hand-built one on the system clock would stamp `nbf` from real time and `exp` from the fake clock.
- **`RefreshTokenService`** stamps a refresh token's `CreatedAt` and `ExpiresAt`, decides whether a presented one has expired, and sets the expiry of the access token it mints on refresh. `AddRefreshTokenService` passes the registered clock. Constructed directly, the constructor that takes every parameter explicitly accepts it.
- **Bearer validation** checks `nbf` and `exp`, with `ClockSkew`, against it. JwtBearer copies the registered clock onto its options but still checks lifetime against the wall clock, so the library installs a `TokenValidationParameters.LifetimeValidator` that reads the registered clock. It keeps IdentityModel's rules, exception types, exception properties and messages (IDX codes included), so a rejected token is challenged with the same error as before. A test runs a grid of boundary cases through both and requires identical results.

**What stays with your application:**
- **Compute `expiresAt` from the same clock in code that runs under a fake one.** The examples above use `DateTime.UtcNow`, which is right on the system clock. `CreateToken` takes the expiry you pass, and computed from `DateTime.UtcNow` under a fake clock, it lands at a different instant from the `nbf` the library stamps, and a fake clock far enough ahead makes `CreateToken` throw because the token would expire before it is valid. Inject `TimeProvider` where you mint tokens and use `timeProvider.GetUtcNow()`.
- **Register the clock in DI, not on `JwtBearerOptions.TimeProvider`.** Issuing and refreshing read DI, so a clock set only on the bearer options would split them from validation.
- **Validating another issuer's tokens on the same clock.** `TimeProviderLifetimeValidator.Create(timeProvider)` returns that validator, so a `TokenValidationParameters` you build yourself, for example to check an identity provider's ID token, can apply the same rule: `LifetimeValidator = TimeProviderLifetimeValidator.Create(timeProvider)`. EasyReasy.Auth.OpenIdConnect uses it for every provider's ID tokens, EasyReasy.Auth.Microsoft's included.
- **A lifetime validator of your own opts out.** The library sets its validator in a plain `Configure`, so if you assign `TokenValidationParameters.LifetimeValidator`, or replace `TokenValidationParameters`, in your own `Configure<JwtBearerOptions>` registered after `AddEasyReasyAuth`, yours wins, and lifetime is then checked however yours checks it. One registered before it is overwritten, since the library assigns `TokenValidationParameters` whole.
- **`ProgressiveDelayMiddleware` keeps the system clock.** It measures failed-attempt delays, not token lifetime.

### 17. OAuth 2.1 Authorization Server (MCP clients and other systems)

Your application can be an OAuth 2.1 authorization server, so an MCP client (Claude Desktop, a claude.ai connector, Claude Code, any client that follows the MCP authorization spec) or another system can connect to it once a person approves. The server follows the [MCP authorization spec, revision 2026-07-28](https://modelcontextprotocol.io/specification/2026-07-28/basic/authorization), and covers what it asks of an authorization server:

- **Authorization code with PKCE**, S256 only, required of every client. No implicit or password grant.
- **Refresh tokens** rotated on every use, with reuse detection by the rule in [section 8](#when-reuse-is-detected): a client that lost a reply can present its token again, and one presented after its replacement was used invalidates its whole family, a rotation under way included. A code presented twice invalidates whatever its first redemption issued.
- **Token revocation** (RFC 7009), and revocation of a whole grant by your own id for it.
- **Discovery**: authorization server metadata (RFC 8414), protected resource metadata (RFC 9728), a 401 that points a client at the latter, and `OAuthResults.InsufficientScope` for the 403 that asks a client for more scopes.
- **Client registration**: client ID metadata documents, the spec's preferred registration, cached as their HTTP cache headers say; and dynamic client registration (RFC 7591), which the spec deprecates and this server leaves off unless you turn it on. Registering grants nothing; it records a client.

**Your application owns sign-in and consent.** The authorization endpoint sends the browser to your consent page. The page signs the person in with your own sign-in (second factor included), shows what is connecting, and approves through an endpoint that calls your `IOAuthGrantHandler`. The handler decides whether this person may approve this connection, records the grant, and returns who the tokens are for and what they carry. The tokens are this library's own signed JWTs: the claims your handler returned, plus `client_id` and `family_id`.

**A connection reaches only the endpoints you open to it.** A client's access token is signed with a separate key derived from your secret and validated by a bearer scheme of its own, which runs only at endpoints that carry `[AllowOAuthClients]` (or `.AllowOAuthClients()` on a minimal API endpoint or route group), and where code of your own names it (see [Calling with a client's token](#calling-with-a-clients-token)). Your app's own bearer cannot validate one, however it is configured, so every other endpoint answers it 401 `invalid_token`, and an endpoint you forget to think about stays closed to connections. On an endpoint you do open, the token is a full token of its subject: it passes `RequireAuthorization()` and every policy its claims satisfy, as a browser session's token with the same claims would. So give the grant only the claims the connection should act with, and open only the endpoints a connection should reach, never account settings, managing connections, or anything a person should do themselves.

#### Setup

```csharp
builder.Services.AddEasyReasyAuth(jwtSecret, options =>
{
    options.Issuer = "my-issuer";
    options.Audience = "my-api";
});

builder.Services.AddEasyReasyOAuthServer<MyOAuthStore, MyGrantHandler>(new OAuthServerOptions
{
    IssuerUrl = "https://app.example",          // the origin; no path
    Resource = "https://app.example/mcp",       // what clients connect to
    ConsentPageUrl = "/connect/approve",        // your page; gets ?request=<id>
});

WebApplication app = builder.Build();
app.UseEasyReasyAuth();
OAuthServerEndpoints oauth = app.AddOAuthServerEndpoints();
oauth.Registration?.RequireRateLimiting("oauth-anonymous");   // your own policy, on one endpoint
oauth.Authorization.RequireRateLimiting("oauth-anonymous");

app.MapGroup("/mcp").RequireAuthorization().AllowOAuthClients();   // what connections may call
```

`AddEasyReasyOAuthServer` validates the options and throws one `ArgumentException` listing every problem. `options.FindProblems()` runs the same check and returns the problems as a list, empty when the options are valid, so you can check options (in a health check or a test) without registering a server. `AddOAuthServerEndpoints` throws at startup if the server or `AddEasyReasyAuth` is not registered. It returns `OAuthServerEndpoints`, one builder per endpoint (`Registration` is null when registration is off), so you can add a rate limiting policy, a filter or a marker your middleware reads to one endpoint without matching its path. The store and handler are registered as scoped. `OAuthServerOptions` is a record, so a variant (another environment, a test) is `options with { ... }`.

| Option | Default | Description |
|---|---|---|
| `IssuerUrl` | required | The origin the app is served at: an absolute https URL (http only on a local host such as `localhost`) with no path, query or fragment. The `issuer` in the metadata, the base of every endpoint URL it lists, and the `iss` on every authorization response (RFC 9207). Configured, never read from the request. |
| `Resource` | required | The protected resource: the URL clients connect to (such as the MCP endpoint), or the origin. Same origin as `IssuerUrl`. Its metadata is served at `/.well-known/oauth-protected-resource` plus its path. A client's `resource` must name it or a path under it, or the request is refused with `invalid_target`. |
| `ConsentPageUrl` | required | Your consent page, an absolute https URL or a path starting with `/`. |
| `ScopesSupported` | empty | Listed in both metadata documents and the 401's `scope`. Not enforced: requested scopes go to your handler, and your endpoints answer a token that lacks one with `OAuthResults.InsufficientScope` ([the 403](#calling-with-a-clients-token)). |
| `AccessTokenLifetime` | 10 minutes | An access token cannot be revoked, so this is how long a revoked grant's last token keeps working. |
| `RefreshTokenLifetime` | 30 days | Each refresh issues a new one with a full lifetime, so a connection lapses after this long unused. |
| `AuthorizationCodeLifetime` | 1 minute | |
| `AuthorizationRequestLifetime` | 10 minutes | Time for the person to sign in and decide. |
| `SweepInterval` | 1 hour | How often the server's sweep deletes expired rows through `IOAuthServerStore.DeleteExpiredAsync`; at most 49 days. The first sweep runs one interval after start. |
| `UnusedClientLifetime` | `RefreshTokenLifetime` | How long after it registered a client may be deleted. The sweep deletes a client registered longer ago than this once nothing of it is live (no authorization under way, code or refresh token), so it is counted from registration, not from last use. A deleted client must register again to reconnect. |
| `AllowDynamicClientRegistration` | false | Dynamic client registration (RFC 7591), which the MCP spec deprecates in favour of client ID metadata documents. Turn it on for a client that can only register (see [Clients](#clients)). While false, `/oauth/register` is not mapped and the metadata lists no `registration_endpoint`. |
| `AllowClientIdMetadataDocuments` | true | When false, an https client id is unknown and the metadata says `client_id_metadata_document_supported: false`. |

#### Endpoints

| Endpoint | Caller | What it does |
|---|---|---|
| `GET /.well-known/oauth-authorization-server` | anonymous | RFC 8414 metadata: endpoints, `response_types_supported: ["code"]`, `code_challenge_methods_supported: ["S256"]`, the grant types, the client authentication methods (`none`, `client_secret_basic`, `client_secret_post`). |
| `GET /.well-known/oauth-protected-resource{resource path}` | anonymous | RFC 9728 metadata: `resource`, `authorization_servers`, `bearer_methods_supported: ["header"]`. |
| `POST /oauth/register` | anonymous | Only with `AllowDynamicClientRegistration`. RFC 7591. 201 with `client_id` (and `client_secret` for a confidential client), or 400 `invalid_redirect_uri` / `invalid_client_metadata`. |
| `GET /oauth/authorize` | the browser | Validates the request and redirects to your consent page with `?request=<id>`. |
| `GET /oauth/authorize/requests/{request}` | a person signed in to your app | `OAuthAuthorizationRequestDetails`: the client, the redirect URI, the requested scopes and resource, and `expiresAt`, when the request can no longer be decided. 404 for an unknown, expired or completed request. |
| `POST /oauth/authorize/requests/{request}/approve` | a person signed in to your app | Body: your own JSON (at most 16 KiB), handed to your handler. 200 with `OAuthConsentRedirect` (`{ "redirectUri": "..." }`) on approval, 400 for a body that is not JSON or is too large, 403 when your handler refuses, 404 for an unknown, expired or completed request. |
| `POST /oauth/authorize/requests/{request}/deny` | a person signed in to your app | 200 with the client's redirect carrying `error=access_denied`, or 404. |
| `POST /oauth/token` | the client | `authorization_code` and `refresh_token`, each with an optional `resource` (RFC 8707) that must be this server's, and for a code the authorization request's. JSON `access_token`, `token_type: "Bearer"`, `expires_in`, `refresh_token`. |
| `POST /oauth/revoke` | the client | RFC 7009. 200 for any token, known or not; 401 `invalid_client` for a client that does not authenticate; 400 `invalid_request` for a body that is not a form or names no `token`. |

Every response is `Cache-Control: no-store`. The paths are constants on `OAuthServerPaths`. The three request endpoints take your app's own access token, with auth type `user` (`EasyReasyAuthTypes.User`) and no `client_id` claim: a client's token is rejected by the bearer (401), since these endpoints are never open to connections, and refused by their policy as well (403); an API key's is refused with 403. So no connection can approve a connection. The others are anonymous.

**The 401.** Registering the server sets the JWT bearer's challenge, so every 401 your app answers carries `WWW-Authenticate: Bearer resource_metadata="https://app.example/.well-known/oauth-protected-resource/mcp"` (plus `scope="..."` when `ScopesSupported` is set, and the bearer's `error` when a token was rejected). That is how an MCP client finds the server. A later `Configure<JwtBearerOptions>` of your own can change it.

#### The consent page

```javascript
// The page at ConsentPageUrl, after your own sign-in.
const requestId = new URLSearchParams(location.search).get("request");
const auth = { headers: { Authorization: `Bearer ${accessToken}` } };

const details = await (await fetch(`/oauth/authorize/requests/${requestId}`, auth)).json();
// Show: details.client.clientName (the client's own claim), details.client.metadataDocumentHost when set
// (in punycode, as fetched), the host of details.redirectUri, and your own choices (which organization, what a system may do).

approveButton.disabled = true;                        // one approval per click: a second would answer 404
const approved = await fetch(`/oauth/authorize/requests/${requestId}/approve`, {
  method: "POST",
  headers: { ...auth.headers, "Content-Type": "application/json" },
  body: JSON.stringify({ organizationId: 7 }),        // yours; the library does not read it
});
if (approved.ok) {
  location.assign((await approved.json()).redirectUri); // back to the client with the code
} else if (approved.status === 403) {
  // Your handler refused (show (await approved.json()).detail); the request is still pending.
  approveButton.disabled = false;
} else if (approved.status === 404) {
  // The request expired (after AuthorizationRequestLifetime) or was already decided, by this page in another tab or
  // by a second submit the button did not stop: ask the person to start again from the client.
} else {
  // 400: your approval body was not JSON or was over 16 KiB.
}
```

**What to show.** Only `client.clientId`, and for a metadata document client `client.metadataDocumentHost`, are facts. The host is given in punycode (`xn--pple-43d.com`), so a client id URL written with a look-alike host in another script cannot pass for `apple.com` on your page. `clientName` and `clientUri` are whatever the client registered: show them beside the approving person, never as who the client is. The MCP spec asks the page to show the redirect URI's host clearly.

#### The grant handler

```csharp
public class MyGrantHandler : IOAuthGrantHandler
{
    private readonly IConnectionRepository _connections;

    public MyGrantHandler(IConnectionRepository connections) { _connections = connections; }

    public async Task<OAuthApprovalDecision> ApproveAsync(OAuthApprovalContext context, CancellationToken cancellationToken)
    {
        string personId = context.HttpContext.GetUserId()!;
        ApprovalBody? body = context.ApprovalBody?.Deserialize<ApprovalBody>();   // validate: it is untrusted input
        if (body == null || !await _connections.MayApproveAsync(personId, body.OrganizationId, cancellationToken))
        {
            return OAuthApprovalDecision.Refuse("You can't connect agents to this organization.");
        }

        // Keyed by the request, so a repeated approval returns the connection the first one created, but only to the
        // person who created it.
        Connection connection = await _connections.GetOrCreateAsync(
            context.RequestId, personId, body.OrganizationId, context.Client.ClientId, context.Client.ClientName, cancellationToken);
        if (connection.ApprovedBy != personId)
        {
            return OAuthApprovalDecision.Refuse("Someone else is approving this connection.");
        }

        return OAuthApprovalDecision.Approve(new OAuthGrant
        {
            GrantId = connection.Id.ToString(),            // revoke the connection by this id
            Subject = personId,                            // or a principal of its own for a system
            AuthType = "user",
            Claims = [new Claim("organization_id", body.OrganizationId.ToString()), new Claim("connection_id", connection.Id.ToString())],
            Roles = [],
        });
    }

    public async Task<RefreshClaimsDecision> RefreshAsync(OAuthRefreshContext context, CancellationToken cancellationToken)
    {
        Connection? connection = await _connections.FindAsync(context.GrantId, cancellationToken);
        if (connection == null || connection.IsRevoked || !await _connections.IsStillAllowedAsync(connection, cancellationToken))
        {
            return RefreshClaimsDecision.Deny();
        }

        return RefreshClaimsDecision.Allow(context.StoredClaims, context.StoredRoles);
    }
}
```

- **`ApproveAsync`** runs on the approve request, with the signed-in person as `HttpContext.User`. It returns `Approve(grant)` or `Refuse(detail)`. A refusal answers 403 and leaves the request pending, so the person can choose differently or deny. After an approval the request is completed once and the code issued. Two approvals of one request (a double submit) both reach the handler and only one gets a code; if completing the request fails after the handler recorded the grant (a store failure), the request stays pending and the person can approve again.
- **`OAuthApprovalContext.RequestId`** is the pending request's id, the same for every approval of it. Record the grant under it, and when one is already recorded for it, return that grant if the same person recorded it and refuse otherwise. A repeated approval, after a double submit or a failure, then names the one grant that gets tokens rather than recording a second that never does.
- **`OAuthGrant.Subject` is yours to choose.** An agent acting for a person carries the person's id. A system that should outlive whoever approved it carries a principal of its own.
- **`OAuthGrant.GrantId`** is your id for the grant (a connection id). It is stored on the code and on every refresh token issued under it, given to `RefreshAsync`, and is what `IOAuthGrantService.RevokeGrantAsync` takes.
- **`RefreshAsync`** runs on every refresh, before anything is written, as `IRefreshClaimsResolver` does for a first-party session. Re-derive the claims from the grant as it stands, or deny (the person lost access, the connection was revoked, the organization turned connections off). A denial or a throw leaves the token usable. It is separate from `IRefreshClaimsResolver`, so a resolver written for browser sessions never runs on a connection.
- **`client_id` and `family_id` are the server's.** Either claim in what your handler returns is dropped, and the server's value is used.

#### The store

Implement `IOAuthServerStore` over your database. It holds four kinds of row: `OAuthClient`, `OAuthAuthorizationRequest`, `OAuthAuthorizationCode` and `OAuthRefreshToken`. Request ids, codes, refresh tokens and client secrets reach it only as SHA-256 hashes.

- **`CompleteAuthorizationRequestAsync` and `RedeemAuthorizationCodeAsync` must be atomic**, true for the first caller only: `UPDATE ... WHERE completed_at IS NULL` and a check that one row changed.
- **Refresh tokens follow the same contract as first-party ones** ([section 8](#important-what-the-store-must-do)): store and return `OAuthRefreshToken.ReplacesTokenHash`, and `ConsumeSupersededRefreshTokensAsync` is `ConsumeSupersededAsync` with the same null-safe SQL. A store that keeps both kinds of token through one piece of code converts with `OAuthRefreshToken.FromStoredRefreshToken(token, clientId, grantId)` and `ToStoredRefreshToken()`. Check it with `StoreContract.CheckOAuthServerStoreAsync(store, clientId, grantId, subject)` from EasyReasy.Auth.Testing.
- **Every write is committed when its call returns.** The server orders separate calls: it marks a code invalidated (`InvalidateAuthorizationCodeAsync`, `InvalidateGrantAuthorizationCodesAsync`) before it invalidates refresh tokens, and reads the code, or the refresh token presented, again after storing the new refresh token. That order is what keeps a redemption or refresh racing a revocation, a second presentation of its code, or reuse of its token, from leaving a token alive. Don't batch one call's write into a later call's transaction.
- **`InvalidateGrantAuthorizationCodesAsync` marks every code of the grant, redeemed or not**; `InvalidateGrantRefreshTokensAsync` and `InvalidateRefreshTokenFamilyAsync` invalidate every refresh token of the grant or family, consumed ones included. `IOAuthGrantService.RevokeGrantAsync` calls them in that order.
- **Client refresh tokens are kept apart from `IRefreshTokenStore`.** A first-party session policy never reaches a connection: under `ConcurrentSessionPolicy.SingleSession`, a person's new browser login does not end their agent's connection, and approving a connection does not end their browser session. A client's refresh token is never redeemable at `/api/auth/refresh`, and `InvalidateAllSessionsAsync` does not end connections; revoke those by grant.
- **`DeleteExpiredAsync(now, clientsRegisteredBefore)` deletes what can never be accepted again**, in one operation. First it deletes every request, code and refresh token whose `ExpiresAt` is at or before `now`, whatever its state. Then it deletes every client registered before `clientsRegisteredBefore` that no remaining request, code or refresh token names. The server runs it every `SweepInterval` in a hosted service of its own, with `now` from its clock and `clientsRegisteredBefore` set to `now` minus `UnusedClientLifetime`. So a client that registered a moment ago is kept until its first authorization, and one in use is kept while any of its rows is unexpired. Once its last refresh token expires, a client registered longer ago than `UnusedClientLifetime` goes in that same sweep: `/authorize` then answers that the `client_id` is not a registered client, and the MCP client must register again to reconnect. Every app instance runs its own sweep, so calls can overlap and must be safe beside one another, as plain `DELETE` statements are. A sweep that lands between `/authorize` reading a client and storing the request can leave a request naming a deleted client; a foreign key refuses that insert and the person starts again. In SQL it is one statement: a `DELETE ... WHERE expires_at <= @now` per table, then the clients' `NOT EXISTS` over what is left. A row at or past its `ExpiresAt` is refused anyway, so deleting it changes one answer only: a consumed refresh token replayed after it expired is refused as unknown rather than as reuse, so its family is not invalidated. It could not be redeemed either way.

`InMemoryOAuthServerStore` in EasyReasy.Auth.Testing implements it for tests.

#### Ending a connection

```csharp
await oauthGrantService.RevokeGrantAsync(connection.Id.ToString());   // IOAuthGrantService, scoped
```

Every refresh token under the grant stops working at once, and every code of it is refused, a redemption or refresh already under way included. An access token already issued stays valid until it expires (`AccessTokenLifetime`): it is a signed token checked without a lookup. A client revokes its own refresh token at `/oauth/revoke`, which invalidates that token's family.

#### Calling with a client's token

A client's access token has `Resource` as its audience (`aud`), as RFC 8707 and the MCP spec ask, carries your issuer when you set one, and is signed with a separate key derived from your JWT secret by HKDF, never with the secret itself. `AddEasyReasyAuth` registers a JWT bearer scheme of its own for these, which checks that signature, `Resource` as the audience, and your issuer when you set one; without the server it has no resource and refuses every token. An opened endpoint authenticates with exactly two schemes, your app's JWT bearer and this one, so your tokens keep working there and a connection's works too. Another sign-in scheme of yours (a cookie scheme, say) is not run there unless the endpoint's own authorization names it, as `[Authorize(AuthenticationSchemes = "...")]` does; the schemes combine. Nowhere else does that scheme run unless code of yours names it (below), and your bearer cannot validate a connection's token whatever its audience or other settings, so this holds however your pipeline is wired and whether or not you call `UseEasyReasyAuth`.

```csharp
app.MapGet("/api/projects", ListProjects).RequireAuthorization().AllowOAuthClients();

[AllowOAuthClients]                              // a controller, or one action
public class ProjectsController : ControllerBase { ... }
```

Everywhere else the token is invalid: a protected endpoint answers 401 with `WWW-Authenticate: Bearer error="invalid_token"`, and an anonymous one runs as for an anonymous caller. `[AllowOAuthClients]` is authorization data, as `[Authorize]` is, naming only the schemes: the endpoint's own authorization still applies, so a connection that lacks a role an opened endpoint requires gets 403, and on an endpoint with no authorization of its own it requires a signed-in caller, as a bare `[Authorize]` does. The consent endpoints are never open to connections. `HttpContext.GetOAuthClientId()` (or `GetClaimValue(EasyReasyClaim.ClientId)`) returns its `client_id`, and null for a first-party token, so an endpoint can tell a connection from a browser session. `GetRefreshFamilyId()` returns the connection's family id, which names a family in `IOAuthServerStore`, not in `IRefreshTokenStore`: `RetireFamilyAsync` with it does nothing.

The connection's scheme is named `OAuthConnectionDefaults.AuthenticationScheme`, as `JwtBearerDefaults.AuthenticationScheme` names your bearer's. Name it to authenticate a connection's token from code of your own that is not an opened endpoint, such as a handler that runs before routing: `await httpContext.AuthenticateAsync(OAuthConnectionDefaults.AuthenticationScheme)`.

To route a request between a scheme of your own (an API key, say) and the connection's, ask `IOAuthConnectionTokenCheck`, which `AddEasyReasyAuth` registers, rather than reading the token unvalidated. `IsConnectionToken(bearerToken)` answers true when the token's signature holds under the key connection tokens are signed with, and false for your own tokens and anything that is not a JWT:

```csharp
builder.Services.AddAuthentication().AddPolicyScheme("ApiKeyOrConnection", null, options =>
{
    options.ForwardDefaultSelector = httpContext =>
    {
        string? bearerToken = ReadBearerToken(httpContext);   // your own: the header, without "Bearer "
        IOAuthConnectionTokenCheck check = httpContext.RequestServices.GetRequiredService<IOAuthConnectionTokenCheck>();
        return check.IsConnectionToken(bearerToken) ? OAuthConnectionDefaults.AuthenticationScheme : "ApiKey";
    };
});

app.MapGet("/api/files", ListFiles)
    .RequireAuthorization(policy => policy.AddAuthenticationSchemes("ApiKeyOrConnection").RequireAuthenticatedUser());
```

Naming the policy scheme on an endpoint opens it to connections, as `AllowOAuthClients` does, so name it only on endpoints meant for them, and never make it a default scheme: wherever it runs, a connection's token is accepted. The check reads the signature only, not the lifetime, issuer or audience: an expired connection token still routes to the connection scheme, which refuses it with its reason. It picks a scheme; the scheme it picks authenticates.

**The 403 for a missing scope.** The server puts no granted scope on a token: your handler decides what an approval grants and puts it in the claims, and your endpoints decide what each operation needs. When a connection's token lacks a scope, answer with `OAuthResults.InsufficientScope`, naming every scope the operation needs, not only the missing ones:

```csharp
app.MapPost("/mcp/files", (HttpContext httpContext) =>
{
    if (httpContext.GetOAuthClientId() != null && !HasScope(httpContext, "files:write"))   // HasScope reads your own claim
    {
        return OAuthResults.InsufficientScope("files:read", "files:write");
    }

    ...
}).RequireAuthorization().AllowOAuthClients();
```

It answers 403 with `WWW-Authenticate: Bearer error="insufficient_scope", scope="files:read files:write", resource_metadata="https://app.example/.well-known/oauth-protected-resource/mcp"`, naming the same metadata as the 401, so the client can ask the person to approve the scopes and retry. Return it from a minimal API endpoint, an endpoint filter or an MVC action, or call `ExecuteAsync(httpContext)` on it from middleware. It throws `ArgumentException` for no scopes or for a value that is not a scope token (printable ASCII without spaces, quotes or backslashes), and `InvalidOperationException` when it runs in an app without `AddEasyReasyOAuthServer`.

#### Clients

**Which registration to offer.** The MCP spec prefers client ID metadata documents and deprecates dynamic client registration, so the server takes metadata documents by default and leaves registration off. A client that registers by metadata document needs nothing more: this server's metadata says `client_id_metadata_document_supported: true` and lists `none` in `token_endpoint_auth_methods_supported`, which is what such a client looks for, and a native client's http loopback redirect URI matches on any port, as its listener's port changes from run to run. [Claude's connector authentication docs](https://claude.com/docs/connectors/building/authentication) say which registration each of Claude's apps uses. Turn on `AllowDynamicClientRegistration` for a client that can only register dynamically.

- **Dynamic client registration** (with `AllowDynamicClientRegistration`). `redirect_uris` (1 to 10) must each be an absolute https URL, an http URL on a loopback host (`127.0.0.1`, `[::1]`, `localhost`), or an app's private-use scheme (`com.example.app:/callback`, `cursor://...`); never `javascript:`, `data:`, `file:` or another scheme the browser handles itself, never with a fragment or userinfo. `token_endpoint_auth_method` is `none` (a public client, as MCP clients register), `client_secret_basic` or `client_secret_post` (the names are constants on `OAuthClientAuthenticationMethodNames`); a registration naming none gets `client_secret_basic`, RFC 7591's default, and a secret. `grant_types` and `response_types`, when sent, must include `authorization_code` and `code`; other values are dropped. `client_name` is at most 200 characters. The body is at most 16 KiB. Registration is anonymous: rate limit it with `oauth.Registration?.RequireRateLimiting(...)` on the builder `AddOAuthServerEndpoints` returns if you need to.
- **Client ID metadata documents.** A `client_id` that is an https URL with a path is fetched at the authorization endpoint, with no redirects followed (even when the application replaces the client's `SocketsHttpHandler` or `HttpClientHandler`), no cookies sent, no proxy, a 5-second timeout over the whole exchange, body included, and a 5 KiB cap, and only from a public address: the connection is refused when the host resolves to a loopback, private, link-local or other special-use address. The document's `client_id` must equal the URL exactly, its `redirect_uris` must hold the request's redirect URI, and it must be public (`token_endpoint_auth_method` absent or `none`; no secret). A usable document is kept as its HTTP cache headers say, as the MCP spec asks, so a client's repeated authorizations fetch it once: not at all for `Cache-Control: no-store`, `no-cache` or `max-age=0`, a `Cache-Control` that does not parse, or an `Expires` already past or not a date; for its `max-age`, or else its `Expires` less its `Date`, less any `Age`, up to one hour; and for 5 minutes when it has no cache headers. A refused one is not kept, so a client fixing its document can retry at once. At most 1,000 are kept at a time, since anyone can name a client id. Nothing is stored: the pending request keeps the name for the consent page. The fetch uses the named client `OAuthServerServiceCollectionExtensions.MetadataDocumentHttpClientName`. The address check runs on the connection itself, so giving that client a proxy or replacing its primary handler removes the guard.
- **Redirect URI matching** is exact string comparison, except that an http loopback URI matches on any port (RFC 8252 section 7.3).

#### Refusals

The authorization endpoint answers on the page (400, never redirected) while it cannot yet trust where a redirect would go, so it cannot send a browser anywhere: `invalid_request` for a parameter sent more than once, a missing `client_id`, or a redirect URI that is missing or not one the client registered, and `invalid_client` for a client that is unknown or whose metadata document cannot be used. After that, errors go back to the client's redirect URI with its `state` and `iss`: `unsupported_response_type` for anything but `code`; `invalid_request` for a missing or malformed challenge, any method but `S256`, or a `state`, `scope` or `resource` longer than 2,000 characters (then without the `state`); `invalid_target` for another server's resource, or one with a query or fragment.

The token endpoint answers `invalid_client` (401, with a `Basic` challenge when the client tried Basic) for a client that does not authenticate by the method it registered, `unsupported_grant_type` for a grant type other than `authorization_code` and `refresh_token`, `invalid_target` for a `resource` that is not this server's or, for a code, not the authorization request's, and `invalid_grant` for a code or refresh token that is unknown, expired, revoked, or issued to another client or redirect URI, for a code already used, for a refresh token whose replacement was used, or for a verifier that does not match. A code is used up by its first presentation, whatever is wrong with it. A malformed request (not a form, a repeated parameter, a missing one, including `grant_type`) is `invalid_request`.

#### Audit

| Event | Hook |
|---|---|
| A registration, recorded or refused | `OnOAuthClientRegistrationAsync(httpContext, OAuthClientRegistrationResult)` |
| An approval, a handler's refusal, a denial | `OnOAuthAuthorizationAsync(httpContext, OAuthAuthorizationResult)` |
| Every token request, issued or refused, with `OAuthTokenFailureReason` (`CodeReused` and `RefreshTokenReused` are worth alerting on) | `OnOAuthTokenAsync(httpContext, OAuthTokenResult)` |
| A client's revocation | `OnOAuthRevocationAsync(httpContext, OAuthRevocationResult)` |

A client's refresh is reported to `OnOAuthTokenAsync` only, never to the first-party `OnRefreshAsync`. No result carries a code, a token or a secret. See [section 10](#10-security-audit-logging-iso-27001-a9--a12).

#### Testing your server

EasyReasy.Auth.Testing's `OAuthTestClient` drives the whole flow over your test host's `HttpClient`, `InMemoryOAuthServerStore` stands in for your store, and `OAuthTestMetadataDocuments` serves the metadata documents a test connects clients by. `OAuthTestClient.RegisterAsync` registers dynamically instead, and needs `AllowDynamicClientRegistration = true`. See its README.

#### Not covered

Token introspection, revoking an access token, `private_key_jwt`, OpenID Connect (no ID tokens, no `/.well-known/openid-configuration`), and CORS, which is your application's to configure if a browser-based client calls the endpoints.

### 18. Building Blocks for Sign-in Packages

The sign-in packages that run a browser-redirect flow (EasyReasy.Auth.OpenIdConnect, EasyReasy.Auth.Microsoft on it, and EasyReasy.Auth.Saml) are built on the public pieces of this library below. An application using those packages needs none of them directly; they are here for a package, or an application's own flow, that redirects the browser to an identity provider and back.

#### `FlowBindingCookie`

Binds a flow to the browser that began it, which stops someone from beginning a sign-in and getting a victim's browser to finish it (login CSRF). Begin sets a random value under a name carrying a new flow id, and puts the id and the value's hash in the flow's state; completion refuses a state whose browser does not send the matching value.

```csharp
private static readonly FlowBindingCookie BindingCookie = new FlowBindingCookie("__Host-myapp-flow-");

// Begin: set the cookie and carry the binding in the sealed state.
FlowBinding binding = BindingCookie.Issue(httpContext, TimeSpan.FromMinutes(10));
// ... state.FlowId = binding.FlowId; state.BindingHash = binding.ValueHash;

// Complete: check it, and clear it whatever the outcome, so the browser does not try the same state again.
FlowBinding expected = new FlowBinding(state.FlowId, state.BindingHash);
FlowBindingCookieCheck check = BindingCookie.Check(httpContext, expected);
BindingCookie.Clear(httpContext, expected);
if (check != FlowBindingCookieCheck.Matches)
{
    // Missing: another browser, an expired or completed flow. Mismatch: a planted value.
}
```

- The name prefix must be `__Host-` followed by letters, digits, `-`, `_` or `.`. `__Host-` makes browsers insist on `Secure`, `Path=/` and no `Domain`, so a sibling subdomain cannot plant one. Each kind of flow gets its own prefix.
- The cookie is HttpOnly, Secure and SameSite=Lax: it reaches your own page after the provider's top-level redirect, and that page's same-site post, but not a provider's cross-site POST (a `form_post` response), so have the provider redirect to a page of your own first.
- A browser holds at most `FlowBindingCookie.MaxPendingFlows` (5) cookies of one prefix. Issuing one more clears that prefix's pending cookies first; their flows then find their cookie `Missing`.
- Clearing asks the browser to forget the cookie, which someone holding a copy of it does not do. It is not what makes a flow complete once: a record on the server is, such as `ICompletedFlowStore` below. With such a record, a flow may keep the cookie after refusing a genuine account only for which one it is, so the person can try another; clear it on every other outcome.

#### `ICompletedFlowStore`

Your application's record of the flows that have completed, which makes each one complete once. A flow whose state travels sealed in the browser, as an OpenID Connect or Microsoft sign-in's does, has no record of its own: a browser that keeps its binding cookie can fetch another code for the same state. The sign-in package therefore claims the flow's id in this store as the last step of a completion, once every check has passed, and refuses a flow claimed before. EasyReasy.Auth.OpenIdConnect and EasyReasy.Auth.Microsoft require one; EasyReasy.Auth.Saml keeps its pending requests in a store of its own, and consumes them there.

```sql
CREATE TABLE completed_flows (
    flow_id text PRIMARY KEY,
    expires_at timestamptz NOT NULL
);
```

```csharp
public sealed class MyCompletedFlowStore : ICompletedFlowStore
{
    private readonly NpgsqlDataSource _dataSource;

    public MyCompletedFlowStore(NpgsqlDataSource dataSource)
    {
        _dataSource = dataSource;
    }

    public async Task<bool> TryClaimAsync(string flowId, DateTime expiresAt, CancellationToken cancellationToken = default)
    {
        await using NpgsqlCommand command = _dataSource.CreateCommand(
            "INSERT INTO completed_flows (flow_id, expires_at) VALUES ($1, $2) ON CONFLICT (flow_id) DO NOTHING");
        command.Parameters.AddWithValue(flowId);
        command.Parameters.AddWithValue(expiresAt);
        return await command.ExecuteNonQueryAsync(cancellationToken) == 1; // no row: claimed before
    }

    public async Task DeleteExpiredAsync(DateTime now, CancellationToken cancellationToken = default)
    {
        await using NpgsqlCommand command = _dataSource.CreateCommand("DELETE FROM completed_flows WHERE expires_at <= $1");
        command.Parameters.AddWithValue(now);
        await command.ExecuteNonQueryAsync(cancellationToken);
    }
}

builder.Services.AddScoped<ICompletedFlowStore, MyCompletedFlowStore>();
```

- **The claim must be one atomic operation**, as the insert above is. A read followed by a write lets two completions at the same moment both succeed.
- **The claim must be committed when the call returns.** Do not leave it in a transaction that may roll back.
- **Every instance must share the store, and it must outlive a restart.** A store in one process's memory lets a flow complete again on another instance. `InMemoryCompletedFlowStore` in EasyReasy.Auth.Testing is for tests only.
- **Compare ids case-sensitively.** Two ids can differ only in case.
- **One store serves every package.** The ids are random, so they do not collide.
- **The sign-in package deletes expired rows** every hour through `DeleteExpiredAsync`. It keeps each two minutes past its expiry, for the difference between your instances' clocks, so compare with the time it passes and not with the database's own clock.

#### `JsonSealer`

Seals a value as text no one without its key can read or forge: the value's JSON, encrypted and authenticated with its own `AesGcmSecretCipher`, as unpadded base64url, so it fits a URL or a cookie. `Open<T>` returns null for anything not sealed intact by this key. Give a sealed type `required` members: JSON of another shape, such as one sealed from an older layout of the type, then fails to open instead of opening with default values.

```csharp
JsonSealer sealer = new JsonSealer(stateKey); // 32 bytes, used for nothing else

string state = sealer.Seal(new MyFlowState { FlowId = binding.FlowId, ExpiresAtUnixSeconds = expiresAt });
MyFlowState? opened = sealer.Open<MyFlowState>(state); // null when tampered with or sealed under another key
```

Give each purpose its own key, never your MFA-secret cipher's. Sealing says the value came from this key's holder, unchanged; it does not expire, so a sealed type that must expire carries its own expiry and its reader checks it.

#### `SecureToken` and `OAuthPkce`

`SecureToken.Generate()` is the library's one way to make a bearer secret: 256 random bits as base64url. `SecureToken.Hash` (lowercase hex) and `HashBytes` are the SHA-256 it stores one under, and `MatchesHash` the constant-time check against it. A client's PKCE verifier is a `SecureToken.Generate()` value, and `OAuthPkce.CreateS256Challenge(verifier)` is its S256 challenge (RFC 7636). The OAuth server checks a challenge's form with `IsS256Challenge` and a verifier against it with `VerifierMatchesChallenge`, on the same rule; `ChallengeLength`, `MinVerifierLength` and `MaxVerifierLength` are the RFC's lengths.

#### `SecureBrowserAddress`

The rule for an address a sign-in sends the browser to, or has it post to: a redirect URI, an authorization or single sign-on endpoint, an assertion consumer service. It must be https, or plain http on a loopback host, `localhost` or a name under it, which the browser treats as a secure context. Any other scheme, such as `javascript:`, is refused, so an address a provider's document or metadata names cannot run script on your origin.

```csharp
if (!SecureBrowserAddress.TryParse(redirectUri, out Uri? uri)) { /* refuse it */ }
```

#### `ExternalSignInFreshness`

The rule for when a sign-in's authentication happened, checked against the time the provider signed (an OpenID Connect `auth_time`, a SAML `AuthnInstant`). A request to re-authenticate (`prompt=login`, `ForceAuthn`) travels in the browser's address bar, where it can be removed, and a provider may not honour it, so a flow that forces authentication seals the time it began and completion compares the signed time with it.

```csharp
// Complete: the rule from what begin sealed in the flow's state (when it began, the forced authentication, the max age).
ExternalSignInFreshness rule = new ExternalSignInFreshness
{
    BeganAt = state.BeganAt,
    ForcesAuthentication = state.ForcesAuthentication,
    MaxAge = state.MaxAge,
    ForcedAuthenticationAllowance = options.ForcedAuthenticationAllowance, // five seconds when not set
};

// Complete: a time ahead of the clock is a malformed token or assertion, refused for every flow.
if (ExternalSignInFreshness.IsAheadOfClock(authenticatedAt, timeProvider))
{
    // Refuse as malformed, with no account.
}

// Then the flow's rule: null when the time meets it.
ExternalSignInFreshnessFailure? failure = rule.Check(authenticatedAt, timeProvider);
```

`IsAheadOfClock` is true for a time more than `ExternalSignInClockSkew.Allowance` (two minutes) ahead of the clock, which no authentication that happened can be: check it first, whatever the flow's rule, and refuse such a token or assertion as malformed rather than as a refused account. `Check` throws an `ArgumentException` for such a time, so a caller that skips the first check fails closed instead of counting it as no age. `Check` then reports the first broken rule: `MissingForMaxAge` or `Stale`, against `MaxAge` with no skew; then `MissingForForcedAuthentication` or `BeforeBegin`, a time earlier than `BeganAt` less `ForcedAuthenticationAllowance`. Map each to a refusal of your own.

**`ForcedAuthenticationAllowance`** is for the difference between the provider's clock and this server's, and is five seconds unless set.
- **What it guards.** A forced sign-in must have happened for this flow. Someone who signed in just before the flow began, and then has the forced sign-in request removed or ignored, passes the check when that sign-in falls inside the allowance.
- **What a larger one costs.** Every second added widens that opening by a second.
- **What a smaller one costs.** It refuses people who did sign in again, when the provider's clock runs behind this server's by more than the allowance.
- **Its range** is zero to `ExternalSignInClockSkew.Allowance`. `ExternalSignInFreshness.FindForcedAuthenticationAllowanceProblem(allowance, optionName)` returns the problem with a configured value, or null, for your options' own validation.

Keep the server's clock synchronized, and raise the allowance only for a provider whose clock is known to run behind.

#### `ExternalSignInClockSkew`

`ExternalSignInClockSkew.Allowance`, two minutes, is how far a provider's clock may be from this server's: the one allowance the sign-in packages give an ID token's or assertion's own lifetime, and an authentication time ahead of the clock. A forced authentication has the much smaller `ForcedAuthenticationAllowance` above instead: two minutes there would accept a sign-in from two minutes before the flow began.

#### `BoundedHttpExchange` and `FollowNoRedirects`

A call to another server (a provider's discovery document, key set or token endpoint, a client's metadata document) must not let that server make this one hold an unbounded body, wait on a body it trickles out, or send a secret on to where a redirect points.

```csharp
services.AddHttpClient("my-provider").FollowNoRedirects();

BoundedHttpResponse response = await BoundedHttpExchange.SendAsync(client, request, maxBodyBytes: 1024 * 1024, cancellationToken);
response.EnsureSuccessStatusCode(); // an HttpRequestException carrying the status, a redirect included
if (response.IsTooLong) { /* refuse it */ }
string body = response.ReadBodyAsText(); // UTF-8, a leading byte-order mark dropped
```

`SendAsync` bounds the whole exchange, body included, by the client's `Timeout`, which alone stops applying once the headers arrive, and keeps the body only up to the limit; a `Content-Length` over it is refused unread. A timeout is a `TaskCanceledException` whose inner exception is a `TimeoutException`, and a connection that drops while the body is read is an `HttpRequestException`, as when the server cannot be reached. `Body` and `ReadBodyAsText` throw an `InvalidOperationException` naming the address and the limit for a body that was too long. `Headers` and `ContentHeaders` are the response's headers (`Cache-Control`, `Date`, `Expires`...), kept for reading after the exchange, whether or not the body was. `FollowNoRedirects` turns `AllowAutoRedirect` off on the client's `SocketsHttpHandler` or `HttpClientHandler`, whichever the client is built with, and runs after the application's own configuration, so a handler set later (for a proxy) cannot turn redirects back on.

#### `ArgumentProblems` and the startup check

`ArgumentProblems.ThrowIfAny(problems, nameof(MyOptions), nameof(options))` throws one `ArgumentException` listing every problem a validation found, under `Invalid MyOptions:`, so the caller fixes them all at once.

A provider package checks at startup that its endpoints can run with `ExternalSignInEndpoint.ThrowIfServicesMissing`. It names every missing service with how to register it, and adds what `FindMissingServices` finds:

```csharp
ExternalSignInEndpoint.ThrowIfServicesMissing(
    app.Services,
    nameof(AddMyProviderEndpoints),
    ExternalSignInDependency.RegisteredBy(typeof(IMyProviderService), "AddMyProvider"),
    ExternalSignInDependency.ImplementedByApplication(typeof(IMyProviderHandler), "handler", "MyProviderHandler"));
```

## Advanced Configuration

### Service Registration Options

**Service Registration:**
- Register `IAuthRequestValidationService` using standard DI. The library resolves it from DI per-request when auth endpoints are called.
  ```csharp
  builder.Services.AddScoped<IAuthRequestValidationService, MyAuthService>();
  ```
- **Service Lifetime**: Use `AddScoped` when your validation service has database dependencies (e.g., Entity Framework DbContext). Use `AddSingleton` only if the service is stateless and thread-safe.

### Full Configuration Example

Both `AddEasyReasyAuth` and `UseEasyReasyAuth` accept an optional configuration action. All options have sensible defaults, so you only set what you need:

```csharp
builder.Services.AddEasyReasyAuth(jwtSecret, options =>
{
    options.Issuer = "my-issuer";                        // null = issuer validation disabled (default)
    options.Audience = "my-api";                         // null = audience validation disabled (default)
    options.ClockSkew = TimeSpan.FromSeconds(30);        // default; Microsoft default is 5 minutes
    options.RegisterJwtTokenService = true;              // default; set false to register your own
    options.QueryStringTokenPaths = ["/ws"];             // empty = query-string tokens ignored (default); see section 14
    options.CookieTokenPaths = ["/files"];               // empty = no cookie read or written (default); see section 15
});

app.UseEasyReasyAuth(options =>
{
    options.Enabled = true;                              // default; set false to disable progressive delay
    options.TrustedProxyCount = 2;                       // 0 = ignore X-Forwarded-For (default)
    options.FreeFailures = 10;                           // failures before delays start (default)
    options.DelayIncrement = TimeSpan.FromMilliseconds(500); // delay per failure above threshold (default)
    options.MaxDelay = TimeSpan.FromSeconds(30);         // maximum delay cap (default)
    options.FailureEntryLifetime = TimeSpan.FromHours(1); // stale entry eviction (default)
});
```

### Opting Out of Automatic Service Registration

If you need more control over the `IJwtTokenService` registration (e.g., for testing, custom implementations, or multiple configurations), you can opt out of automatic registration:

```csharp
builder.Services.AddEasyReasyAuth(jwtSecret, options =>
{
    options.Issuer = "my-issuer";
    options.RegisterJwtTokenService = false;
});

// Manually register your own implementation
builder.Services.AddSingleton<IJwtTokenService>(new MyCustomJwtTokenService(jwtSecret, issuer));
```

An implementation of your own stamps `nbf` from whatever clock it reads. To keep it on the clock bearer validation uses (see [section 16](#16-controlling-the-clock-timeprovider)), resolve `TimeProvider` from DI, or register `new JwtTokenService(jwtSecret, issuer, audience, provider.GetRequiredService<TimeProvider>())`.

This is useful for:
- **Testing scenarios**: Mock the service in unit tests
- **Custom implementations**: Use your own `IJwtTokenService` implementation
- **Multiple configurations**: Register different JWT services for different purposes
- **Performance optimization**: Control the service lifetime (singleton vs scoped vs transient)

### Sweeping Expired Rows from a Store of Your Own (`StoreSweep`)

`StoreSweep` is the hosted service the OAuth server and the provider packages delete expired rows with. Derive from it for a store of your own: give the base the interval, implement `SweepAsync` with the store's delete, and register it with `AddHostedService`.

```csharp
public sealed class InviteSweep : StoreSweep
{
    public InviteSweep(IServiceScopeFactory scopeFactory, TimeProvider timeProvider, ILogger<InviteSweep> logger)
        : base(scopeFactory, TimeSpan.FromHours(1), timeProvider, logger)
    {
    }

    protected override Task SweepAsync(IServiceProvider services, DateTime now, CancellationToken cancellationToken)
    {
        return services.GetRequiredService<IInviteStore>().DeleteExpiredAsync(now, cancellationToken);
    }
}

builder.Services.AddHostedService<InviteSweep>();
```

- **Each sweep runs in a scope of its own**, so the store may be scoped. `now` comes from the registered `TimeProvider`.
- **A failed sweep is logged** under your logger's category and the next interval sweeps again.
- **The interval is positive and at most `StoreSweep.MaxInterval`** (49 days, a timer's longest period). The constructor throws otherwise. The first sweep runs one interval after start.
- **`SweepOnceAsync` sweeps now**, for a test or an admin action.
- **Every app instance runs its own sweep**, so the delete must be safe beside another running at the same time, as plain `DELETE` statements are.

## Progressive Delay Middleware

The progressive delay middleware helps protect your API from brute-force attacks by introducing a delay for repeated unauthorized requests from the same IP address.

- **How it works:**
  - The first N failed (401 Unauthorized) requests from an IP have no delay (default: 10, configurable via `FreeFailures`).
  - After that, each additional failed request adds an incremental delay (default: 500ms, configurable via `DelayIncrement`), up to a configurable maximum (default: 30 seconds, configurable via `MaxDelay`).
  - The delay is applied before the response is sent, so the attacker must wait.
  - The count is cleared only by a request that actually authenticated the caller — the built-in credential and refresh endpoints report this by calling `HttpContext.MarkAuthenticationSucceeded()` when they issue a token. Every other outcome leaves the count as it stands, so a request that cannot authenticate anyone (a 404, a credential-less 400, or the anonymous logout endpoint's 204) cannot be used to reset the delay between guesses. An endpoint of your own that issues tokens should call the same method.
  - An app that answers 401 to a caller whose token validated, because of the account's state (a deactivated account, say), should do so with `HttpContext.RefuseAuthenticatedCaller()`. It sets the status to 401 and marks the response as a refusal in one step, and such a 401 neither counts towards the IP's delay nor clears the count it has. Without it, a deactivated user's open tab can push a shared IP, such as an office behind NAT, past `FreeFailures` and slow everyone's requests down. The exemption applies only when the request carries an authenticated principal, so a refusal of an anonymous or bad-token request still counts. The delay applied before the request runs is unchanged.
  - The refresh-token cookie's refresh (section 8) answers a request without the cookie with a 400 and a request from a refused origin with a 403, and only a refused token with a 401, for the same reason: a signed-out page that checks for a session on every load tries no credential, and would otherwise push a shared IP past `FreeFailures`. A successful cookie refresh clears the count, as any refresh does.
  - **Never use it to reject a failed credential from a signed-in caller**, such as a wrong current password or a wrong TOTP or WebAuthn step-up code. Those are guesses, and the call would exempt them from the delay; answer them with a plain 401.
  - Run the check after `app.UseEasyReasyAuth()`, so the caller is authenticated and the delay middleware sees the 401. Calling it after the response has started throws `InvalidOperationException`.
    ```csharp
    app.UseEasyReasyAuth();

    app.Use(async (context, next) =>
    {
        string? userId = context.GetUserId();
        if (userId != null && await accounts.IsDeactivatedAsync(userId))
        {
            context.RefuseAuthenticatedCaller();
            return;
        }

        await next();
    });
    ```
  - Stale failure entries are automatically evicted after `FailureEntryLifetime` (default: 1 hour).
- **Enabled by default:**
  - The middleware is included automatically when you call `app.UseEasyReasyAuth()`.
- **How to disable:**
  ```csharp
  app.UseEasyReasyAuth(options =>
  {
      options.Enabled = false;
  });
  ```
- **Reverse proxy support:**
  - By default, the middleware uses the direct connection IP (`RemoteIpAddress`) and ignores `X-Forwarded-For` — this prevents IP spoofing attacks.
  - If your app is behind reverse proxies, set `TrustedProxyCount` to the number of proxies in front of your app:
    ```csharp
    app.UseEasyReasyAuth(options =>
    {
        options.TrustedProxyCount = 2; // Behind two nginx proxies
    });
    ```

## Core Features

- **JWT token service**: Issue tokens with custom claims, roles, optional issuer, and optional audience (`aud` claim)
- **Token security**: Each token includes `jti` (unique ID for revocation support) and `nbf` (not-before) claims, with a configurable clock skew (default 30 seconds)
- **Audience validation**: Opt-in `aud` claim prevents tokens issued for one service from being accepted by another
- **Automatic auth endpoints**: Create API key and username/password authentication endpoints with minimal code
- **Cache-Control headers**: Auth endpoints automatically set `Cache-Control: no-store` to prevent token caching
- **Flexible validation**: Implement `IAuthRequestValidationService` to handle any authentication logic (database, external APIs, etc.)
- **Refresh token rotation**: Opt-in refresh tokens with token family tracking and automatic theft detection
- **Secure password hashing**: PBKDF2 with HMAC-SHA512, max password length enforcement, and constant-time comparison
- **Password reset tokens**: Cryptographically secure token generation with SHA-256 hashing for storage
- **MFA primitives**: RFC 6238 TOTP generator (secret generation, `otpauth://` provisioning URI, code validation), RFC 4648 base32 codec, and AES-256-GCM secret cipher with key rotation — storage-agnostic building blocks for time-based one-time-password and encrypt-at-rest flows
- **WebAuthn/FIDO2 second factor and passkey sign-in**: Registration and authentication ceremonies verified server-side (attestation `none`, ES256/RS256), with result objects naming the individual check that declined a ceremony and the signature-counter rule platform authenticators need, and usernameless passkey sign-in as a separate mode that verifies the user handle
- **WebSocket authentication**: `QueryStringTokenPaths` lets listed paths read the token from the `access_token` query string, validated exactly as a header token, with the header taking precedence
- **Cookie tokens for files in a new tab**: `CookieTokenPaths` lets listed paths read the token from the `__Secure-access_token` cookie on `GET` and `HEAD`, after the header and the query string; the built-in login, refresh and logout endpoints and each provider package's sign-in endpoint set and clear it
- **OAuth 2.1 authorization server**: `AddEasyReasyOAuthServer` and `AddOAuthServerEndpoints` serve discovery, authorization, token and revocation endpoints for MCP clients (and registration, when you turn it on), take clients by metadata document, with consent and grants decided by your `IOAuthGrantHandler` and rows kept by your `IOAuthServerStore`; client tokens are the library's own JWTs carrying `client_id`
- **Claims injection middleware**: Makes user/tenant IDs available in `HttpContext.Items`
- **Role access**: Retrieve all roles for the current user via `GetRoles()`
- **Claim access**: Retrieve any claim value by key or enum via `GetClaimValue()`
- **Progressive delay middleware**: Configurable brute-force protection with reverse proxy support and automatic stale entry eviction
- **Options pattern configuration**: `Action<T>` lambdas for both `AddEasyReasyAuth` and `UseEasyReasyAuth` — simple defaults, opt-in customization
- **Secret redaction**: `ToString()` on request/response models redacts secrets; `FromJson` exceptions never leak raw input
- **Secret length enforcement**: Secret must be at least 32 bytes (256 bits) for HS256
- **Async support**: All validation methods are async for database lookups and external API calls

## Error Handling

- If the JWT secret is too short, `JwtTokenService` throws an `ArgumentException` with a clear message.
- Invalid options (negative clock skew, negative delay values, etc.) throw `ArgumentOutOfRangeException` at startup.
- An empty or whitespace `Issuer` or `Audience`, a `QueryStringTokenPaths` or `CookieTokenPaths` prefix that would never match, and a `CookieTokenPaths` prefix nested inside another throw `ArgumentException` from `AddEasyReasyAuth`, with the option's name as the parameter name.
- `FromJson` methods on request/response models throw sanitized exceptions that never include the raw JSON input.
- Progressive delay is enabled by default; disable it via the options pattern if needed.

## Best Practices

1. **Use a strong, unique secret**: At least 32 bytes (256 bits)
2. **Set issuer and audience**: Prevents cross-service token misuse
3. **Enable progressive delay**: Protects against brute-force attacks by default
4. **Set `TrustedProxyCount`**: If behind reverse proxies, so the middleware sees real client IPs
5. **Access claims and roles via extension methods**: Use `GetUserId()`, `GetTenantId()`, `GetRoles()`, and `GetClaimValue()` for convenience
6. **Check your refresh token store**: If using refresh tokens, run `StoreContract` from EasyReasy.Auth.Testing over your real database (section 8)
7. **Open only what connections need**: With the OAuth server, a client's token reaches only endpoints marked `[AllowOAuthClients]` or `.AllowOAuthClients()`; mark the API a connection should use, and never account settings, managing connections or anything a person should do themselves

---

For more details, see XML comments in the code or explore the source. This library is designed to be easy to use and secure enough for most uses cases by default.

## Migration from 5.24.0

Version 5.25.0 holds a forced sign-in to its flow's begin within seconds, and adds the store that makes a sign-in flow complete once. An app without EasyReasy.Auth.OpenIdConnect, EasyReasy.Auth.Microsoft or EasyReasy.Auth.Saml, and without a flow of its own on `ExternalSignInFreshness`, needs to do nothing. Each package's README has its own migration section.

### Changed: a forced authentication is allowed five seconds before the begin, not two minutes
- **`ExternalSignInFreshness.Check` reports `BeforeBegin`** for a time more than `ForcedAuthenticationAllowance` before `BeganAt`. It is a new property, five seconds unless set. `ExternalSignInClockSkew.Allowance` is unchanged, and no longer applies here. See [section 18](#18-building-blocks-for-sign-in-packages) for what the allowance guards.

### New: `ICompletedFlowStore`
- **Your record of completed sign-in flows**, which EasyReasy.Auth.OpenIdConnect 1.1.0 and EasyReasy.Auth.Microsoft 2.1.0 require. [Section 18](#18-building-blocks-for-sign-in-packages) has the table, an implementation and the rules it must keep.

## Migration from 5.23.0

Version 5.24.0 keeps a refresh token usable until its replacement is used, so a client whose reply was lost refreshes again instead of being signed out. It applies to the body, cookie and OAuth refreshes alike. **Your refresh token store must change**: a new column, and one operation in place of another. An app without refresh tokens or the OAuth server needs to do nothing.

### Changed: a replaced token is consumed when its replacement is used
- **Presenting the same token twice is no longer theft** while neither of the tokens it gave has been used. Once one has, the old token and its other successors are refused with `TheftDetected` and the family is invalidated, as before. A thief and a client sharing a token are therefore found out only after one of them has used its new token, not when the second presents the shared one. See [When Reuse Is Detected](#when-reuse-is-detected) for the rule, its cost and how it differs from RFC 9700.
- **`ConsumedAt` keeps its name** and now means that a later token has taken over, not that the token was presented. A successful refresh no longer sets it on the token presented, so a query or test that reads it as "used" must change.

### New: `OAuthRefreshToken.FromStoredRefreshToken` and `ToStoredRefreshToken`
- **Convert between a client's refresh token and a first-party one**, for an `IOAuthServerStore` that shares its code with an `IRefreshTokenStore`.

### What to do
1. **Add a nullable column for `ReplacesTokenHash`** to the table behind `IRefreshTokenStore`, and to the one behind `IOAuthServerStore`, with no foreign key. Leave it null on existing rows. Store it in `StoreAsync` and `StoreRefreshTokenAsync`, and return it from `GetByTokenHashAsync` and `GetRefreshTokenAsync`:
   ```sql
   ALTER TABLE refresh_tokens ADD COLUMN replaces_token_hash text NULL;
   ```
   `StoredRefreshToken.ReplacesTokenHash` and `OAuthRefreshToken.ReplacesTokenHash` are `required`, so every place that builds one fails to compile until it sets it.
2. **Replace `MarkAsConsumedAsync` with `ConsumeSupersededAsync`** in an `IRefreshTokenStore`, and `ConsumeRefreshTokenAsync` with `ConsumeSupersededRefreshTokensAsync` in an `IOAuthServerStore`. Both return `Task`, not `Task<bool>`:
   ```sql
   UPDATE refresh_tokens SET consumed_at = @consumedAt
   WHERE family_id = @familyId
     AND consumed_at IS NULL
     AND token_hash <> @presentedTokenHash
     AND replaces_token_hash IS DISTINCT FROM @presentedTokenHash
   ```
   The last line must be null-safe, not `<>`: see [What the Store Must Do](#important-what-the-store-must-do).
3. **Run the contract check** over your real database in an integration test: `StoreContract.CheckRefreshTokenStoreAsync` and `CheckOAuthServerStoreAsync`, new in EasyReasy.Auth.Testing 1.4.0.

**Existing sessions survive the upgrade.** A row consumed before it stays consumed, and an unconsumed one refreshes as usual. The new rule holds in full once every server that shares the store runs 5.24.0. Until then, a refresh on an older server consumes the presented token at once, so a lost reply there still ends the session on the retry, and it leaves the token that one replaced, and that token's other successors, usable until a later refresh in the family on 5.24.0 consumes them.

## Migration from 5.22.0

Version 5.23.0 writes the refresh-token cookie only for a page that can read it back, and lets an `IRefreshClaimsResolver`'s denial tell the client why. One behaviour changes, and it reaches only an app that uses the cookie: a cookie sign-in from an origin outside `AllowedOrigins` now gets a 403 instead of a session that dies at its first refresh. A resolver's `Deny()` is answered exactly as before. An `IRefreshTokenService` of your own builds a resolver's denial with `RefreshResult.Denied`, as `RefreshResult.Failed` now refuses `DeniedByResolver`. Nothing is removed.

### Changed: a cookie sign-in from an origin outside `AllowedOrigins` gets a 403
- **The sign-in at `{Path}/login` and every sign-in marked with `WithRefreshTokenCookie`** answer any request but a `POST` whose `Origin` is one of `RefreshTokenCookieOptions.AllowedOrigins` with 403, before their handler runs: no credential is checked, no session is started and no audit hook fires. Such a page used to get a session whose cookie the refresh then refused, so it ended when the access token expired. If a page you serve signs in this way, add its origin to `AllowedOrigins`. The refresh and sign-out answer exactly as before. See [Browser sessions](#browser-sessions-the-refresh-token-in-a-cookie).
- **`SetRefreshTokenCookieAsync` throws `InvalidOperationException`** on such a request, before writing anything, as it does with the option unset. Check `CanSetRefreshTokenCookie()` before starting or refreshing the session.

### Changed: `RefreshResult.Failed` refuses `DeniedByResolver`
- **A resolver's denial is built with `RefreshResult.Denied(decision.Refusal, subject, familyId)`**, which carries the reason when there is one. `RefreshResult.Failed(RefreshFailureReason.DeniedByResolver, ...)` now throws `ArgumentException`. Only an `IRefreshTokenService` of your own, or a test double, builds one; replace the call.

### New: `HttpContext.CanSetRefreshTokenCookie()`
- **Whether this request may receive the cookie**, by the same rule the cookie is read by, so an endpoint of your own refuses the request before it starts a session.

### New: `RefreshClaimsDecision.Deny(reason)` and `RefreshRefusal`
- **A resolver's denial can carry a stable code**, such as `session_idle`, which the body refresh route, the cookie refresh route and `BrowserSessionRefreshResult.ToHttpResult()` answer with a 401 `application/problem+json` body whose `reason` member is the code. The token is left unconsumed, a cookie refresh still expires the cookie, and the denial counts toward the brute-force delay, as for `Deny()`. See [`IRefreshClaimsResolver`](#mid-session-re-evaluation-irefreshclaimsresolver).
- **`RefreshResult.Refusal` and `BrowserSessionRefreshResult.Refusal`** carry it (null unless the resolver gave a reason), and `RefreshResult.Denied(refusal, ...)` builds a resolver's denial, with or without one, for an `IRefreshTokenService` of your own.
- **`OAuthTokenResult.Refusal`** carries an `IOAuthGrantHandler`'s reason to `IAuthAuditLogger.OnOAuthTokenAsync`. The token endpoint's answer is unchanged: RFC 6749's `invalid_grant`, without the reason.

### New: `RefreshResult.ToRefusalHttpResult()`
- **The one answer to a refused refresh**: the reasoned 401 above, or a bare 401 for every other refusal. An endpoint of your own that refreshes through the body answers through it, as the built-in routes do.

## Migration from 5.21.0

Version 5.22.0 brings the OAuth 2.1 authorization server in line with the MCP authorization spec, revision 2026-07-28. One default changes, and it reaches only an app that registers the server: dynamic client registration is now off. `Microsoft.Bcl.Cryptography` is held at a version GHSA-jhxf-6qff-p2jg does not flag. Nothing is removed.

### Changed: `AllowDynamicClientRegistration` defaults to false
- **The spec deprecates dynamic client registration** in favour of client ID metadata documents, which the server accepts by default (see [Clients](#clients) for what such a client needs, and which of Claude's apps use them). With the new default, `/oauth/register` is not mapped, the metadata lists no `registration_endpoint`, and `OAuthServerEndpoints.Registration` is null. A client that registered before keeps working: its row is in your store, and the token, refresh and revocation endpoints still take it. A client that can only register dynamically cannot connect anew until you set `AllowDynamicClientRegistration = true`. Neither can a test that calls `OAuthTestClient.RegisterAsync`: set it in the test host's options too, or connect the client by metadata document with EasyReasy.Auth.Testing's `OAuthTestMetadataDocuments`.

### New: `OAuthResults.InsufficientScope`
- **The 403 for a token that lacks a scope**, with `WWW-Authenticate: Bearer error="insufficient_scope", scope="...", resource_metadata="..."` naming the same metadata as the 401, so a client can ask for the scopes and retry. Your application decides that a token lacks a scope; the server still puts no granted scope on a token. See [Calling with a client's token](#calling-with-a-clients-token).

### New: `OAuthConnectionDefaults.AuthenticationScheme`
- **The connection token's scheme name, now public**, to authenticate a connection's token from code of your own: `httpContext.AuthenticateAsync(OAuthConnectionDefaults.AuthenticationScheme)`. The scheme itself is unchanged.

### New: `IOAuthConnectionTokenCheck`
- **Tells a connection's access token from any other bearer token** by its signature, so a handler of your own can route a request to `OAuthConnectionDefaults.AuthenticationScheme` or to its own scheme without reading the token unvalidated. `AddEasyReasyAuth` registers it. See [Calling with a client's token](#calling-with-a-clients-token).

### New: `OAuthServerOptions.FindProblems`
- **The options' validation as a list of problems**, the same check `AddEasyReasyOAuthServer` runs before it throws, so you can check options without registering a server. Its messages are unchanged.

### Changed: a client metadata document is cached by its HTTP cache headers
- **The document is kept as its response's cache headers say**, where every usable one was kept 5 minutes: not at all for `no-store`, `no-cache`, `max-age=0`, a `Cache-Control` that does not parse, or an `Expires` already past or not a date, for its stated lifetime up to one hour, and 5 minutes still when it has no cache headers. A client whose document says not to keep it is fetched on each authorization.

### Changed: `Microsoft.Bcl.Cryptography` is held at 10.0.16
- **The IdentityModel packages bring `Microsoft.Bcl.Cryptography` at a version GHSA-jhxf-6qff-p2jg (CVE-2026-128145) flags**, so this package references it at 10.0.16, the first release the advisory does not flag, and your restore gives no audit warning for it. If you reference it yourself, use 10.0.16 or later. The fix also needs the .NET runtime at 10.0.16 or later, since the runtime carries the affected code.

### New: `BoundedHttpResponse.Headers` and `ContentHeaders`
- **The response's headers**, such as `Cache-Control`, `Date` and `Expires`, readable after `BoundedHttpExchange.SendAsync` returns. The exchange is otherwise unchanged.

## Migration from 5.20.0

Version 5.21.0 gives `IRefreshClaimsResolver` the family of the refresh token it judges (section 8). Refreshes behave exactly as before.

### New: `RefreshClaimsContext.FamilyId`
The family of the refresh token that just validated, never null or empty, on every refresh: the body routes, the refresh-token cookie routes and helpers, and a direct `RefreshAsync`. A resolver can refuse a session by its family, for example one that has gone idle, before the token is consumed.

### Changed: the `RefreshClaimsContext` constructor takes `familyId`
It is a required parameter after `authType`, and an empty one throws. Only code that builds a context itself changes, which outside the package is usually a test of a resolver: pass a family id, such as `new RefreshClaimsContext("user-1", "user", "family-1", claims, roles, httpContext: null)`.

## Migration from 5.19.0

Version 5.20.0 adds browser sessions that keep the refresh token in an `HttpOnly` cookie (section 8). It is off unless `EasyReasyAuthOptions.RefreshTokenCookie` is set, and the body routes answer exactly as before. Nothing is removed.

### New: `RefreshTokenCookieOptions`, `AddRefreshTokenCookieEndpoints` and `RefreshTokenCookieEndpoints`
Set `EasyReasyAuthOptions.RefreshTokenCookie` to a path and the allowed origins, and map `app.AddRefreshTokenCookieEndpoints()` for a sign-in, refresh and sign-out under that path that keep the refresh token in the `__Secure-refresh_token` cookie and answer with a `BrowserSessionResponse`.

### New: `WithRefreshTokenCookie`
`.WithRefreshTokenCookie()` on a provider package's sign-in builder (for example `app.AddGoogleAuthEndpoints().SignIn`) makes it keep the refresh token in the cookie. The provider packages themselves are unchanged.

### New: the refresh-token cookie helpers, `BrowserSessionResponse` and `BrowserSessionRefreshResult`
`HttpContext.SetRefreshTokenCookieAsync`, `RefreshWithRefreshTokenCookieAsync`, `LogoutWithRefreshTokenCookieAsync` and `IsRefreshTokenCookieEnabled`, for endpoints of your own. A refresh returns a `BrowserSessionRefreshResult`, whose `BrowserSessionRefreshStatus` tells a refused request (403), a missing cookie (400) and a refused token (401) apart, and whose `ToHttpResult()` answers each as the built-in refresh does.

### New: `SessionStartResult.RefreshTokenExpiresAt` and `RefreshResult.RefreshTokenExpiresAt`
The stored expiry of the refresh token a session start or refresh issued, set by the built-in `IRefreshTokenService`, with a `RefreshResult.Succeeded` overload that takes it. An `IRefreshTokenService` of your own may leave it unset; the cookie then reads the expiry from `IRefreshTokenStore`.

### Changed: the application checks its endpoints when it starts
`AddEasyReasyAuth` registers a startup filter that fails the start when a route this package maps overlaps the refresh-token cookie's path, or when an endpoint is marked for the cookie without the option or without a registered `IRefreshTokenStore`. With the option unset and nothing marked, it finds nothing.

## Migration from 5.18.0

Version 5.19.0 adds the building blocks the browser-redirect sign-in packages are built on and `StoreSweep`, bounds the OAuth server's client metadata document fetch in time through its body, and moves the IdentityModel packages to 8.23.0. Nothing is removed.

### New: `FlowBindingCookie`, `FlowBinding` and `FlowBindingCookieCheck`
- **The binding cookie of a browser-redirect sign-in**, with a `__Host-` name prefix per kind of flow and at most five pending flows per prefix. See [section 18](#18-building-blocks-for-sign-in-packages).

### New: `JsonSealer`
- **Seals a value's JSON** with its own AES-256-GCM key as base64url text, for what a flow carries through the browser. See [section 18](#18-building-blocks-for-sign-in-packages).

### New: `SecureToken` and `OAuthPkce` are public
- **`SecureToken`** (`Generate`, `Hash`, `HashBytes`, `MatchesHash`) generates a 256-bit random value and hashes it for storage. It was internal; its behaviour is unchanged.
- **`OAuthPkce`** (`VerifierMatchesChallenge`, `IsS256Challenge` and the three length constants) is the OAuth server's S256 rule. It was internal; its behaviour is unchanged.
- **`OAuthPkce.CreateS256Challenge`** is new: it computes a client's S256 challenge from its verifier.

### New: `SecureBrowserAddress`, `ArgumentProblems`, `ExternalSignInDependency` and `ExternalSignInEndpoint.ThrowIfServicesMissing`
- **`SecureBrowserAddress`** is the rule for an address a sign-in sends the browser to: https, or plain http on a loopback host, `localhost` or a name under it. Any other scheme, such as `javascript:`, is refused.
- **`ArgumentProblems.ThrowIfAny`** reports every problem a validation found in one `ArgumentException`, under `Invalid {subject}:`.
- **`ExternalSignInEndpoint.ThrowIfServicesMissing`** checks at startup that a provider package's endpoints can run, given its `ExternalSignInDependency` list: services its registration adds, and the application's own implementations. It names every missing one, with how to register it, and adds what `FindMissingServices` finds.

### New: `ExternalSignInFreshness`, `ExternalSignInFreshnessFailure` and `ExternalSignInClockSkew`
- **The one rule for when a sign-in's authentication happened**, with `ExternalSignInClockSkew.Allowance`, the two minutes the sign-in packages share. See [section 18](#18-building-blocks-for-sign-in-packages).

### New: `BoundedHttpExchange` and `FollowNoRedirects`
- **A call to another server bounded in size and time, and a named client that follows no redirects.** See [section 18](#18-building-blocks-for-sign-in-packages).

### Changed: the client metadata document fetch's timeout covers the body
- **The OAuth server's fetch of a client ID metadata document** now gives up on a body still arriving after its five seconds, where only the headers were bounded, and keeps its client from following redirects even when the application replaces its handler.

### New: `StoreSweep`
- **The hosted service the OAuth server's sweep is built on, now public.** Derive from it to delete expired rows from a store of your own. See [Sweeping Expired Rows](#sweeping-expired-rows-from-a-store-of-your-own-storesweep). The OAuth server's sweep behaves as before.

### Changed: the IdentityModel packages are at 8.23.0
- **`Microsoft.IdentityModel.JsonWebTokens`, `Microsoft.IdentityModel.Protocols.OpenIdConnect`, `Microsoft.IdentityModel.Tokens` and `System.IdentityModel.Tokens.Jwt` move from 8.19.1 to 8.23.0**, together, so `EasyReasy.Auth.Saml`'s SAML library and this package resolve one aligned set. A mixed set rejects every token this package issues (IDX14102). If you reference any of the four yourself, move it to 8.23.0 too, or drop the reference and take it from this package.

## Migration from 5.17.0

Version 5.18.0 changes two things in the OAuth 2.1 authorization server, and both reach only an app that registers it.

### Changed: `AddOAuthServerEndpoints` returns `OAuthServerEndpoints`
- **It returns one builder per endpoint instead of the `WebApplication`.** Add your own metadata to one endpoint through its builder: a rate limiting policy, a filter, a marker your middleware reads. You no longer match its path. A call that chained on the old return value (`app.AddOAuthServerEndpoints().Map...`) no longer compiles; call `app.Map...` on its own line instead. `Registration` is null when `AllowDynamicClientRegistration` is off.

### Changed: `IOAuthServerStore.DeleteExpiredAsync`, and the server sweeps
- **`IOAuthServerStore` gains `DeleteExpiredAsync(now, clientsRegisteredBefore, cancellationToken)`**, which a store must implement. It deletes expired requests, codes and refresh tokens, at `ExpiresAt <= now`, the same rule the server refuses them by. Then it deletes the clients registered before the cutoff that nothing left names. See [the store](#the-store).
- **The server calls it in a hosted service of its own**, every `SweepInterval` (default 1 hour), with `UnusedClientLifetime` (default `RefreshTokenLifetime`) setting the clients' cutoff. Remove a sweep of your own that deletes these rows. A client-pruning rule of your own now goes in the store method. Clients were kept forever before; now a client registered longer ago than `UnusedClientLifetime` is deleted once its last refresh token expires, and that connection must register again to reconnect. Set `UnusedClientLifetime` longer to keep lapsed clients longer.

## Migration from 5.16.0

Version 5.17.0 adds an OAuth 2.1 authorization server. It is opt-in: its endpoints and tokens exist only once you call `AddEasyReasyOAuthServer`. `[AllowOAuthClients]` works without it, as authorization that requires a signed-in caller of your own; with no server, no connection token passes. Nothing is removed. `AddEasyReasyAuth` now rejects a JWT secret under 32 bytes when it is called, where before it failed on the first token issued. Two more changes reach every app: `IRefreshTokenStore` now extends `IRefreshTokenRotationStore`, which breaks only a store that implements its methods explicitly, and a fix to the refresh race, which asks one thing of an `IRefreshTokenStore`. Both are below.

### New: the OAuth 2.1 authorization server
- **`AddEasyReasyOAuthServer<TStore, THandler>(OAuthServerOptions)`** registers it and **`AddOAuthServerEndpoints()`** maps its endpoints. You implement **`IOAuthServerStore`** (clients, pending requests, codes and refresh tokens, kept apart from `IRefreshTokenStore`) and **`IOAuthGrantHandler`** (approval on your consent page, and the claims on every refresh). **`IOAuthGrantService.RevokeGrantAsync`** ends a connection. See [section 17](#17-oauth-21-authorization-server-mcp-clients-and-other-systems).
- **`EasyReasyClaimTypes.ClientId`**, **`EasyReasyClaim.ClientId`** and **`HttpContext.GetOAuthClientId()`** name and read the `client_id` claim a client's token carries.
- **`[AllowOAuthClients]`** and **`.AllowOAuthClients()`** open an endpoint, or a route group, to connections' tokens: the endpoint authenticates with exactly your JWT bearer and the connection's scheme, and requires a signed-in caller unless it has authorization of its own. A connection's access token carries `Resource` as its audience and is signed with a separate key derived from your secret, so your app's bearer rejects it everywhere else.
- **`OAuthApprovalContext.RequestId`** lets your grant handler make a repeated approval of one request idempotent.

### Changed: `IRefreshTokenStore` extends `IRefreshTokenRotationStore`
- **`IRefreshTokenRotationStore`** holds the four operations creating and rotating a family need (`StoreAsync`, `GetByTokenHashAsync`, `MarkAsConsumedAsync`, `InvalidateFamilyAsync`), moved out of `IRefreshTokenStore`, which now extends it and keeps `InvalidateAllFamiliesForUserAsync`. The OAuth server rotates a client's refresh tokens over the narrow interface, so it implements every member it is given. A store that implements the methods as public members compiles unchanged; one that implements them explicitly (`Task IRefreshTokenStore.StoreAsync(...)`) names `IRefreshTokenRotationStore` instead.

### New: `EasyReasyAuthTypes`
- **`User` (`"user"`) and `ApiKey` (`"apikey"`)**, the auth types the `UserOnly` and `ApiKeyOnly` policies require, as constants. The values are unchanged.

### Changed: a refresh racing an invalidation gives its new token up
- **`RefreshTokenService.RefreshAsync` reads the consumed token again after storing the new one.** If theft detection, a logout or a revocation invalidated the family between the two, the new token is invalidated too and the refresh fails with `TokenInvalidated`, where before the new token outlived the invalidation. A refresh nothing else touches behaves as before.
- **`IRefreshTokenStore.InvalidateFamilyAsync` must mark consumed tokens too**, and commit before it returns, so the read sees it. An implementation that runs `UPDATE ... SET invalidated WHERE family_id = ...`, as section 8 shows, already does. One that skips consumed rows lets the race through as before.
- **`RefreshResult.Success`** now carries nullability attributes, so after checking it the compiler knows `AuthResponse` and `NewRefreshToken`, or `FailureReason`, are set. A `!` you wrote there is no longer needed.

### New: four audit hooks, all defaulted
- **`IAuthAuditLogger`** gains `OnOAuthClientRegistrationAsync`, `OnOAuthAuthorizationAsync`, `OnOAuthTokenAsync` and `OnOAuthRevocationAsync`, each a default no-op, so an existing logger compiles and behaves as before. See [section 10](#10-security-audit-logging-iso-27001-a9--a12).

### Changed, with the server registered: the 401 challenge
- **`AddEasyReasyOAuthServer` sets `JwtBearerOptions.Challenge`**, so every 401 answers `WWW-Authenticate: Bearer resource_metadata="..."`, which is how an MCP client finds the server. An app that set its own challenge keeps it when its `Configure<JwtBearerOptions>` runs after `AddEasyReasyOAuthServer`.

## Migration from 5.15.0

Version 5.16.0 adds a call that starts a session, a home for the library's claim names, and System.Text.Json converters on the WebAuthn options and response types. Nothing is removed. The WebAuthn JSON no longer follows `JsonSerializerSettings.CurrentOptions`, which changes output only for an app that had changed it (below). The one source-level change is for a **custom `IRefreshTokenService` implementation** (rare: most consumers implement only `IRefreshTokenStore` and use the built-in service), which must add `StartSessionAsync`; the member is not default-implemented, as `CreateRefreshTokenWithFamilyAsync` was not in 5.2.0.

### New: `IRefreshTokenService.StartSessionAsync`
- **Starts a session from any sign-in of your own**: creates the refresh token family holding the claims and roles, and issues the first access token the way a refresh issues the next one, with the same lifetime, clock, `"O"` expiry format and `family_id` claim. It returns a **`SessionStartResult`** carrying the `AuthResponse` and the `FamilyId`. See [section 8](#8-refresh-tokens).
- **A sign-in that issues the first access token and the refresh token by hand** can switch to it, so the first token cannot drift from a refreshed one. The hand-written form keeps working. One difference shows on the first token after switching: claims reach it as type and value, as on every refreshed token, so a claim passed with a value type such as `ClaimValueTypes.Integer32` becomes a string.
- It does not run `IRefreshClaimsResolver` and fires no sign-in or refresh audit hook: the sign-in that calls it already resolved the claims and reports the login. Under `SingleSession`, `OnConcurrentSessionsRevokedAsync` still fires when it revokes earlier sessions.

### New: `EasyReasyClaimTypes`
- **`RefreshFamilyId` (`"family_id"`), `TenantId` (`"tenant_id"`) and `AuthType` (`"auth_type"`)**, the claim types the library writes and reads, as constants. The values are unchanged, so tokens issued before and after the upgrade read the same.

### New: the WebAuthn types serialize and bind directly
- **`PublicKeyCredentialCreationOptions` and `PublicKeyCredentialRequestOptions`** can be members of your response models: serialized with any `JsonSerializerOptions`, indented or not, they write exactly the bytes of `ToJson()`. Reading one throws `NotSupportedException`, since the server never reads its options back.
- **`WebAuthnRegistrationResponse` and `WebAuthnAuthenticationResponse`** can be members of your request models: they bind through the same parser as `FromJson`, and a credential that is present but malformed is a `JsonException` carrying the parser's message, so model binding answers 400 rather than 500. A `null` or missing member binds as `null`; check for it. An endpoint that parses `JsonElement.GetRawText()` with `FromJson`, or re-parses `ToJson()` into a `JsonElement`, can bind and return the types directly. See [section 13](#13-webauthn--fido2-second-factor-and-passkey-sign-in).
- **`ToJson()` and `FromJson(string)` stay**, and share the converters' code.

### Changed: the WebAuthn JSON is fixed
- **`ToJson()` no longer reads `JsonSerializerSettings.CurrentOptions`.** WebAuthn fixes its JSON format, so the four types write with fixed settings of their own. For an app that never changed `CurrentOptions` the bytes are identical. For one that did (indentation, a naming policy, a number or null setting), the WebAuthn output was following it and now no longer does, which is the format the browser expects.
- **The 64 KiB bound on a credential counts UTF-8 bytes**, both in `FromJson(string)` and through the converter, where it counted characters. A credential of ASCII text, which is what a browser sends, measures the same either way.
- **`WebAuthnCredentialResponse.ToJson()` is implemented on the base class** and is no longer abstract, so the two credential types share their writing. Calls are unchanged. The base class can no longer be derived from outside the library; its two derived types are the two ceremonies' credentials.

## Migration from 5.14.0

Version 5.15.0 is additive: a second-factor flow built against 5.14.0 compiles and behaves as before. The only change to existing behaviour is the wording of one exception message.

### New: usernameless passkey sign-in
- **`WebAuthnOptionsGenerator.CreateDiscoverableRegistrationOptions` and `CreateDiscoverableAuthenticationOptions`**, and **`WebAuthnVerifier.VerifyDiscoverableRegistration` and `VerifyDiscoverableAuthentication`**: sign-in with a passkey alone, nothing typed. User verification is always required, and the verifier requires the assertion's user handle and compares it with the credential owner's (`byte[]`, the id the passkey was registered with). See [Passkey sign-in (usernameless)](#passkey-sign-in-usernameless) for the flow and the obligations that stay with your application.
- **`WebAuthnAuthenticationFailureReason.UserHandleMissing` and `UserHandleMismatch`**, added after the existing members, so stored numeric values keep their meaning. Only the passkey path reports them; a `switch` over the enum with a throwing default sees them only from that path.
- **`WebAuthnAuthenticationResult.Mode`** (`WebAuthnAuthenticationMode.SecondFactor` or `Discoverable`), set by the verifier on every result. `IAuthAuditLogger.OnWebAuthnAuthenticationAsync` keeps its signature; record `Mode` so a passkey login attempt is not read as a failed second factor.

### Unchanged: the second factor
- **`CreateRegistrationOptions`, `CreateAuthenticationOptions`, `VerifyRegistration` and `VerifyAuthentication`** keep their signatures, their `discouraged` resident key, their refusal of an empty allow-list and their handling of the user handle (not read).
- **The empty allow-list refusal's message** now names `CreateDiscoverableAuthenticationOptions` instead of calling discoverable credentials out of scope. The exception type and `ParamName` are the same.

## Migration from 5.13.1

Version 5.14.0 is additive: no existing signature, option or default changed, and a provider package built against 5.13.1 runs unchanged.

### New: `ExternalAuthResult.FailureDetail`
- **The provider package's own name for a refusal**, set through a new overload `ExternalAuthResult.Failed(provider, reason, attemptedSubject, failureDetail)`. `FailureReason` and its three values are unchanged; the detail tells refusals within one of them apart. **EasyReasy.Auth.Microsoft 1.0.0** sets it on every refusal it makes itself (a refusal by your handler carries none); EasyReasy.Auth.Google sets none, so it stays null there. See [section 10](#10-security-audit-logging-iso-27001-a9--a12).
- **The existing three-parameter `Failed` is kept as its own overload** rather than gaining an optional parameter, so a provider package compiled against it keeps binding to it.

### New: `TimeProviderLifetimeValidator` is public
- **`TimeProviderLifetimeValidator.Create(timeProvider)`** returns the lifetime validator the library installs for bearer tokens, for a `TokenValidationParameters` you build yourself. See [section 16](#16-controlling-the-clock-timeprovider).

### New: `ExternalSignInEndpoint.HandleAsync`
- **The part every identity-provider sign-in endpoint shares**, for a provider package to build its endpoint on: `Cache-Control: no-store`, the `OnExternalAuthAsync` audit record, the access-token cookie and `MarkAuthenticationSucceeded` on success, and 200 with the `AuthResponse` or 401. The provider passes only how it authenticates the caller, so a change to that sequence reaches every provider at once. **EasyReasy.Auth.Google 1.3.0** and **EasyReasy.Auth.Microsoft 1.0.0** use it. See [section 10](#10-security-audit-logging-iso-27001-a9--a12).
- **`ExternalSignInEndpoint.FindMissingServices(services, mapMethodName)`** returns a message for each service `HandleAsync` needs that is not registered, for a provider's startup check to report with its own in one exception.

### New: `HttpContext.SetNoStoreCacheControl()`
- **Sets `Cache-Control: no-store`**, as the built-in endpoints and every provider sign-in endpoint do, for an endpoint of your own that answers with a token or a sign-in URL.

## Migration from 5.13.0

Version 5.13.1 changes nothing unless `QueryStringTokenPaths` or `CookieTokenPaths` is set, and no signature or default changed.

### Fixed: a bearer event handler set in a later `PostConfigure` was dropped
- **A handler set on `options.Events` in a `PostConfigure` registered after `AddEasyReasyAuth` now runs**, for every event, after the handlers you set in `Configure` (and, in `MessageReceived`, before the fallback fills a token). Before, it was accepted and never called. It does not run when your `Configure` handlers already decided the outcome. See [section 14](#14-websocket-connections-token-in-the-query-string).
- **If you moved handlers from `PostConfigure` to `Configure` to make them run**, both places now work.

### Changed: losing the token fallback fails at startup
- **An app that replaced `Events` in a later `PostConfigure` used to lose the fallback silently, and now fails at startup** with an `OptionsValidationException`. The same holds for wrapping the library's events in your own forwarding subclass there, and for setting `EventsType` there. Add your handlers to the existing `options.Events`, or assign your events in `Configure`, where the fallback wraps them.
- **The bearer options are now built when the app starts.** With either option set, your `Configure<JwtBearerOptions>` and `PostConfigure<JwtBearerOptions>` run at startup rather than on the first request, so an exception they throw stops the app there.
- **`EventsType` set in a `Configure` now fails as an `OptionsValidationException` at startup**, with the same message, instead of an `InvalidOperationException` on the first request.

## Migration from 5.12.0

Version 5.13.0 is additive: one option, off by default. With `CookieTokenPaths` empty, no cookie is read or written, the built-in endpoints answer exactly as before, and no existing signature or default changed.

### New: `EasyReasyAuthOptions.CookieTokenPaths`
- **Path prefixes on which a `GET` or `HEAD` request may carry its token in the `__Secure-access_token` cookie**, so a browser can open a protected file in a new tab without a public download link. See [section 15](#15-opening-files-in-a-new-tab-token-in-a-cookie) for the rules and for what stays with your application.
- **The built-in login, refresh and logout endpoints set and clear the cookie** when the option is on, and so does `/api/auth/google` from **EasyReasy.Auth.Google 1.2.0**, which depends on this version. The JSON responses are unchanged.
- **A malformed or nested prefix fails at startup.** Validation only applies to entries you add, so an existing configuration cannot start failing.

### New: `HttpContext.SetAccessTokenCookie`, `TrySetAccessTokenCookie`, `ClearAccessTokenCookie` and `IsAccessTokenCookieEnabled`
- **If you serve your own sign-in, refresh or logout endpoints,** call `SetAccessTokenCookie` wherever you issue an access token to a browser and `ClearAccessTokenCookie` wherever you end or refuse a session. Where the session is already committed, as after a refresh, use `TrySetAccessTokenCookie`, which logs and expires the cookie instead of throwing when the token is too large for it. All three throw when the option is off; ask `IsAccessTokenCookieEnabled()` first in code that runs either way.

### Changed: the query-string fallback shares one events wrapper with the cookie
- **No behaviour change for a query-string token.** The `JwtBearerOptions.EventsType` error now names whichever of `QueryStringTokenPaths` and `CookieTokenPaths` is set.

## Migration from 5.11.0

Version 5.12.0 is additive: no existing signature, option or default changed, and every 401 that counted towards the progressive delay before still counts.

### New: refusing an authenticated caller without growing the delay
- **`HttpContext.RefuseAuthenticatedCaller()`** answers 401 to a caller whose token validated but whom your app refuses because of the account's state, such as a deactivated account. `ProgressiveDelayMiddleware` neither counts such a 401 nor clears the IP's existing count, provided the request carries an authenticated principal. See [Progressive Delay Middleware](#progressive-delay-middleware).
- **If you answer such requests with a bare 401 today, switch to this call**, or each of those requests keeps counting as a failed credential from the caller's IP.

## Migration from 5.10.0

Version 5.11.0 is additive: `AesGcmSecretCipher` can rotate its key. The single-key constructor writes and opens version 1 envelopes exactly as before, no existing signature changed, and `ISecretCipher`'s members are unchanged, so your own implementations of it still compile.

### New: key rotation in `AesGcmSecretCipher`
- **A keyring constructor**, `AesGcmSecretCipher(keys, currentKeyId, versionOneKeyId)`, seals version 2 envelopes that record the id of the sealing key, and opens envelopes sealed by any key it holds. Version 1 envelopes open with the key `versionOneKeyId` names. See [Rotating the encryption key](#rotating-the-encryption-key) in section 12 for the walkthrough.
- **`IRotatableSecretCipher`**, which `AesGcmSecretCipher` implements: `CurrentKeyId`, `IsStale` and `ReEncrypt`, for finding values sealed by an older key and moving them to the current one.
- **`SecretCipherKey`**, a key and its id.

### Changed: the single-key cipher also opens version 2 envelopes
- **`new AesGcmSecretCipher(key)` opens a version 2 envelope with its one key, whatever its key id**, so rolling back from a keyring to a single key does not strand values written in between. Before, such an envelope failed with "Unsupported ciphertext envelope version 2". One sealed by another key still fails the tag check.
- **Upgrade every instance before any of them uses a keyring.** 5.10.0 and earlier reject version 2 envelopes.

## Migration from 5.9.0

Version 5.10.0 is additive: the WebAuthn options generator can hand a credential's stored transports back to the browser. Nothing was removed and no existing signature changed, and options built from credential ids are written exactly as before.

### New: `WebAuthnCredentialReference` and an overload of each options method
- **`CreateAuthenticationOptions(IEnumerable<WebAuthnCredentialReference>, …)` and `CreateRegistrationOptions(user, userVerification, IEnumerable<WebAuthnCredentialReference>, …)`** write each credential's `transports` into its `allowCredentials` or `excludeCredentials` entry, so the browser can go straight to the authenticator the user enrolled. See [section 13](#13-webauthn--fido2-second-factor-and-passkey-sign-in).
- **`PublicKeyCredentialDescriptor.Transports`**, omitted from the JSON when null, which is what a credential handed in by id alone, or with no transports stored, gets.
- **If you built the authentication options by hand to include transports**, delete that and pass `WebAuthnCredentialReference`s instead.

### Watch: a literal `null` passed positionally for the excluded credentials is now ambiguous
- **`CreateRegistrationOptions(user, uv, null, …)` stops compiling with `CS0121`**, since `null` fits both overloads. Calls that leave `excludeCredentialIds` out, name it, or pass a typed value are unaffected; the fix for the rest is to drop the `null` or name the parameter. Compiled binaries are unaffected.
- **`CreateAuthenticationOptions(null, …)` is ambiguous too**, but it already threw `ArgumentNullException` at runtime, so no working call changes.

## Migration from 5.8.1

Version 5.9.0 lets one registered `TimeProvider` drive token issuing, refreshing and validation. With no `TimeProvider` of your own registered, the clock is the system clock as before, and no existing constructor or signature changed.

### New: the registered `TimeProvider` is the library's clock
- **`AddEasyReasyAuth` and `AddRefreshTokenService` register `TimeProvider.System` if nothing else is registered**, and every token clock reads the registered one. See [section 16](#16-controlling-the-clock-timeprovider).
- **New constructors**: `JwtTokenService(secret, issuer, audience, timeProvider)`, and a `RefreshTokenService` constructor that takes every parameter explicitly, with `timeProvider` last. The existing constructors read the system clock.

### Changed: token lifetime is validated by the library's lifetime validator
- **`AddEasyReasyAuth` now sets `TokenValidationParameters.LifetimeValidator`**, because JwtBearer's own lifetime check ignores the registered clock. On the system clock it accepts and rejects exactly what IdentityModel's check did, with the same exception types, properties and IDX-coded messages, which a differential test pins. The one observable difference: these exceptions no longer pass through IdentityModel's own logging.
- **If you set `LifetimeValidator` yourself, or replace `TokenValidationParameters`, in a `Configure<JwtBearerOptions>` registered after `AddEasyReasyAuth`, yours still wins**, as before. It just won't follow a fake clock.
- **Watch: a test suite that already registers a fake `TimeProvider` now moves token lifetimes too.** Bearer validation reads it, so tokens minted elsewhere on real time — for example by `new JwtTokenService(secret)` — are judged against the fake clock. A `FakeTimeProvider` left at its default start (2000-01-01) makes them all not-yet-valid (401). Mint those tokens from the registered `IJwtTokenService`, or start the fake clock at the real time.

## Migration from 5.8.0

Version 5.8.1 is a fix: installing `EasyReasy.Auth` alone now authenticates the tokens it issues. Nothing in the API changed.

### Fixed: tokens were rejected unless you installed `Microsoft.IdentityModel.JsonWebTokens` yourself
- **The cause was a version skew inside the package's dependencies.** `Microsoft.AspNetCore.Authentication.JwtBearer` brings `Microsoft.IdentityModel.JsonWebTokens`, `System.IdentityModel.Tokens.Jwt` and the `Protocols` packages at an older version than the `Microsoft.IdentityModel.Tokens` this package references, and the mixed set fails to read every token (IDX14102), so every request got 401.
- **The whole IdentityModel family now resolves at one version from this package alone**, and a test fails if they drift apart.
- **If you followed the earlier README and added `Microsoft.IdentityModel.JsonWebTokens` yourself, remove that reference.** At any version other than the one this package references, it splits the family again: older fails restore with a package downgrade (NU1605), and newer lifts some of the family without the rest.
- **`EasyReasy.Auth.Google` 1.1.1** depends on this version, so a consumer who installs only that package gets the fix too.

## Migration from 5.7.0

Version 5.8.0 is additive: one option, off by default. No behaviour changed for a consumer who does not set it, nothing was removed or resigned, and no endpoint or wire format is touched.

### New: `EasyReasyAuthOptions.QueryStringTokenPaths`
- **Path prefixes on which the bearer token may arrive in the `access_token` query string**, for WebSocket connections from a browser. See [section 14](#14-websocket-connections-token-in-the-query-string) for the rules and for what stays with your application.
- **If you patched `JwtBearerOptions.Events` yourself to do this**, delete that patch and list the paths here instead. Keeping both is harmless — your handler runs first and the library only fills a token yours left unset — but it is two implementations of one rule.
- **A malformed prefix now fails at startup.** Validation only applies to entries you add, so an existing configuration cannot start failing.

## Migration from 5.6.0

Version 5.7.0 is additive: a WebAuthn/FIDO2 second factor, and two audit hooks for it. No behaviour changed, nothing was removed or resigned, and no existing endpoint or wire format is touched. Most of what it adds is prefixed `WebAuthn` or `PublicKeyCredential` and cannot collide; the two names that are not are below.

### Watch: `AuthenticatorSelectionCriteria` and `CoseAlgorithm` are added unprefixed
- **Both are spec names, which is exactly what makes them collision-prone.** A consumer who already has WebAuthn scaffolding of their own likely declares an `AuthenticatorSelectionCriteria` — it is the dictionary name WebAuthn itself uses — and a project that parses COSE keys may well have a `CoseAlgorithm`.
- **The symptom is `CS0104` (ambiguous reference)**, in any file that `using`-imports both your namespace and `EasyReasy.Auth`, the same shape as the `Base32` collision noted under 5.5.0 below. A type declared in the file's *own* namespace keeps winning silently instead, since the enclosing namespace is searched before any `using`.
- **The fix is an alias in the affected files** — `using AuthenticatorSelectionCriteria = YourNamespace.AuthenticatorSelectionCriteria;` — or deleting yours if this package's now covers it.

### New: WebAuthn/FIDO2 ceremony verification
- **`WebAuthnRelyingParty`, `WebAuthnOptionsGenerator` and `WebAuthnVerifier`**, covering both ceremonies end to end for a second factor: the options a browser is handed, and the verification of what it posts back. See [section 13](#13-webauthn--fido2-second-factor-and-passkey-sign-in) for the whole flow and for the obligations that stay with your application.
- **Scoped deliberately.** Second factor only, attestation `none` only, ES256 and RS256 only. Passwordless and discoverable-credential flows are not supported, and an empty allow-list — which is how that mode is spelled — is rejected rather than accepted as meaning something else.
- **Nothing is stored or resolved by the library.** `WebAuthnVerifier` is a pure function of its arguments, so it takes no `HttpContext`, no DI and no credential store. Registering anything is unnecessary; construct it where you need it.

### New: two audit hooks, both defaulted
- **`IAuthAuditLogger.OnWebAuthnRegistrationAsync` and `OnWebAuthnAuthenticationAsync`**, defaulted like `OnExternalAuthAsync`, so an existing logger keeps compiling and running untouched.
- **Invoked by you, not by the library.** Half of each ceremony runs in the browser, so this package ships no endpoint for either one; call the hook after verifying. A failed second factor is the record an intrusion is most likely to show up in, which is what the failure-reason enums exist for.

### Changed: two internal token generators now share one base64url implementation
- **`RefreshTokenService` and `SecurePasswordResetTokenHandler` each hand-rolled the same base64url encoding; both now call the `Base64UrlEncoding` this package uses for the WebAuthn JSON contract.** The generation moved home — **no token's shape changed**. The encoding is byte-identical for every input, which a test asserts against the old expression rather than against the new helper, so tokens issued by 5.6.0 and earlier stay valid and nothing stored needs rewriting or re-hashing.
- **Nothing to do on upgrade.** This is noted only because it touches code that issues live credentials, and a change there deserves saying out loud even when it is a no-op.

## Migration from 5.5.0

Version 5.6.0 is additive: three pieces of spec-defined, policy-free TOTP support code that every consumer of the 5.4.0 MFA primitives had to write before those primitives were usable. No behaviour changed, nothing was removed or resigned, and no endpoint or wire format is touched. The one thing to watch is a name collision, below.

### New: `Rfc6238TotpGenerator.GenerateSecret()`
- **A static method returning a fresh 20-byte secret**, replacing the `RandomNumberGenerator.GetBytes(20)` call and its justifying comment that each consumer wrote for itself. RFC 4226 §4 requires at least 128 bits and recommends 160 — the output length of HMAC-SHA1, and what authenticator apps assume.
- **The size is fixed, not a parameter.** Unlike the digit count and the time-step, the secret's length is never consulted by validation, so it is not instance configuration. There is also nothing for a knob to buy: a shorter secret is weaker, and a longer one adds no strength an HMAC-SHA1 key can use.

### New: `Rfc6238TotpGenerator.BuildProvisioningUri(issuer, accountName, secret)`
- **An instance method building the `otpauth://totp/…` Key URI** an authenticator app scans, base32-encoding the secret and URI-escaping the `issuer:accountName` label and the `issuer` parameter.
- **It emits the instance's own digits and period.** A hand-built URI typically hardcodes `algorithm=SHA1&digits=6&period=30`; construct the generator with a different `digits` or `stepSeconds` and that URI keeps advertising the defaults while the validator uses the instance values, with nothing to warn you but codes that never match. Calling this method closes that gap structurally. **If you replace a hand-rolled builder with it, keep passing the same `issuer` string your builder used** — the label and issuer are what an authenticator app displays, so a changed value shows up as a differently-named entry for anyone who re-enrolls.
- **It rejects what would silently corrupt the URI**: `ArgumentNullException` on a null `issuer` or `accountName`, and `ArgumentException` on an empty or whitespace one, on an empty `secret`, and on a `:` inside either string, since the colon is the label separator.

### New: `Base32` — RFC 4648 codec, and the one source-level break to watch
- **`public static class Base32` with `Encode(ReadOnlySpan<byte>)` and `Decode(string)`**, a generic codec with no MFA-specific behaviour. `Encode` covers both halves of what enrollment shows the user — the URI's `secret=` parameter and the hand-typed secret — and `Decode` the reverse direction, a secret pasted back in from an imported enrollment or a recovery flow.
- **`Decode` is lenient about presentation and strict about content, both by contract.** Lenient: whitespace ignored wherever it appears (the space-grouped layout authenticator apps display decodes as shown), trailing `=` padding tolerated, alphabet matched case-insensitively, empty array for input carrying no base32 characters. Strict: `FormatException` on an out-of-alphabet character, on a character count no encoding could have produced, and on a final character carrying bits past the last whole byte. The two halves go together — a human types this input, so how it is spaced or cased must not matter, while a dropped character must fail loudly rather than decode into a different secret that surfaces later as an unexplained wrong code.
- **The padding-bit rule costs a conforming caller nothing.** An encoder zero-fills the bits after the last whole byte, so a canonical secret never trips it — a 160-bit TOTP secret is 32 characters with no leftover bits at all. What it catches is the truncated or mistyped input that has a producible length and would otherwise decode to a silently wrong key. What it refuses is a non-conforming encoder's garbage in those bits, which RFC 4648 §3.5 says a decoder may reject.
- **A consumer whose own `Base32` is `using`-imported into a file that also has `using EasyReasy.Auth;` gets `CS0104` (ambiguous reference) on upgrade** — which is the exact shape of a project that wrote one for TOTP and keeps it in a codecs namespace of its own. (A `Base32` declared in the file's *own* namespace keeps winning silently instead, since the enclosing namespace is searched before any `using`.) **The fix is to delete your copy in the same commit as the upgrade**; that is the point of the addition. If you need to keep yours, `using Base32 = YourNamespace.Base32;` in the affected files disambiguates without touching either type.

## Migration from 5.4.0

Version 5.5.0 changes wire behaviour in two places: the two built-in credential endpoints answer a request that carries no credentials with a `400`, and the progressive-delay middleware no longer treats every non-401 response as a reason to forget an IP's accumulated failures. No API was removed or resigned; the one source-level change to watch is the new enum members, below.

### Changed: a credential-less request is a 400, not a 401
- **`POST /api/auth/login`** answers `400 Bad Request` with a validation problem when `username` or `password` is absent or empty, and **`POST /api/auth/apikey`** does the same when `apiKey` is absent or empty. Previously the null bound straight through to `IAuthRequestValidationService`, which looked it up, found nothing, and the endpoint wrote a bare 401 — naming wrong credentials as the cause of a request that never became an authentication attempt.
- **`IAuthRequestValidationService` is not called on that path**, so a validation service no longer receives a request whose non-nullable `Username` / `Password` / `ApiKey` is null at runtime. A consumer that counts failed attempts *inside* its validation service therefore stops counting these requests with no change on its part. **A consumer that counts them in its `IAuthAuditLogger` must exclude the two new failure reasons itself** — the hook still fires, with `Success == false`. See Section 10.
- **The `errors` keys are the wire field names** (`username`, `password`, `apiKey`) — the names the endpoint publishes, now pinned on the request models with `[JsonPropertyName]` so they cannot drift from a property rename. `Cache-Control: no-store` is on this 400 as it is on the 401. This describes the 400 the *endpoint* returns: a body that fails to bind at all (empty, unparseable, or a bare `null`) is rejected by the framework before the endpoint runs, so it carries neither the header nor an audit row.
- **Only the emptiness of the field changed meaning.** A whitespace-only value is a value the caller supplied: it still goes on to the validation service and takes the ordinary 401. An unknown user, a wrong password and a locked account all keep the same reasonless 401, indistinguishable from each other.
- **The request models' nullability is unchanged.** `Username`, `Password` and `ApiKey` stay non-nullable, and the endpoint refusing the null is what makes those declarations true downstream. (The models did gain the wire-name constants below.)

### New: the wire field names as constants
- **`LoginAuthRequest.UsernameFieldName` / `PasswordFieldName` and `ApiKeyAuthRequest.ApiKeyFieldName` / `ClientIdFieldName`** expose the JSON names the endpoints key their `errors` object by, so a consumer matching on those keys can reference the constant instead of a string literal. The same constants exist on the `EasyReasy.Auth.Client` copies of both models.

### New: a failure reason for the credential-less request
- **`LoginFailureReason.MissingCredentials`** and **`ApiKeyAuthFailureReason.MissingKey`** flow to `IAuthAuditLogger.OnLoginAsync` / `OnApiKeyAuthAsync` on the 400 path, which still fires exactly once so the audit trail keeps a row for the attempt. The result carries the attempted identifier when the request supplied one (a login missing only its password reports the username) and `null` when the identifier is what was missing.
- **A consumer mapping these enums exhaustively needs a new arm.** A `switch` *statement* with a `default`, or a `switch` *expression* with a `_` arm, keeps compiling untouched. A `switch` expression without one now warns `CS8509` — which is an error under `TreatWarningsAsErrors`. Both members are appended after `Other`, so the numeric value of every existing member is unchanged.

### Changed: only a successful authentication clears the progressive-delay failure count
- **`ProgressiveDelayMiddleware` now clears an IP's accumulated failure count only for a request that authenticated the caller.** It previously cleared on any response that was not a 401 — which let an attacker reset the delay between guesses with a request that is free to make and authenticates nobody: a 404, a credential-less 400, or a call to the anonymous logout endpoint this library maps by default, which always answers 204. A 401 still increments the count; every other outcome leaves it as it stands.
- **New `HttpContext.MarkAuthenticationSucceeded()`** is how an endpoint reports that it issued a token. The built-in credential and refresh endpoints call it themselves. **If you map your own token-issuing endpoint, call it there too**, or a successful login through that endpoint will no longer clear the count. Reading the flag back is `HttpContext.HasAuthenticationSucceeded()`.
- **Nothing to configure.** `ProgressiveDelayOptions` is unchanged. Legitimate traffic that interleaves other responses between logins will see the delay persist where it used to reset — the intended behaviour, since only a successful authentication proves the caller is not guessing.

### New: the 400 is in the OpenAPI document
- **The two credential endpoints declare their `200`, `400` and `401` responses**, so consumers generating a client from the spec see the validation problem. The refresh and logout endpoints are unannotated as before.

## Migration from 5.1.0

Version 5.2.0 is additive. Existing callers using the built-in `RefreshTokenService` compile and behave identically. The new capability is targeted retirement of a single prior refresh-token family at token re-issue. See Section 9 "Targeted session supersession on re-issue".

### New: name and retire a prior family at re-issue
- **`IRefreshTokenService.CreateRefreshTokenWithFamilyAsync`** returns a `RefreshTokenCreationResult` carrying both the `RawToken` and the generated `FamilyId`. The existing `CreateRefreshTokenAsync` is unchanged — it now delegates to this single shared code path and returns `result.RawToken`.
- **`EasyReasyClaim.RefreshFamilyId` / `HttpContext.GetRefreshFamilyId()`** read the `family_id` claim. The refresh path injects this claim authoritatively from the server-side family id on every refresh, so it is stable across rotations and cannot be spoofed via stored claims.
- **`IRefreshTokenService.RetireFamilyAsync(familyId, subject?, httpContext?, ct)`** retires exactly one family (other devices stay live). Null/whitespace family id is a no-op. When a non-empty family id is retired and an audit logger is registered, it fires the new hook.
- **New `IAuthAuditLogger.OnSessionSupersededAsync(httpContext, FamilyRetirementResult)` hook** reports the supersession. It has a default no-op implementation, so existing audit loggers are unaffected. Distinct from `OnLogoutAsync` (a real logout) and `OnConcurrentSessionsRevokedAsync` (global single-session enforcement).

**Rollout is safe with no consumer action.** Access tokens minted before 5.2.0 carry no `family_id`, so `GetRefreshFamilyId()` returns `null` and `RetireFamilyAsync(null)` is a clean no-op. Existing sessions self-heal — each gains the `family_id` claim on its next refresh. A consumer that wants the claim on the very first (login) access token starts the session with `StartSessionAsync` (5.16.0), which issues that token the way a refresh does; see [section 8](#8-refresh-tokens).

**`IRefreshTokenService` gains two methods; nothing else changes.** No `IRefreshTokenStore`, DI-registration, or wire-format changes, and the new `IAuthAuditLogger` member is a default-method addition so existing audit loggers keep compiling. The two new `IRefreshTokenService` methods are *not* default-implemented, so a **custom `IRefreshTokenService` implementation** (rare — most consumers implement only `IRefreshTokenStore` and use the built-in service) must add `CreateRefreshTokenWithFamilyAsync` and `RetireFamilyAsync`.

## Migration from 5.0.0

Version 5.1.0 is additive — no breaking changes. Existing callers compile and behave identically. The new capability is opt-in single-session enforcement.

### New: `ConcurrentSessionPolicy`
- **New optional `concurrentSessionPolicy` parameter** on `AddRefreshTokenService<TStore>` (and the `RefreshTokenService` constructor). Defaults to `ConcurrentSessionPolicy.AllowMultiple`, which is identical to 5.0.0 behaviour — no limit on concurrent sessions.
- **`ConcurrentSessionPolicy.SingleSession`** makes each new login revoke the subject's existing sessions so only the newest stays live. See Section 9 "Logout and Bulk Session Revocation → Single-session enforcement" for the contract, its relationship to `InvalidateAllSessionsAsync`, and the concurrency caveat.
- **New `IAuthAuditLogger.OnConcurrentSessionsRevokedAsync` hook** fires when a login revokes one or more prior sessions under `SingleSession`. It has a default no-op implementation, so existing audit loggers are unaffected. It is deliberately distinct from `OnSessionsInvalidatedAsync` (explicit bulk revocation) so the automatic, login-driven revocations can be audited as their own event.
- **No interface or signature changes** to `IRefreshTokenStore`, `IRefreshTokenService`, `RefreshResult`, or the wire format. The new hook is a default-method addition to `IAuthAuditLogger`, so existing implementations keep compiling.

## Migration from 4.0.0

Version 4.1.0 is additive — no breaking changes. Existing callers compile and behave identically. The new capability is one optional DI service: `IRefreshClaimsResolver`, which lets consumers re-evaluate claims and roles on every refresh or deny a refresh outright.

### New: `IRefreshClaimsResolver`
- **Opt-in DI service.** Register an implementation before `AddRefreshTokenService<TStore>` and the refresh path picks it up automatically. Without a registration, refresh behaviour is identical to 4.0.0 — stored claims and roles are replayed verbatim onto the new tokens.
- **Use cases.** Mid-session password expiry enforcement (e.g. 21 CFR Part 11 §11.300), mid-session role demotion, mid-session account disable. See Section 8 "Refresh Tokens → Mid-session re-evaluation" for the full contract and an example implementation.
- **New `RefreshFailureReason.DeniedByResolver`** distinguishes a consumer-driven deny from theft, expiry, or invalidation. It flows through `IAuthAuditLogger.OnRefreshAsync` like every other refresh failure.
- **New `RefreshFailureReason.ResolverError`** is emitted to `IAuthAuditLogger.OnRefreshAsync` when a resolver throws, so the audit trail records every refresh outcome including faults (ISO 27001 A.12.4.1). The original exception still propagates out of `RefreshAsync` with its original stack trace, so consumer exception-handling middleware is unaffected.
- **No interface or signature changes.** `IRefreshTokenService`, `IRefreshTokenStore`, `RefreshResult`, and the wire format are all unchanged.

## Migration from 3.x

Version 4.0.0 introduces breaking changes. All are in service of structured results that flow into `IAuthAuditLogger` — the new optional DI service that backs ISO 27001–style security audit logging.

### Validation Service
- **`IAuthRequestValidationService` return types changed**:
  - `ValidateLoginRequestAsync` now returns `Task<LoginResult>` (was `Task<AuthResponse?>`).
  - `ValidateApiKeyRequestAsync` now returns `Task<ApiKeyAuthResult>` (was `Task<AuthResponse?>`).
- **Both result types carry an `AttemptedSubject` / `AttemptedClientId`** that must be populated even on failure when knowable (e.g. `UnknownUser`, `UnknownKey`) so audit logs can attribute failed authentication attempts to an identifier. See Section 10 "Security Audit Logging".
- **Neither result type carries the raw credential** (password / API key). Consumers logging the result cannot accidentally leak secrets.

Migration shape:
```csharp
// Before
return valid ? new AuthResponse(...) : null;

// After
return valid
    ? LoginResult.Succeeded(new AuthResponse(...), user.Id)
    : LoginResult.Failed(LoginFailureReason.InvalidCredentials, attemptedSubject: user.Id);
```

### Refresh Token Store
- **`IRefreshTokenStore.InvalidateAllFamiliesForUserAsync`** is a new required method and returns `Task<int>` (count of families invalidated), flowing into `SessionRevocationResult.InvalidatedFamilyCount`. Typical SQL: `UPDATE refresh_tokens SET invalidated = true WHERE subject = @subject AND invalidated = false` — return the distinct-family count.
- **All `IRefreshTokenStore` methods now take `CancellationToken cancellationToken = default`**: `StoreAsync`, `GetByTokenHashAsync`, `MarkAsConsumedAsync`, `InvalidateFamilyAsync`. Callers relying on the default value require no changes; custom implementations must add the parameter.

### Refresh Token Service
- **`IRefreshTokenService.LogoutAsync` and `IRefreshTokenService.InvalidateAllSessionsAsync` are new additions in 4.0.0** (not renames of pre-3.x methods). Custom implementations of `IRefreshTokenService` must add both — the built-in `RefreshTokenService` already implements them.
- **`RefreshAsync` signature changed**: `Task<RefreshResult> RefreshAsync(string refreshToken, IJwtTokenService jwtTokenService, HttpContext? httpContext = null, CancellationToken cancellationToken = default)`. The new `httpContext` parameter flows into `IAuthAuditLogger.OnRefreshAsync`; pass `null` for programmatic refreshes. Existing positional callers of just `(refreshToken, jwtTokenService)` compile unchanged.
- **`LogoutAsync` signature**: `Task<LogoutResult> LogoutAsync(string? refreshToken, HttpContext? httpContext = null, CancellationToken cancellationToken = default)`. The built-in endpoint still returns `204` on the wire; the structured result flows into `IAuthAuditLogger.OnLogoutAsync`. `refreshToken` is nullable — null/empty is a no-op. `httpContext` is null when called programmatically.
- **`InvalidateAllSessionsAsync` signature**: `Task<SessionRevocationResult> InvalidateAllSessionsAsync(string subject, CancellationToken cancellationToken = default)`. Returns the count of families invalidated, fed into `IAuthAuditLogger.OnSessionsInvalidatedAsync`.
- **`CreateRefreshTokenAsync` now takes `CancellationToken cancellationToken = default`**. Existing callers are unaffected; custom implementations must add the parameter.

### Auth Endpoints
- **`AddAuthEndpoints` signature extended**: new `bool allowLogout = true` parameter controls the `POST /api/auth/logout` endpoint. **Breaking for existing callers who did not register `IRefreshTokenService`**: because the default enables logout, `AddAuthEndpoints` will throw at startup unless you either register a refresh token service (`builder.Services.AddRefreshTokenService<MyStore>()`) or explicitly opt out with `allowLogout: false`.
- **`AddAuthEndpoints` startup validation is now conditional**: the check for `IAuthRequestValidationService` only fires when `allowApiKeys || allowUsernamePassword`; the check for `IRefreshTokenService` only fires when `allowRefresh || allowLogout`. A caller enabling only one endpoint family no longer needs to register services for the other.
- **Refresh and logout endpoints now honour `HttpContext.RequestAborted`**: a client disconnect cancels the in-flight token operation.
- **Audit hooks are split between the endpoint layer and the service layer**: `OnLoginAsync` and `OnApiKeyAuthAsync` are invoked by the endpoint (because `IAuthRequestValidationService` is consumer-implemented and cannot be guaranteed to call the hook). `OnRefreshAsync`, `OnLogoutAsync`, and `OnSessionsInvalidatedAsync` are invoked inside `RefreshTokenService`, so both HTTP and programmatic callers trigger them uniformly. See `IAuthAuditLogger` remarks.

### New: `IAuthAuditLogger`
- Opt-in DI service with default no-op methods — implement only what you need. See Section 10 "Security Audit Logging" for the full hook list and an example implementation. Registering one does not change wire behaviour; it only enables audit records.
- **Register as singleton or scoped.** `RefreshTokenService` captures the logger at construction time, and the library registers the service as scoped — so both singleton and scoped loggers work correctly. Transient is wasteful but harmless. The only broken shape is a logger with a shorter lifetime than `IRefreshTokenService` itself, which in practice can only happen if you re-register the service as singleton while keeping a scoped logger.

## Migration from 2.x

Version 3.0.0 introduces breaking changes:

### Password Hashing
- **`IPasswordHasher` signature changed**: The `username` parameter has been removed from both `HashPassword` and `ValidatePassword`. Password hashing now uses only the password with a cryptographic random salt.
- **V2/V3 hashes are no longer verifiable**: The new V4 hash format is the only supported format. Existing password hashes cannot be verified with this version.
- **Migration path**: Use the new `IPasswordResetTokenHandler` to implement a password reset flow. Existing users with old hashes will need to reset their passwords through this mechanism.

### Configuration API
- **`AddEasyReasyAuth` signature changed**: The `issuer`, `registerJwtTokenService`, and `clockSkew` parameters have been replaced by an `Action<EasyReasyAuthOptions>` lambda. Update calls like `AddEasyReasyAuth(secret, issuer: "x")` to `AddEasyReasyAuth(secret, o => { o.Issuer = "x"; })`.
- **`UseEasyReasyAuth` signature changed**: The `enableProgressiveDelay` and `trustedProxyCount` parameters have been replaced by an `Action<ProgressiveDelayOptions>` lambda. Update calls like `UseEasyReasyAuth(trustedProxyCount: 2)` to `UseEasyReasyAuth(o => { o.TrustedProxyCount = 2; })`.

### Behavioral Changes
- **Clock skew reduced**: Default clock skew is now 30 seconds (was 5 minutes). Tokens that expired within the last 5 minutes may now be rejected. Increase `ClockSkew` in options if this causes issues.
- **`MarkAsConsumedAsync` return type**: Changed from `Task` to `Task<bool>` to support atomic consumption. Update your `IRefreshTokenStore` implementations accordingly.

---

**Scope of the OAuth server:** its OAuth 2.1 authorization server (section 17) covers what MCP clients need, not the whole OAuth ecosystem: there is no OpenID Connect, token introspection or signing-key rotation, and consent is a page and a grant handler you write. 