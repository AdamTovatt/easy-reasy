# EasyReasy.Commands

[← Back to EasyReasy System](../README.md)

[![NuGet](https://img.shields.io/badge/nuget-EasyReasy.Commands-blue.svg)](https://www.nuget.org/packages/EasyReasy.Commands)

Define a command once and offer it both in a CLI and as a tool for an agent.

- Usage lines, help and a tool's input schema are read off the definition, so none of them can describe an argument the command does not take.
- One binder checks the arguments, behind two front ends: a command line, and a tool call's JSON. Neither's syntax shows in the other: a CLI says `--name <text>`, a tool `name: <text>`.
- Definitions are checked at startup. A command that takes a path on the caller's machine and is offered as a tool, for one, stops the application with every such mistake listed.
- A remote caller reads only errors written for it. Anything else is a generic line, with the cause for the host to log.

The package depends on nothing but .NET: not on ASP.NET Core, a tool protocol's SDK or an API client.

## Defining a command

```csharp
using System.Text.Json.Nodes;
using EasyReasy.Commands;

public sealed class RenameRoomCommand : ICommand
{
    private static readonly PositionalDefinition<Guid> RoomId = Positional.Required("roomId", ArgumentTypes.Id);
    private static readonly FlagDefinition<string> Name = Flag.Required("--name", "text");

    public static readonly CommandDefinition<IRooms> Definition = new CommandDefinition<IRooms>
    {
        Command = "rooms rename",
        Summary = "Rename a room.",
        Offer = CommandOffer.CommandLineAndTool,
        Effect = CommandEffect.Changes,
        Positionals = new PositionalDefinition[] { RoomId },
        Flags = new FlagDefinition[] { Name },
        Create = (arguments, rooms) => new RenameRoomCommand(rooms, arguments.Get(RoomId), arguments.Get(Name)),
    };

    private readonly IRooms _rooms;
    private readonly Guid _roomId;
    private readonly string _name;

    public RenameRoomCommand(IRooms rooms, Guid roomId, string name)
    {
        _rooms = rooms;
        _roomId = roomId;
        _name = name;
    }

    public async Task<CommandResult> ExecuteAsync(CancellationToken cancellationToken)
    {
        await _rooms.RenameAsync(_roomId, _name, cancellationToken);

        return CommandResult.FromNode(new JsonObject { ["roomId"] = _roomId, ["name"] = _name });
    }
}
```

`IRooms` is the application's own: a command is built from whatever context the application chooses, such as its API client. The package never sees a credential.

Each argument is a static field, **above** the definition that lists it, and is read through that field with the type it was declared with. A field below the definition is still null when the definition is made, which the catalog refuses.

`Offer` and `Effect` have no default, so every command decides them:

| `Offer` | |
|---|---|
| `CommandLineAndTool` | Both. |
| `CommandLineOnly` | The command needs something only the caller's machine has, such as a file or a password prompt. |
| `ToolOnly` | The command answers with a file's content, which a terminal cannot show. |

| `Effect` | |
|---|---|
| `ReadOnly` | Changes nothing. |
| `Changes` | Adds or changes something, losing nothing that cannot be put back. |
| `Destructive` | Removes or overwrites something that cannot be put back. |

## The catalog

```csharp
CommandCatalog<IRooms> catalog = new CommandCatalog<IRooms>(new[] { RenameRoomCommand.Definition });
```

The constructor checks every definition and throws one `InvalidOperationException` listing all that is wrong: two commands with the same words or the same tool name, a name no tool may have, a repeatable positional that is not the last one, or a [local path](#files) on a command offered as a tool.

A CLI with commands of its own, such as a login, lists them with the shared ones by lifting the shared ones into its own context:

```csharp
CommandDefinition<CliContext> shared = RenameRoomCommand.Definition.Within<CliContext>(cli => cli.Rooms);
```

## In a CLI

```csharp
CommandLineHost<IRooms> host = new CommandLineHost<IRooms>(
    catalog, new CommandLineOptions { Executable = "rooms-cli", About = "Books rooms." });

return await host.RunAsync(args, () => new Rooms(), Console.Out, Console.Error, CancellationToken.None);
```

```
$ rooms-cli rooms rename 0b0e7a52-4a52-4c1c-8f0b-5b8a4c1d2e3f --name Kitchen
{"roomId":"0b0e7a52-4a52-4c1c-8f0b-5b8a4c1d2e3f","name":"Kitchen"}

$ rooms-cli rooms rename kitchen --name Kitchen
Error: roomId takes an id (a GUID), not 'kitchen'. Usage: rooms-cli rooms rename <roomId> --name <text>
```

The answer goes to standard output as JSON, an error to standard error as one line, and the exit code is 0 or 1. `help`, `help <first word>` and a command's `--help` or `-h` list commands with their usage, as JSON too, and need no context, so help works before a login does.

## As a tool

```csharp
ToolHost<IRooms> host = new ToolHost<IRooms>(catalog);

foreach (CommandTool<IRooms> tool in host.Tools)
{
    // tool.Name, tool.Description, tool.InputSchema and tool.Effect are what a client lists the tool by.
}

// A call names its tool and gives its arguments by name.
CommandTool<IRooms> called = host.Tools.Single(tool => tool.Name == name);
ToolCallOutcome outcome = await called.RunAsync(arguments, () => rooms, cancellationToken);
```

The names follow from the definition and are part of its contract, so renaming a command or an argument breaks its callers:

| In the definition | In a tool call |
|---|---|
| The words `rooms rename` | The tool `rooms_rename` |
| The positional `roomId` | The property `roomId`, a string |
| The flag `--name` | The property `name`, a string |
| A repeatable argument | An array of strings |
| A switch | A boolean |
| The body | The property `body`, a JSON object |

`outcome.Text` is always fit for the caller: the command's JSON, or an error line. When the failure was not written for the caller, `Text` says only that the server failed, and `outcome.HostFailure` holds the cause. **Log it**: nothing else reports it.

A call whose `cancellationToken` is cancelled before the command starts throws `OperationCanceledException`, and the command does not run. Once it runs, stopping is the command's part: it throws if the command stops for the token, and answers as usual if the command finishes anyway. A timeout inside the command is a failure like any other.

## Arguments

| Declaration | Read as |
|---|---|
| `Positional.Required(name, type)` | `T` |
| `Positional.Repeatable(name, type)` | `IReadOnlyList<T>`, at least one; the last positional only |
| `Flag.Required(name, valueName, type)` | `T` |
| `Flag.Optional(name, valueName, type)` | `T?`, null when left out; `T` is a value type |
| `Flag.Repeatable(name, valueName, type)` | `IReadOnlyList<T>`, empty when left out |
| `Flag.Switch(name)` | `bool` |
| `Flag.Body()` | `RequestBody` |
| `Positional.LocalPath(name)`, `Flag.RequiredLocalPath(name, valueName)` | `LocalPath` |

`Positional.Required`, `Flag.Required`, `Flag.Optional` and `Flag.Repeatable` take text when the type is left out; `Positional.Repeatable` always names its type. `ArgumentTypes` has `Text`, `Id`, `WholeNumber`, `Digits`, `Number`, `TrueOrFalse`, `Date`, `Timestamp` and `OneOf<TEnum>()`, all read the same on every machine: `1,5` is refused rather than read as fifteen, and a time without its offset is refused rather than given one. Make one of your own from a conversion, or from another type:

```csharp
ArgumentType<int> percent = new ArgumentType<int>(
    "a percentage from 0 to 100", (string text, out int value) => int.TryParse(text, out value) && value is >= 0 and <= 100);

ArgumentType<RoomId> roomId = ArgumentTypes.Id.Select(id => new RoomId(id));
```

Every value is converted before `Create` is called, also one the command never reads, and of several that do not fit the first one declared is refused. For a rule the definition cannot state, throw `arguments.Refuse(...)` in `Create`, naming arguments through `arguments.Naming` so the message reads right in both places:

```csharp
Create = (arguments, rooms) => arguments.Get(From) < arguments.Get(To)
    ? new ListBookingsCommand(rooms, arguments.Get(From), arguments.Get(To))
    : throw arguments.Refuse($"{arguments.Naming.Argument(From)} must be before {arguments.Naming.Argument(To)}."),
```

`Naming.Call("rooms list")` writes a call of another command the same way, for a message that tells the reader to make it. Set `RequiresSomeFlag` on a command whose flags are all optional but where none leaves nothing to do.

## Request bodies

`Flag.Body()` takes a JSON file on a command line (`--body <file.json>`) and the JSON itself in a tool call. The command reads a `RequestBody`: the JSON exactly as it was written, and an `Origin` that names it in a refusal, as the file's path or `The body`. Decoding is the application's, so a field left out can stay distinct from one set to null.

## Errors

| Thrown by the command | A CLI prints | A tool call answers |
|---|---|---|
| `CommandException` | `Error: <message>` | The same |
| `CommandException` with `IsForRemoteCaller = false` | `Error: <message>` | The generic line |
| `HttpRequestException` | `Error: could not reach the server: <message>` | The generic line |
| Anything else | `Unexpected error: <message>` | The generic line |

Set `IsForRemoteCaller` to false for a failure that is the server's to look into, such as its own credential refused. `ErrorLine.For` writes the full line for a log.

## Files

A command reaches the disk through a `LocalPath`, which only an argument declared as one gives. That is what lets the catalog refuse a command offered as a tool that would read or write the server's disk instead of the caller's.

- `LocalFile.Existing(path)` is a file to read, refused if it is not there, with the content type of its extension.
- `SavedFile.SaveAsync(...)` saves an HTTP answer or a stream to a path, or into a folder under the name the server gave. When that names no file, `fallbackName` is used. Both are reduced to a bare file name, so neither can leave the folder, and a fallback that names no file either is an `ArgumentException`. An existing file is never overwritten, and an interrupted save leaves nothing under the final name.
- `AnsweredFile.AnswerAsync(...)` is the counterpart for a tool: it answers with the file's content beside the JSON (`CommandResult.File`), up to 10 MB, a limit held while reading whatever length the server declares. Such a command is `ToolOnly`; a CLI refuses to drop the file without a word.

```csharp
using HttpResponseMessage response = await http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, cancellationToken);

SavedFile saved = await SavedFile.SaveAsync(response, _output, fallbackName: $"{_fileId}.bin", cancellationToken);
return saved.ToResult(new JsonObject { ["fileId"] = _fileId });
```

## License

MIT
