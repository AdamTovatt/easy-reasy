# EasyReasy.Plugins

[← Back to EasyReasy System](../README.md)

[![NuGet](https://img.shields.io/badge/nuget-EasyReasy.Plugins-blue.svg)](https://www.nuget.org/packages/EasyReasy.Plugins)

Loads plugins into an ASP.NET Core server from folders, as it starts and without rebuilding it. A plugin can add services,
controllers and web UI files, and whatever else the server's own contract lets it register.

- Each plugin has an `AssemblyLoadContext` of its own, so it may use another version of a package than the server does.
- A plugin that cannot be loaded is skipped with the reason and leaves nothing behind, and the server starts without it.
- A plugin's controllers answer under `/api/plugins/{id}/` whatever routes they declare.

Plugins run with **full trust**: there is no sandbox, and what a loaded plugin does as the server runs, such as a hosted
service that throws, can stop it. Only the server (the *host*) references this package. A plugin
references the host's contract, an assembly of the host's own.

## A plugin folder

```
plugin.json
ui/plugin.js        its part in the web UI, an ES module (optional)
ui/plugin.css       its styles (optional, beside plugin.js)
ui/...              whatever plugin.js loads
<server assembly>   named in plugin.json (optional), with its own packages and deps.json
```

| `plugin.json` | Meaning |
|---|---|
| `id` | Lowercase letters, digits and hyphens. The folder's name means nothing. Of two folders with one id neither is loaded; two links to one folder are one plugin. |
| `name`, `version` | For people to read. |
| `api` | The number the host asks for. Another is not loaded. |
| `serverAssembly` | The path of the server assembly in the folder; left out when there is none. |

Anything else in the file is the host's to read.

## Setting up a host

In the server's own project, the one whose assembly the code below passes to `FrameworkAssemblies`:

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
```

**2. The host's side of it:**

```csharp
public sealed class ShopPluginHost : PluginHost<IShopPlugin, ShopSection, ShopRegistrations>
{
    public override int Api => 1;

    public override string FolderSetting => "SHOP_PLUGINS";

    public override IEnumerable<string> SharedAssemblies => FrameworkAssemblies.NamesIn(typeof(ShopPluginHost).Assembly);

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

    // Optional: the last step at startup, which may have effects.
    public override void Prepare(LoadedPlugin<ShopSection, ShopRegistrations> plugin)
    {
        ShopDatabase.Migrate(plugin.Manifest.Id);
    }
}
```

Whatever these three throw skips that plugin alone, with the message in the reason. A `PluginRefusedException`'s message is
the whole reason.

**3. Loading**, once every service of the host's own that a plugin may need is registered:

```csharp
IMvcBuilder mvc = builder.Services.AddControllers();
// ... the host's own services

PluginLoader<IShopPlugin, ShopSection, ShopRegistrations> loader = new(new ShopPluginHost());
PluginCatalog<ShopSection, ShopRegistrations> plugins = loader.LoadAll(pluginsFolder, mvc, logger);
builder.Services.AddSingleton(plugins);

WebApplication app = builder.Build();
app.UsePluginAssets(plugins.Uis); // before authorization
app.UseRouting();
app.UseAuthorization();
app.MapControllers();
```

`plugins.Loaded` has each plugin's manifest, web UI addresses and registrations; `plugins.Skipped` has the folders that were
not loaded and why. Neither changes while the server runs: a changed plugin takes a restart.

A plugin with a service that cannot be made, because something it depends on is not registered, is skipped. So a service that
plugins depend on, but that is itself made from the catalog, is registered before loading through a factory:

```csharp
PluginCatalog<ShopSection, ShopRegistrations>? plugins = null;
builder.Services.AddSingleton(services => new DiscountList(plugins!.Loaded));
plugins = loader.LoadAll(pluginsFolder, mvc, logger);
```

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

The framework, the contract's assembly and any other in `SharedAssemblies` always come from the host, whatever copy the
plugin brings, so the two agree on their types. A plugin built against a later version of one than the host has is refused
before any of it runs. Add to `SharedAssemblies` every assembly of your own whose types the contract exposes.

`FrameworkAssemblies.NamesIn` reads a list that this package's build targets embed in the project referencing it, so that
must be the project whose assembly you pass.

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

It registers its services in a copy of the host's collection, which replaces the host's once the plugin has loaded. Not undone
for a plugin that fails is what it did to an object already registered: `AddHttpClient<T>` keeps the names of typed clients
in one, so a typed client needs a class name no other plugin's has.

## Controllers

Every controller in a plugin's assembly answers under `/api/plugins/{id}/`, followed by the route it declares, and is left
out of the API description. An action that declares no route is not served, also where the host maps conventional routes.
The names it gives its routes and endpoints get `plugins/{id}/` before them, so they never clash with the host's: a plugin
that links to its route `list` by name asks for `plugins/{id}/list`. Endpoints a plugin adds some other way, such as in
middleware, are its full trust.

**A plugin's controllers are open to anyone** unless they carry `[Authorize]` or the host has a fallback policy, which
`[AllowAnonymous]` opts out of. To decide for all of them, use the `PluginEndpoint` metadata each endpoint carries, whatever
its controller declares:

```csharp
app.UseAuthorization();
app.Use(async (context, next) =>
{
    bool isPlugin = context.GetEndpoint()?.Metadata.GetMetadata<PluginEndpoint>() != null;
    if (isPlugin && context.User.Identity?.IsAuthenticated != true)
    {
        context.Response.StatusCode = StatusCodes.Status401Unauthorized;
        return;
    }

    await next(context);
});
```

## Web UI files

The `ui` folder, and nothing else of a plugin, is served at `/plugins/{id}/{hash}/`, to be cached for good: the hash is of
every file in it. It is taken once, at startup, so a plugin's folder must not change under a running server. `PluginUi` has
the addresses of the module and the stylesheet. A `ui` folder without a `plugin.js` is not served, nor is a file or folder
whose name starts with a dot.

## Checking a plugin before installing it

```csharp
if (args.Contains(PluginCheckCommand.Flag))
{
    return PluginCheckCommand.Run(args, loader, () => AddServerServices(WebApplication.CreateBuilder().Services), Console.Out, Console.Error);
}
```

`<server> --check-plugin <folder>` loads the plugin as the server does, among the same registrations, but for `Prepare`, and
throws it all away. It exits with 0 when nothing it looks at would have the server skip the plugin, 1 when something would,
with the reason on standard error, and 2 when the arguments are wrong. It does not see what only the server does: a failure in
`Prepare`, or another plugin with the same id.

## Running a plugin's work in a child process

`loader.RegisterOnly(folder, services)` has a plugin register what it adds and answers its manifest and registrations. Its
controllers and web UI are not looked at, it is not prepared, and the services passed get none of its own. A child process
uses it to make and run the part of a plugin the host keeps out of its own process. So `Register`, and a plugin's own
registration, run in the server, in the check and in each such process: neither may have effects of its own.
`PluginFailure.CauseOf` finds, in an exception from a plugin's code, the one that says why.
