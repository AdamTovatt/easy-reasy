# EasyReasy.Commands.Mcp

[← Back to EasyReasy System](../README.md)

[![NuGet](https://img.shields.io/badge/nuget-EasyReasy.Commands.Mcp-blue.svg)](https://www.nuget.org/packages/EasyReasy.Commands.Mcp)

Serves the commands of an [EasyReasy.Commands](../EasyReasy.Commands/README.md) catalog as [MCP](https://modelcontextprotocol.io) tools from an ASP.NET Core server, on the official `ModelContextProtocol.AspNetCore` SDK.

## Serving a catalog

```csharp
CommandCatalog<IRooms> catalog = new CommandCatalog<IRooms>(new[] { RenameRoomCommand.Definition });

builder.Services.AddMcpServer()
    .WithHttpTransport(options => options.Stateless = true)
    .WithCommands(catalog, call => new Rooms(call.User), fileScheme: "rooms");

WebApplication app = builder.Build();
app.MapMcp("/mcp").RequireAuthorization();
```

Every command offered as a tool is served; the rest are left out. The catalog is checked as it is made, so a command that takes a path on the caller's machine and is offered as a tool stops the server from starting.

The second argument makes what a call's command is built from. It gets the caller (`call.User`) and the request's services (`call.Services`). Authenticating the caller, and choosing the credential its commands act with, are the application's: the package sees neither.

| In the definition | In the tool |
|---|---|
| The words `rooms rename` | The name `rooms_rename` |
| `Summary`, a line if the command is destructive, and the usage | The description |
| The arguments | The input schema, a positional by its name and a flag without its leading dashes: `--start-date` is `start-date` |
| `CommandEffect.ReadOnly` | `readOnlyHint` true |
| `CommandEffect.Destructive` | `destructiveHint` true, and otherwise false, since a client takes a tool that says nothing for a destructive one |

## Files

A command that answers with a file (`CommandResult.File`) sends it beside the JSON. A PNG, JPEG, GIF or WebP small enough for a model to take, 5 MB once encoded, is sent as an image. Anything else is an embedded resource at `<fileScheme>://files/<name>`, an address that only names the file. `fileScheme` is typically the application's name: a letter, then letters, digits, `+`, `-` and `.`. Any other stops the server from starting.

## Failures

The caller reads an error only when it was written for it. For any other it reads that the server failed, and the cause is logged as an error in the category `ToolLog.Category`, `EasyReasy.Commands.Mcp.Tools`.

## Calling the server's own API

Tools often call the API of the server they run in, so that its authorization and validation hold for them too. `AddServerSelfAddress` finds the address to call:

```csharp
builder.Services.AddServerSelfAddress();
```

```csharp
string baseUrl = call.Services.GetRequiredService<ServerSelfAddress>().Url; // http://127.0.0.1:5000
```

It is the first plain-HTTP address the server listens on, with the loopback in place of "every interface". A server that adds it and has no such address fails to start and names the addresses it does listen on. A server that does not add it needs no plain-HTTP address.

## License

MIT
