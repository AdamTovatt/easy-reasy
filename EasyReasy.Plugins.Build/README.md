# @easyreasy/plugin-build

[← Back to EasyReasy System](../README.md)

[![npm](https://img.shields.io/badge/npm-@easyreasy/plugin--build-blue.svg)](https://www.npmjs.com/package/@easyreasy/plugin-build)

Builds the web UI half of the plugins a server loads with [EasyReasy.Plugins](../EasyReasy.Plugins/README.md), for apps made with
React, Vite 7 and Tailwind 3.

- A plugin shares the app's own React, and whatever else the app names, through an import map.
- A plugin's Tailwind classes carry its id as a prefix, so its styles and the app's never meet. One of the app's utilities
  without it, in a class attribute, a call to `cn` or a stylesheet, fails the build.
- A plugin does not know where it is served.

Only the app (the *host*) installs it. Plugins are built with the host's packages. It needs Node 22.18 or later, TypeScript 5.9
and Vitest 4.

## Setting up a host

```bash
npm install --save-dev @easyreasy/plugin-build
```

**1. The host**, in a file such as `pluginHost.ts` in the app's folder:

```ts
import { definePluginHost } from '@easyreasy/plugin-build';
import { preset } from './tailwind/preset.js';
import appStyles from './tailwind.config.js';

export const host = definePluginHost({
  name: 'shop',
  root: import.meta.dirname,
  shared: [
    { name: 'react', isCommonJs: true },
    { name: 'react/jsx-runtime', isCommonJs: true },
    { name: 'react-dom', isCommonJs: true },
    { name: 'react-router-dom', passesOn: ['react-router'] },
    { name: '@shop/plugin', source: 'src/plugin/index.ts' },
  ],
  preset,
  appStyles,
});
```

| | |
|---|---|
| `name` | Starts the names of the build's own Vite plugins. |
| `root` | The full path of the app's folder, which holds its `package.json`. |
| `shared` | The modules plugins get from the app. `react/jsx-runtime` must be among them, since built JSX imports it. |
| `preset` | The Tailwind config with the scales and colours plugins get. Its plugins are left out. `dark:` follows the class `dark`. |
| `appStyles` | The app's whole Tailwind config, to tell which classes are its utilities. |
| `appStylesheets` | Full paths of stylesheets defining more of them. |
| `version` | Written into every built `plugin.json`, for plugins released with the app. Left out, each plugin gives its own there. |
| `checks` | From a plugin's `plugin.json` to Vite plugins run in its build, any of which may refuse it: [an example](#checks-of-the-hosts-own). |

Of a shared module:

| | |
|---|---|
| `source` | For a module of the app's own: the file it is, from `root`. |
| `isCommonJs` | For a package: must be set for a CommonJS one, or its names are not exported. |
| `passesOn` | For a package: others it re-exports from. A plugin importing one of those would bring a second copy, so that fails the build. |

**2. The app's `vite.config.ts`:**

```ts
export default defineConfig({
  plugins: [react(), sharedModules(host)],
});
```

It gives each shared module an entry of its own and every page an import map, in the build and in the dev server. An app that
sets `build.rollupOptions.input` gives it as an object or a single file, not as a list.

**3. Two scripts** for plugins to run:

```ts
// buildPlugin.ts
import { buildPlugin } from '@easyreasy/plugin-build';
import { host } from './pluginHost.ts';

await buildPlugin(host, process.cwd());
```

```ts
// testPlugin.ts
import { testPlugin } from '@easyreasy/plugin-build';
import { host } from './pluginHost.ts';

await testPlugin(host, process.cwd(), {
  filters: process.argv.slice(2),
  modules: { '@shop/plugin/testing': 'src/plugin/testing.ts' }, // more of the app's own, for tests alone
  alias: { '@': 'src' }, // when the app's own files import each other so: '@/lib/cn'
});
```

**4. A `tsconfig.json`** for plugins to extend, which says where the types of the shared modules are. Beside the app's folder
`app`, for plugins in folders beside it too:

```json
{
  "compilerOptions": {
    "target": "ES2022",
    "lib": ["ES2022", "DOM", "DOM.Iterable"],
    "module": "ESNext",
    "moduleResolution": "bundler",
    "jsx": "react-jsx",
    "strict": true,
    "skipLibCheck": true,
    "noEmit": true,
    "typeRoots": ["./app/node_modules/@types", "./app/node_modules"],
    "types": ["vite/client", "vite-plugin-svgr/client"],
    "paths": {
      "@shop/plugin": ["./app/src/plugin/index.ts"],
      "@shop/plugin/testing": ["./app/src/plugin/testing.ts"],
      "react": ["./app/node_modules/@types/react"],
      "react/*": ["./app/node_modules/@types/react/*"],
      "react-dom": ["./app/node_modules/@types/react-dom"],
      "react-router-dom": ["./app/node_modules/react-router-dom"],
      "vitest": ["./app/node_modules/vitest"]
    }
  }
}
```

A plugin's own is then `{ "extends": "../tsconfig.plugins.json", "include": ["src"] }`.

An app whose own files import each other by an alias adds it here too, as `"@/*": ["./app/src/*"]`, since the types of what it
shares are read from its source. It is not for plugins: a plugin's build and tests refuse a value imported by it. They do not
notice a type, which is gone before anything looks for it.

### Checks of the host's own

`checks` is given the plugin's `plugin.json` and answers Vite plugins to run in its build. A check refuses the plugin by throwing
a `PluginRefusedError`, in any hook of such a plugin, or at once when it needs the manifest alone. A host that releases `shop-linux-x64.zip` and its
plugins as `shop-<id>.zip` side by side, with an updater picking the server's by how its name ends, refuses the ids that would
read as a server's:

```ts
import { definePluginHost, PluginRefusedError } from '@easyreasy/plugin-build';

export const host = definePluginHost({
  // ...
  checks: ({ id }) => {
    if (/(^|-)(linux|osx|win)(-|$)/.test(id)) throw new PluginRefusedError(`shop-${id}.zip would read as a server's release.`);
    return [];
  },
});
```

## A plugin

A folder named after the plugin's id:

```
plugin.json
tsconfig.json
src/plugin.tsx      the module the app loads, as EasyReasy.Plugins' README shows
src/plugin.css      @tailwind components; @tailwind utilities; imported by plugin.tsx
server/             a .NET project, when plugin.json names a serverAssembly
```

`node <app>/buildPlugin.ts` in that folder checks its types, builds `src/plugin.tsx` with what it imports, publishes `server`, and
leaves the plugin folder for the server in `dist`. A plugin that is refused gets the reason written and the exit code 1, and
`buildPlugin` answers `false`, for a script with more to do; it throws on anything unexpected. An SVG imported as
`./icon.svg?react` is a component. The build refuses a plugin for:

- a wrong type, a failed check of the host's or a failed `dotnet publish`,
- an import that is not found, or a stylesheet or an SVG with an error in it,
- an id that is not the folder's name, or not lowercase letters, digits and hyphens,
- a plugin without a version, where the host gives none,
- a module of a shared package that is not shared itself, such as `react-dom/client`: it would bring a second React,
- one of the app's utilities without the prefix. One that only reaches a class through a variable (`const base = 'flex'`), or
  through another function than `cn` (`clsx('flex')`), is not noticed.

`node <app>/testPlugin.ts` runs its tests, `src/**/*.test.ts` and `.tsx`, in happy-dom with the app's own copy of what is shared,
also in the packages the plugin brings. What follows it picks files by part of their path: `testPlugin.ts viewer`.

### Web workers

A worker gets nothing from the app: an import map holds for the page alone. A package a worker imports, React too, is bundled
into it as a copy of its own, and importing one of the app's own modules fails the build.

### Classes

In the plugin `markdown`:

| | |
|---|---|
| A utility | `markdown-flex`, `-markdown-mt-2`, `markdown-w-[10px]` |
| With variants | `hover:markdown-flex`, `dark:md:markdown-hidden`, `[&:hover]:markdown-flex` |
| `group` and `peer` | `markdown-group` on the parent, `group-hover:markdown-flex` inside it. A plain `group` does nothing. |
| An arbitrary property | Not `[mask-type:luminance]`, which can carry no prefix: write it in a stylesheet, in a class of the plugin's own. |

Preflight and the theme's variables are the app's to set.
