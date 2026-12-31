# CLAUDE.md

This file provides guidance to Claude Code (claude.ai/code) when working with code in this repository.

## Project Overview

EasyReasy is a collection of independent .NET 10 NuGet packages sharing a common philosophy: type-safe, self-documenting APIs with startup-time validation. Each package is a class library published to NuGet, but for one npm package written in TypeScript, `EasyReasy.Plugins.Build`. There is no runnable application here — only libraries and their tests.

## Build & Test Commands

```bash
dotnet build                                    # Build entire solution
dotnet test                                     # Run all tests
dotnet test EasyReasy.Auth.Tests                # Run tests for a specific project
dotnet test --filter "FullyQualifiedName~ClassName.MethodName" EasyReasy.Auth.Tests  # Run a single test
```

The npm package in `EasyReasy.Plugins.Build` has its own commands, run in its folder and by CI's `plugin-build` job:

```bash
npm ci && npm run build && npm test
```

CI's main test job skips every `*IntegrationTests` class. The exceptions run in jobs of their own. The `*KeycloakIntegrationTests` run against a Keycloak container in the `keycloak` job of `tests.yml`, and in `publish.yml` before a package with a real sign-in flow is packed (`publish.yml` lists them). Without `KEYCLOAK_URL` they are inconclusive, so a plain `dotnet test` passes without Keycloak. The `PluginBuildIntegrationTests`, which build a plugin with the npm package and load it with `EasyReasy.Plugins`, run in the `plugin-build` job, and are inconclusive where the npm package's own packages are not installed. `.github/scripts/keycloak.sh` holds the image, port and admin, and how the tests are run:

```bash
export KEYCLOAK_PORT=18080   # optional, default 8080; export it so start, wait and test all use it
.github/scripts/keycloak.sh start && .github/scripts/keycloak.sh wait
dotnet build -c Release && .github/scripts/keycloak.sh test EasyReasy.Auth.OpenIdConnect.Tests
.github/scripts/keycloak.sh test EasyReasy.Auth.Saml.Tests
```

Pushing a tag `<package>-v<version>` publishes that package through `publish.yml`, and the version must match the csproj's. A prerelease's tag carries its `<VersionSuffix>` too: `auth-openidconnect-v1.0.0-preview.1`. The npm package's tag, `plugin-build-v<version>`, goes through `publish-npm.yml` instead and must match its `package.json`. A breaking change ships as a minor version, with a "Migration from" section in the package's README saying what breaks and what to do.

## Solution Structure

Each .NET library project has a corresponding test project; the npm package has its tests in its own `test` folder:

| Library | Purpose | Dependencies |
|---------|---------|-------------|
| `EasyReasy` | Core resource management (embedded/file resources) | — |
| `EasyReasy.ByteShelfProvider` | Remote resource provider via ByteShelf | `EasyReasy` |
| `EasyReasy.EnvironmentVariables` | Typed environment variable validation & retrieval | — |
| `EasyReasy.Auth` | JWT auth, claims middleware, password hashing, TOTP/base32/secret-cipher MFA primitives, WebAuthn/FIDO2 second factor and passkey sign-in, query-string tokens for WebSockets, path-scoped cookie tokens for files opened in a new tab, refresh tokens in an HttpOnly cookie for browser sessions (one shared scoped-cookie primitive, a session writer every issuer ends in, transport chosen per endpoint by `WithRefreshTokenCookie` metadata), an OAuth 2.1 authorization server with app-owned consent and store, a hosted sweep of expired rows for app-owned stores, and the building blocks browser-redirect sign-in packages share (`FlowBindingCookie`, `JsonSealer`, `SecureBrowserAddress`, `ExternalSignInFreshness` with the shared `ExternalSignInClockSkew`, the app-owned `ICompletedFlowStore` that makes a flow complete once, `BoundedHttpExchange` and `FollowNoRedirects` for calls to providers, the startup service check) (ASP.NET Core) | — |
| `EasyReasy.Auth.Client` | Lightweight HTTP client for Auth servers | — |
| `EasyReasy.Auth.Google` | Google Sign-In integration for EasyReasy.Auth | `EasyReasy.Auth` |
| `EasyReasy.Auth.OpenIdConnect` | Sign-in with any OpenID Connect provider through the server-side code flow with PKCE, for EasyReasy.Auth: providers resolved per request by the app, and the public code flow engine a provider package builds on | `EasyReasy.Auth` |
| `EasyReasy.Auth.Microsoft` | Microsoft (Entra ID) sign-in for EasyReasy.Auth, on `EasyReasy.Auth.OpenIdConnect`'s code flow with Entra's tenants as providers and the tenant, authentication context and `tid` plus `oid` rules on top | `EasyReasy.Auth.OpenIdConnect` |
| `EasyReasy.Auth.Saml` | SAML 2.0 service-provider sign-in for EasyReasy.Auth: SP-initiated over HTTP-Redirect with identity providers resolved per request from app-supplied metadata, an app-owned store of sealed pending requests and completions consumed atomically, and its own checks of each response over ITfoxtec.Identity.Saml2's parsing, signatures and decryption; its tests drive an in-process fake identity provider through hostile responses, and its real flows run against Keycloak in a CI job of their own | `EasyReasy.Auth` |
| `EasyReasy.Auth.Testing` | Test helpers for consumers' test projects: a software WebAuthn authenticator verified against the real `WebAuthnVerifier`, an OAuth test client, in-memory store and metadata document server that drive the OAuth authorization server, `StoreContract`, a check of an app's own refresh token store, and an in-memory store of completed sign-in flows; built on `EasyReasy.Auth`'s public API only, with no `InternalsVisibleTo` | `EasyReasy.Auth` |
| `EasyReasy.Plugins` | Host-side plugin loader for ASP.NET Core servers, generic over the host's plugin interface: plugin folders with a `plugin.json`, each plugin in a load context of its own, controllers confined to `/api/plugins/{id}/` and open to whom the host says, `ui/` files at a hashed address, a guard before each hosted service of a plugin's so that one that fails or never starts does not stop the server, a check command, and a register-only entry point for child processes. Referenced by hosts only, never by plugins; its `build` targets embed the framework's assembly names in the host (ASP.NET Core) | — |
| `EasyReasy.Plugins.Build` | The npm package `@easyreasy/plugin-build`, not a .NET project: builds and tests the web UI half of the plugins `EasyReasy.Plugins` loads (the import map for shared modules, a Tailwind class prefix per plugin, the builds and test runs of plugins), with each host's names and lists as one object. Compiled to `dist` when packed, since Node strips no types under `node_modules` | — |
| `EasyReasy.Commands` | Commands defined once and hosted both in a CLI (`CommandLineHost`) and as an agent's tools (`ToolHost`): typed argument handles, one binder (`CommandBinder`) over a neutral `CommandInput` that a command-line and a tool-call front end each fill, naming per host behind `ICommandNaming` so neither's syntax reaches the other, a catalog that checks every definition at startup, errors marked for whether a remote caller may read them, and files saved to a `LocalPath` or answered beside the JSON. No dependency on ASP.NET Core, a tool protocol's SDK or an API client | — |
| `EasyReasy.Commands.Kiota` | For commands over a Kiota-generated client: `ApiCommand`, one method for each shape a command of little more than API calls takes, over a connection the application opens (`IApiConnector`), a body checked field by field against the generated model (`RequestBodyCheck`) and sent as written, models as results, and `ApiAnswerHandler`, which turns an unsuccessful answer into an error a remote caller reads only when it is the API's own refusal | `EasyReasy.Commands` |
| `EasyReasy.Commands.Mcp` | Serves a catalog as MCP tools on the `ModelContextProtocol.AspNetCore` SDK: effects as hints, files as image or resource content, failures not written for the caller logged, and `ServerSelfAddress`, added separately, for tools that call their own server's API over plain HTTP (ASP.NET Core) | `EasyReasy.Commands` |
| `EasyReasy.VectorStorage` | In-memory cosine similarity vector search | — |

`EasyReasy.ByteShelfProvider` depends on `EasyReasy`. `EasyReasy.Tests.Fixtures` holds class libraries `EasyReasy.Tests` references, each built with `EasyReasy`'s `buildTransitive` targets imported and an assembly name that differs from its root namespace, so the tests prove resource lookups against real built assemblies. `EasyReasy.Plugins.Tests.Fixtures` holds the contract and the plugin `EasyReasy.Plugins.Tests` loads as a host does, the plugin built but never referenced by the tests, and `web-plugin`, a plugin with a web UI and a server part that `PluginBuildIntegrationTests` builds. `EasyReasy.Commands.Tests.Fixtures` holds an application with one command, which `EasyReasy.Commands.Mcp.Tests` runs both from a command line and as an MCP tool. `EasyReasy.Auth.Google`, `EasyReasy.Auth.OpenIdConnect`, `EasyReasy.Auth.Saml` and `EasyReasy.Auth.Testing` depend on `EasyReasy.Auth`. `EasyReasy.Auth.Microsoft` depends on `EasyReasy.Auth.OpenIdConnect`. `EasyReasy.Commands.Kiota` and `EasyReasy.Commands.Mcp` depend on `EasyReasy.Commands`. All other libraries are fully independent of each other. `EasyReasy.Auth.Tests` uses `EasyReasy.Auth.Testing`'s authenticator for its key, COSE encoding and signatures, and its OAuth test client, in-memory store and metadata document server to drive the OAuth server; `EasyReasy.Auth.Testing.Tests` proves the authenticator's ceremonies against the real verifier, and the OAuth client, store and metadata document server against a real OAuth server. `EasyReasy.Auth.Tests` also holds `FakeBrowser`, the cookie jar the OpenID Connect, Microsoft and SAML test projects link in, `RefreshTokenCookieProviderSupport`, the refresh-token cookie's test values, stored sessions and assertion the Google, OpenID Connect, Microsoft and SAML test projects link in, and under `Keycloak/` the `KeycloakAdmin` and `KeycloakLoginBrowser` the OpenID Connect and SAML Keycloak tests link in, each adding only its protocol's client and response.

## Architecture

### Core Design Patterns

**Attribute-driven discovery + reflection**: `ResourceManager` discovers `[ResourceCollection]`-decorated classes at startup. `EnvironmentVariableHelper` discovers `[EnvironmentVariableNameContainer]` classes with `[EnvironmentVariableName]` fields. Both collect all validation errors into a single `InvalidOperationException` so developers fix everything at once.

**Readonly structs as typed identifiers**: `Resource`, `VariableName`, `VariableNameRange`, `StoredVector` are all `readonly struct` types providing value semantics over raw strings.

**Static async factory**: `ResourceManager.CreateInstanceAsync(...)` ensures validation completes before the instance is usable — constructors can't be async.

**Provider pattern with interface segregation**: `IResourceProvider` for basic access, `ICacheableResourceProvider` as a separate concern. `PredefinedResourceProvider` handles providers that need constructor arguments.

**Extension methods for fluent APIs**: Each library exposes extension methods for ergonomic use (e.g., `VariableName.GetValue()`, `IApplicationBuilder.UseEasyReasyAuth()`, `IResourceProvider.AsPredefinedFor(...)`).

**JSON serialization pattern**: Request/response models use `System.Text.Json` with a consistent pattern: constructor, `ToJson()` instance method, static `FromJson(string)` factory, `ToString()` delegates to `ToJson()`.

### Testing

The .NET test projects use MSTest, and the npm package Vitest. Tests are organized into focused files by concern (e.g., `ResourceManagerBasicTests`, `ResourceManagerValidationTests`). Test helpers and fakes live alongside test files in subdirectories.

## Code Style

### C#
- Use explicit types — **never use `var`**
- Follow Microsoft C# conventions and identifier naming rules, prefer clear and readable names instead of short ones
- Nullable reference types enabled — don't bypass with `null!` or `string.Empty`
- Use `required` keyword or proper constructors to enforce nullability
- One public type per file, file name matches type name
- A library project is exactly one namespace, matching the project name. Subfolders organise files and do **not** nest the namespace — `EasyReasy.Auth.Something` names a *sibling NuGet package* (as `EasyReasy.Auth.Google` does), so a nested namespace would read as a package that does not exist. Types in a folder are therefore named to stand alone in the flat namespace.
- Do not use tuples for public return types
- Prefer block scoped namespaces and using statements
- Don't use `.Result()` for async calls, make everything async instead
- Test naming: `MethodName_Scenario_ExpectedBehavior`
- All public APIs have XML doc comments (`GenerateDocumentationFile` is enabled on all projects)

When implementing a feature or change, look at how similar features are done in other places first for reference. Strive to follow SOLID principles and consider proper dependency inversion and low coupling.

## Documentation

Each project has its own `README.md` with comprehensive usage examples, included in the package it publishes. The root [README.md](./README.md) serves as the solution index.
