# EasyReasy.Plugins

[← Back to EasyReasy System](../README.md)

[![NuGet](https://img.shields.io/badge/nuget-EasyReasy.Plugins-blue.svg)](https://www.nuget.org/packages/EasyReasy.Plugins)

Loads plugins into an ASP.NET Core server from folders, as it starts and without rebuilding it. A plugin can add services,
controllers and web UI files, and whatever else the server's own contract lets it register.

- Each plugin has an `AssemblyLoadContext` of its own, so it may use another version of a package than the server does.
- A plugin that cannot be loaded is skipped with the reason and leaves nothing behind, and the server starts without it.
- A hosted service of a plugin's that throws as it starts or runs, or never finishes starting, does not take the server with it.
- A plugin's controllers answer under `/api/plugins/{id}/` whatever routes they declare.

Plugins run with **full trust**: there is no sandbox, and what a loaded plugin does as the server runs can stop it. Only
a hosted service that fails is [guarded against](#a-plugins-hosted-services), and that section says what the guard does not cover.
Only the server (the *host*) references this package. A plugin references the host's contract, an assembly of the host's own.

## A plugin folder

```
plugin.json
ui/plugin.js        its part in the web UI, an ES module (optional)
ui/plugin.css       its styles (optional, beside plugin.js)
ui/...              whatever plugin.js loads
<server assembly>   named in plugin.json (optional), with its own packages and deps.json
```

```json
{
  "id": "markdown",
  "name": "Markdown",
  "version": "1.0.0",
  "api": 1,
  "serverAssembly": "Markdown.dll"
}
```

All but `serverAssembly` are required: a plugin without one of them is skipped.

| `plugin.json` | Meaning |
|---|---|
| `id` | Lowercase letters, digits and hyphens. The folder's name means nothing. Of two folders with one id neither is loaded; two links to one folder are one plugin. |
| `name`, `version` | For people to read, as text. |
| `api` | The number the host asks for. Another is not loaded. |
| `serverAssembly` | The path of the server assembly in the folder; left out when there is none. |

Anything else in the file is the host's to read.

## Setting up a host

In the project that holds the host's class below:

```bash
dotnet add package EasyReasy.Plugins
```

**1. A contract**, a project plugins are written against:

```csharp
public interface IShopPlugin
{
    void Configure(IShopPluginBuilder builder);
}

public interface IShopPluginBuilder
{
    IServiceCollection Services { get; }

    void AddDiscount(string code);
}

// Put on an action or a controller that needs nobody signed in.
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method)]
public sealed class OpenToAnyoneAttribute : Attribute;
```

**2. The host's side of it:**

```csharp
public sealed class ShopPluginHost : PluginHost<IShopPlugin, ShopSection, ShopRegistrations>
{
    public override int Api => 1;

    // The name of the setting the host reads the folder from, for the message that it cannot be read. Nothing reads it here.
    public override string FolderSetting => "SHOP_PLUGINS";

    // The host's own part of plugin.json.
    public override ShopSection ReadSection(JsonElement manifest, PluginIdentity identity)
    {
        return manifest.TryGetProperty("theme", out JsonElement theme)
            ? new ShopSection(theme.GetString())
            : throw new PluginRefusedException("It has no theme.");
    }

    // Makes the builder, has the plugin fill it, and answers what it registered beyond services.
    public override ShopRegistrations Register(IShopPlugin plugin, PluginManifest<ShopSection> manifest, IServiceCollection services)
    {
        ShopPluginBuilder builder = new ShopPluginBuilder(services);
        plugin.Configure(builder);
        return new ShopRegistrations(builder.Discounts);
    }

    // Who may call a plugin's controllers; null leaves an action as it is written.
    public override AuthorizationPolicy? AccessTo(IReadOnlyList<Attribute> attributes)
    {
        return attributes.OfType<OpenToAnyoneAttribute>().Any()
            ? null
            : new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build();
    }

    // Optional: the last step at startup, which may have effects.
    public override void Prepare(LoadedPlugin<ShopSection, ShopRegistrations> plugin)
    {
        ShopDatabase.Migrate(plugin.Manifest.Id);
    }
}
```

Whatever these throw while a plugin is loaded skips that plugin alone, with the message in the reason. A `PluginRefusedException`'s message is
the whole reason.

**3. Loading**, once every service of the host's own is registered, since no plugin can replace those:

```csharp
IMvcBuilder mvc = builder.Services.AddControllers();
// ... the host's own services

PluginLoader<IShopPlugin, ShopSection, ShopRegistrations> loader = new(new ShopPluginHost());
PluginCatalog<ShopSection, ShopRegistrations> plugins = loader.LoadAll(pluginsFolder, mvc, logger);

WebApplication app = builder.Build();
app.UsePluginAssets(plugins.Uis); // before authorization
app.UseRouting();
app.UseAuthorization();
app.MapControllers();
```

`LoadAll` registers the catalog it answers, so a service can take it, to be made once the plugins are loaded: asked for before,
it throws. `plugins.Loaded` has each plugin's manifest, web UI addresses and registrations; `plugins.Skipped` has the folders
that were not loaded and why. Neither changes while the server runs: a changed plugin takes a restart. `plugins.ProblemsOf(id)` says
which hosted services of a loaded plugin do not run, and why, see [hosted services](#a-plugins-hosted-services).

A plugin with a service that cannot be made, because something it depends on is not registered, is skipped.

Loading only checks that services can be resolved: it makes none of the host's or the plugin's. It does route a request among
the plugin's controllers, with MVC services of its own, to find a route that would fail. The host's route constraints are
known there when set with a plain `Configure<RouteOptions>(options => ...)`, not through a class or a service.

`loader.Find(pluginsFolder)` says what is in the folder now, loading nothing, and `loader.Read(folder)` what one plugin's
folder holds:

```csharp
foreach (PluginCandidate<ShopSection> candidate in loader.Find(pluginsFolder))
{
    string line = candidate switch
    {
        ReadablePlugin<ShopSection> readable => $"{readable.Manifest.Id} {readable.Manifest.Version}",
        UnreadablePlugin<ShopSection> unreadable => $"{unreadable.Folder}: {unreadable.Skipped.Reason}",
        _ => candidate.Folder,
    };
    Console.WriteLine(line);
}
```

`Find` throws a `PluginsFolderException` when the folder cannot be read, which is not the same as there being no plugins.

## What a plugin shares with the host

The framework and the contract's assembly always come from the host, whatever copy the plugin brings, so the two agree on their
types. A plugin built against a later version of one than the host has is refused before any of it runs. When the contract
exposes types of another assembly, override `SharedAssemblies` to name it.

This package's build targets embed the framework's list in the project referencing it, and it is read from the assembly of the
host's class. So the project that holds that class must reference the package itself; making the loader throws when it does not.

A plugin's server assembly holds one public class implementing the contract's interface, with a constructor without
parameters. Its project references the contract without copying it:

```xml
<PropertyGroup>
  <EnableDynamicLoading>true</EnableDynamicLoading>
</PropertyGroup>
<ItemGroup>
  <ProjectReference Include="..\Shop.Plugins\Shop.Plugins.csproj" Private="false" ExcludeAssets="runtime" />
</ItemGroup>
```

It registers its services in a copy of the host's collection, which replaces the host's once the plugin has loaded: see
[what it may do there](#what-a-plugin-may-do-to-the-hosts-services). Not undone for a plugin that fails is what it did to an
object already registered. `AddHttpClient<T>()` keeps the names of typed clients in one, and fails where another class of the same
name is registered, so give a typed client a name with the plugin's id in: `AddHttpClient<T>("{id}.api")`.

### What a plugin may do to the host's services

A plugin adds services and leaves the host's as they are, along with those of the plugins loaded before it. One that does not is
skipped, with the type named in the reason: its own `TimeProvider`, say, would otherwise be the whole server's. Plugins load in
order of id, so of two that register the same type, the later is skipped.

| It may | It is refused for |
|---|---|
| add a service of a type the host has none of | `Replace`, `Remove`, `RemoveAll` or `Clear` of the host's, `ClearProviders` in `AddLogging` included, or changing their order |
| add one more of a type that takes several, such as an `IHostedService`, `IConfigureOptions<T>` or `ILoggerProvider` | adding or inserting another of any other type the host has: the last one registered is what everyone gets |
| `TryAdd`, which adds nothing when the host has the type | adding an `IEnumerable<T>` itself, but of a `T` of its own: it would be used in place of every `T` there is |
| add the class the host uses for a type once more, with the same lifetime, as a second `AddCookie("mine")` does | |
| call what the host has called too, such as `AddHttpClient`, `AddLogging` or `AddMemoryCache` | |
| add a service under a key of its own | adding one under a key the host has the type under, or under any key where the host has it for `KeyedService.AnyKey` |
| add an `IValidator<T>` for a `T` of its own where the host has registered the open `IValidator<>` | adding one for a `T` of the host's or the framework's there |

Which types take several, the host says for its own: those from the assembly of its contract or of its `PluginHost` class. A plugin
that adds one more of such a type is skipped unless the host names it:

```csharp
public override IEnumerable<Type> ExtensibleServices => [typeof(IGreetingSource)];   // an open generic stands for each type it can be
```

Name only types the host reads as an `IEnumerable<T>`. Where it takes a single one it gets the last one added, which may be a plugin's.
A type that only plugins register needs naming too, or only the first of them gets to. Naming a type opens none of the keys the host
has it under.

For types of any other assembly, constructors tell: such a type takes several when a constructor takes an `IEnumerable<T>` of
it and none takes a single one, among the host's controllers and the classes it has registered before it loads the plugins;
what they take by key does not count. That goes for the types of the framework, of packages and of the host's other projects,
so one of those projects' own is open to plugins, unnamed, once a constructor takes a list of it. For a type that only
plugins have registered, the classes they have registered from assemblies shared with the host count too. `IHostedService`,
`IStartupFilter`, `IExceptionHandler`, `IDeveloperPageExceptionFilter`, `IProblemDetailsWriter`, `IApiDescriptionProvider`
and `ICascadingValueSupplier` always take several. What an endpoint, an action's parameters, a middleware or a factory method
takes is not seen:

- A list that only one of those reads takes no more from a plugin, unless the host names its type in `ExtensibleServices`.
- A type that a constructor reads as a list, and one of those takes one of, takes more, and the one taken is then the plugin's.

Only what is registered before `LoadAll` is protected: a `TryAdd` of the host's after it adds nothing where a plugin has the type.

Every `AddDbContext` registers a `DbContextOptions`. In a host that names Entity Framework Core in `SharedAssemblies` only one
plugin can call it, and none where the host does itself. Where each plugin brings its own copy, the types are its own.

What a plugin adds to options is not looked at, and the names there are the whole server's. A health check or an authentication
scheme with a name that is taken fails the server, not the plugin, so put the plugin's id in: `AddCheck("{id}.storage", ...)`.

## A plugin's hosted services

ASP.NET Core does not start a server when a hosted service throws as it is made or started, and stops it when a `BackgroundService`
throws later. The loader puts a guard before each hosted service of a plugin's: a failure is logged with the plugin's id, and the
server and the rest of the plugin go on without the service, which is not started again. One that cannot be made because something
it depends on is not registered still has its plugin skipped.

Guarded are the hosted services of classes in the plugin's own assemblies and in packages it brings, and any that a method of
theirs makes.

The server waits 30 seconds for each to start, then goes on. The service may still start after that. Override
`HostedServiceStartLimit` in the host's class for another limit, or `Timeout.InfiniteTimeSpan` for none.

```csharp
foreach (HostedServiceProblem problem in plugins.ProblemsOf("markdown"))
{
    // problem.Service is "SyncWorker", problem.Reason "No connection.", and problem.Kind one of
    //   FailedToStart   it threw as it was made or started
    //   Stopped         its work threw later
    //   Late            it has not started within the limit, until it has
    logger.LogWarning("{Problem}", problem);   // SyncWorker could not be started: No connection.
}
```

The list has one problem for each guarded service that has failed or is late. It is empty when there is none, and for an id that is
not loaded. A `BackgroundService` that has done its work and ended is no failure.

A service gets each call once the one before has ended, also when the server is already further on. When the server stops
while the service still starts, the token of its start is cancelled, and it is told to stop once that has ended. It has 5
seconds for that, or until two seconds after `HostOptions.ShutdownTimeout` if that comes first, so one that never ends its
start does not hold the server up for long. At Ctrl+C, SIGTERM or `StopApplication` all services still starting share those
seconds; code that calls `app.StopAsync()` alone waits them out for each in turn, unless `ServicesStopConcurrently` is on. A
service that has started has until two seconds after `ShutdownTimeout`. One still busy when its time is up is told nothing
further, not even to stop if it was still starting. What a service throws as it stops is only logged.

The guard does not cover:

- a hosted service of a class the plugin shares with the host, such as the one `AddHealthChecks` adds, and the plugin's code it runs
- a hosted service's `Dispose` that throws
- a `HostOptions.StartupTimeout` of the host's that is up before the limit above: the server does not start
- options with `ValidateOnStart`, and an `IStartupFilter`, that throw: the server does not start
- an exception on a thread the plugin has started itself, which ends any .NET process

A plugin that looks for its own service among `GetServices<IHostedService>()` does not find it there. It registers the class as a
service too, and hands that out:
`services.AddSingleton<SyncWorker>().AddHostedService(provider => provider.GetRequiredService<SyncWorker>())`.

## Controllers

Every controller in a plugin's assembly answers under `/api/plugins/{id}/`, followed by the route it declares, and is left
out of the API description. An action that declares no route is not served, also where the host maps conventional routes.
The names it gives its routes and endpoints get `plugins/{id}/` before them, so they never clash with the host's: a plugin
that links to its route `list` by name asks for `plugins/{id}/list`. Endpoints a plugin adds some other way, such as in
middleware, are its full trust.

Every host says who may call them, in `AccessTo`, which is asked for each action with the attributes on its controller and on it.
It is asked once about each action, as the plugin is loaded, and the answer holds while the server runs. An action that only a
later change to the host's MVC brings is asked about when it appears, and what `AccessTo` throws then fails the server, not the
plugin.

- A policy guards the action whatever it declares, `[AllowAnonymous]` included. Roles, schemes and named policies of an
  `[Authorize]` of its own hold too; a plain `[Authorize]` asks for this policy, not the host's default one. A host that does
  not call `UseAuthorization` answers such an action with an error.
- A policy needs endpoint routing, ASP.NET Core's default. In a host that turns `MvcOptions.EnableEndpointRouting` off for
  `UseMvc`, plugins with a server assembly are skipped, or the server does not start.
- Null leaves it as it is written: open to anyone, unless it carries `[Authorize]` or the host has a fallback policy, which
  `[AllowAnonymous]` opts out of.

## Web UI files

The `ui` folder, and nothing else of a plugin, is served at `/plugins/{id}/{hash}/`, to be cached for good: the hash is of
every file in it. It is taken once, at startup, so a plugin's folder must not change under a running server. `PluginUi` has
the addresses of the module and the stylesheet. A `ui` folder without a `plugin.js` is not served, nor is a file or folder
whose name starts with a dot.

**Anyone may read these files.** A browser loads modules and styles without a token, so `UsePluginAssets` comes before
authorization, and `AccessTo` does not cover them: nothing secret belongs in `ui`.

What a module exports is between the app and its plugins. The server tells the app where they are:

```csharp
app.MapGet("/api/plugin-uis", () => plugins.Uis.Select(ui => new { ui.PluginId, ui.ModuleAddress, ui.StylesheetAddress }));
```

and the app loads each, its stylesheet first:

```ts
interface PluginUi { pluginId: string; moduleAddress: string; stylesheetAddress: string | null }

async function loadPlugin({ moduleAddress, stylesheetAddress }: PluginUi): Promise<unknown> {
  if (stylesheetAddress) {
    const link = Object.assign(document.createElement('link'), { rel: 'stylesheet', href: stylesheetAddress });
    await new Promise((resolve, reject) => {
      link.onload = resolve;
      link.onerror = reject;
      document.head.append(link);
    });
  }

  // The address is known only now, so Vite is told to leave it alone.
  const module = await import(/* @vite-ignore */ moduleAddress);
  return module.default;
}

const uis: PluginUi[] = await (await fetch('/api/plugin-uis')).json();
const loaded = await Promise.allSettled(uis.map(loadPlugin)); // one that fails leaves the rest
```

[`@easyreasy/plugin-build`](../EasyReasy.Plugins.Build/README.md) builds such a folder from a plugin's TypeScript, sharing React and
the app's own modules with it.

## Checking a plugin before installing it

```csharp
if (args.Contains(PluginCheckCommand.Flag))
{
    return PluginCheckCommand.Run(args, loader, () => AddServerServices(WebApplication.CreateBuilder().Services), Console.Out, Console.Error);
}
```

`AddServerServices` is the host's own method: it registers all that the server does before `LoadAll`, and returns the
`IMvcBuilder` that `AddControllers` answers.

`<server> --check-plugin <folder>` loads the plugin as the server does, among the same registrations, but for `Prepare`, and
throws it all away. It exits with 0 when nothing it looks at would have the server skip the plugin, 1 when something would,
with the reason on standard error, and 2 when the arguments are wrong. It does not see what only the server does: a failure in
`Prepare`, or another plugin with the same id or one loaded before it that has registered the same type. Nor does it start the
plugin's hosted services, so one that fails at once passes.

## Running a plugin's work in a child process

`loader.RegisterOnly(folder, services)` has a plugin register what it adds and answers its manifest and registrations. Its
controllers and web UI are not looked at, it is not prepared, and the services passed get none of its own. A child process
uses it to make and run the part of a plugin the host keeps out of its own process. So `Register`, and a plugin's own
registration, run in the server, in the check and in each such process: neither may have effects of its own.
`PluginFailure.CauseOf` finds, in an exception from a plugin's code, the one that says why.
