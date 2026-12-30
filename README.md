# EasyReasy System

EasyReasy began as a simple library for easily handling embedded resources in .NET applications. What started as a focused solution for loading embedded files has grown into a comprehensive ecosystem that maintains the same philosophy: **easy to use, type-safe, and self-documenting APIs**.

## The Evolution

### The Beginning: EasyReasy
It all started with **EasyReasy** - a library designed to make loading embedded resources effortless. With startup-time validation and a clean, intuitive API, it provided a simple way to access embedded files with full type safety.

### Expanding to External Resources
As the system grew, **EasyReasy.ByteShelfProvider** was added to extend the same easy loading experience to remote and external resources. The same familiar patterns and type safety were maintained, just applied to different data sources.

### Environment Variable Management
**EasyReasy.EnvironmentVariables** followed, bringing the same easy-to-use philosophy to environment variable handling. No more unsafe string access - just statically typed, validated environment variable retrieval with compile-time safety.

### Authentication and Security
**EasyReasy.Auth** and **EasyReasy.Auth.Client** were introduced to provide seamless authentication experiences. JWT token management, claims handling, and client-side authentication all follow the same principles of simplicity and type safety.

### Vector Storage and AI
**EasyReasy.VectorStorage** offers high-performance vector similarity search with cosine similarity. Even in the complex world of AI and vector operations, the same easy-to-use approach prevails.

### Plugins
**EasyReasy.Plugins** lets a server take plugins from folders, generic over the server's own plugin contract. As everywhere else, problems show at startup: a plugin that cannot be loaded is skipped with the reason.

### Commands
**EasyReasy.Commands** lets an application define a command once and offer it both in a CLI and as a tool for an agent. The usage, the help and the tool's input schema all come from the definition, and definitions are checked at startup. **EasyReasy.Commands.Mcp** serves them as MCP tools, and **EasyReasy.Commands.Kiota** is for commands that call an API through a generated client.

## Projects

| Project | Package | Description |
|---------|-------|-------------|
| [EasyReasy](EasyReasy/README.md) | [![NuGet](https://img.shields.io/badge/nuget-EasyReasy-blue.svg)](https://www.nuget.org/packages/EasyReasy) | Core resource management with startup-time validation |
| [EasyReasy.EnvironmentVariables](EasyReasy.EnvironmentVariables/README.md) | [![NuGet](https://img.shields.io/badge/nuget-EasyReasy.EnvironmentVariables-blue.svg)](https://www.nuget.org/packages/EasyReasy.EnvironmentVariables) | Environment variable validation and safe retrieval |
| [EasyReasy.ByteShelfProvider](EasyReasy.ByteShelfProvider/README.md) | [![NuGet](https://img.shields.io/badge/nuget-EasyReasy.ByteShelfProvider-blue.svg)](https://www.nuget.org/packages/EasyReasy.ByteShelfProvider) | ByteShelf integration for remote file access |
| [EasyReasy.Auth](EasyReasy.Auth/README.md) | [![NuGet](https://img.shields.io/badge/nuget-EasyReasy.Auth-blue.svg)](https://www.nuget.org/packages/EasyReasy.Auth) | JWT authentication, claims handling, MFA primitives, WebAuthn/FIDO2 second-factor and passkey sign-in verification, WebSocket authentication, cookie tokens for files opened in a new tab, refresh tokens in an HttpOnly cookie for browser sessions, an OAuth 2.1 authorization server for MCP clients with app-owned consent, and the building blocks browser-redirect sign-in packages share |
| [EasyReasy.Auth.Client](EasyReasy.Auth.Client/README.md) | [![NuGet](https://img.shields.io/badge/nuget-EasyReasy.Auth.Client-blue.svg)](https://www.nuget.org/packages/EasyReasy.Auth.Client) | Lightweight client library for EasyReasy.Auth servers |
| [EasyReasy.Auth.Google](EasyReasy.Auth.Google/README.md) | [![NuGet](https://img.shields.io/badge/nuget-EasyReasy.Auth.Google-blue.svg)](https://www.nuget.org/packages/EasyReasy.Auth.Google) | Google Sign-In integration for EasyReasy.Auth |
| [EasyReasy.Auth.OpenIdConnect](EasyReasy.Auth.OpenIdConnect/README.md) | [![NuGet](https://img.shields.io/badge/nuget-EasyReasy.Auth.OpenIdConnect-blue.svg)](https://www.nuget.org/packages/EasyReasy.Auth.OpenIdConnect) | Sign-in with any OpenID Connect provider (Okta, Ping, Google Workspace, Keycloak) for EasyReasy.Auth, through the server-side code flow with PKCE, with providers resolved per request and re-check rules for freshness, `acr`, `amr` and claims |
| [EasyReasy.Auth.Microsoft](EasyReasy.Auth.Microsoft/README.md) | [![NuGet](https://img.shields.io/badge/nuget-EasyReasy.Auth.Microsoft-blue.svg)](https://www.nuget.org/packages/EasyReasy.Auth.Microsoft) | Microsoft (Entra ID) sign-in for EasyReasy.Auth, on EasyReasy.Auth.OpenIdConnect's code flow, with tenant rules and a second factor through Conditional Access |
| [EasyReasy.Auth.Saml](EasyReasy.Auth.Saml/README.md) | [![NuGet](https://img.shields.io/badge/nuget-EasyReasy.Auth.Saml-blue.svg)](https://www.nuget.org/packages/EasyReasy.Auth.Saml) | SAML 2.0 service-provider sign-in for EasyReasy.Auth, with pinned identity provider certificates, a signed assertion answering a request once in the browser that began it, and re-check rules |
| [EasyReasy.Auth.Testing](EasyReasy.Auth.Testing/README.md) | [![NuGet](https://img.shields.io/badge/nuget-EasyReasy.Auth.Testing-blue.svg)](https://www.nuget.org/packages/EasyReasy.Auth.Testing) | Test helpers for EasyReasy.Auth apps: a software WebAuthn authenticator, to test passkey and security-key endpoints against the real verifier, an OAuth test client with an in-memory store and a metadata document server, to drive the OAuth 2.1 authorization server end to end, a contract check for your own refresh token store, and an in-memory store of completed sign-in flows; never referenced from production code |
| [EasyReasy.Plugins](EasyReasy.Plugins/README.md) | [![NuGet](https://img.shields.io/badge/nuget-EasyReasy.Plugins-blue.svg)](https://www.nuget.org/packages/EasyReasy.Plugins) | Loads plugins into an ASP.NET Core server from folders at startup: services, controllers and web UI files, each plugin with its own packages |
| [@easyreasy/plugin-build](EasyReasy.Plugins.Build/README.md) | [![npm](https://img.shields.io/badge/npm-@easyreasy/plugin--build-blue.svg)](https://www.npmjs.com/package/@easyreasy/plugin-build) | Builds the web UI half of the plugins EasyReasy.Plugins loads (npm) |
| [EasyReasy.Commands](EasyReasy.Commands/README.md) | [![NuGet](https://img.shields.io/badge/nuget-EasyReasy.Commands-blue.svg)](https://www.nuget.org/packages/EasyReasy.Commands) | Commands defined once and offered in a CLI and as tools for an agent, with typed arguments, usage and input schemas read off the definition |
| [EasyReasy.Commands.Kiota](EasyReasy.Commands.Kiota/README.md) | [![NuGet](https://img.shields.io/badge/nuget-EasyReasy.Commands.Kiota-blue.svg)](https://www.nuget.org/packages/EasyReasy.Commands.Kiota) | For EasyReasy.Commands over an API client generated by Kiota: request bodies checked against the generated model and sent as written, and refused requests turned into errors that say why |
| [EasyReasy.Commands.Mcp](EasyReasy.Commands.Mcp/README.md) | [![NuGet](https://img.shields.io/badge/nuget-EasyReasy.Commands.Mcp-blue.svg)](https://www.nuget.org/packages/EasyReasy.Commands.Mcp) | Serves the commands of an EasyReasy.Commands catalog as MCP tools from an ASP.NET Core server |
| [EasyReasy.VectorStorage](EasyReasy.VectorStorage/README.md) | [![NuGet](https://img.shields.io/badge/nuget-EasyReasy.VectorStorage-blue.svg)](https://www.nuget.org/packages/EasyReasy.VectorStorage) | High-performance vector similarity search with cosine similarity |


## Documentation

For detailed information about each component, see the individual project README files linked above. Each project includes comprehensive documentation with examples, best practices, and advanced usage patterns. 
