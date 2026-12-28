import { readFileSync } from 'node:fs';
import { createRequire } from 'node:module';
import { resolve } from 'node:path';
import { createIdResolver, type HtmlTagDescriptor, type Plugin, type ResolvedConfig, type Rollup } from 'vite';
import { hasDefaultExport } from './defaultExport.ts';
import { type PluginBuildHost, type SharedModule, appPackageJson, sharedNames, sourceOf } from './pluginHost.ts';

/**
 * For the app's own Vite config: makes the shared modules reachable to plugins, which the browser imports as they are. Each
 * gets an entry of its own, sharing its chunks with the app's, and the app's pages an import map from the bare names to
 * them. In the dev server the entries are virtual modules.
 */
export function sharedModules(host: PluginBuildHost): Plugin {
  const names = sharedNames(host);
  const prefix = `\0${host.name}-shared:`;
  let isBuild = false;
  let config: ResolvedConfig;

  function importMap(page: string, addressOf: (name: string) => string): HtmlTagDescriptor[] {
    const base = config.base === './' || config.base === '' ? toTheRootFrom(page) : config.base;
    const imports = Object.fromEntries(names.map((name) => [name, base + addressOf(name)]));
    return [{ tag: 'script', attrs: { type: 'importmap' }, children: JSON.stringify({ imports }, null, 2), injectTo: 'head-prepend' }];
  }

  return {
    name: `${host.name}:shared-modules`,
    config({ root = '.', build }, { command }) {
      isBuild = command === 'build';
      if (!isBuild) return undefined;

      const pages = build?.rollupOptions?.input ?? resolve(root, 'index.html');
      if (Array.isArray(pages)) throw new Error('Name the app\'s entries: build.rollupOptions.input must be an object, not a list, for the shared modules to be added to it.');
      const appEntries = typeof pages === 'string' ? { index: pages } : pages;
      const sharedEntries = Object.fromEntries(names.map((name) => [entryNameOf(name), prefix + name]));
      return { build: { rollupOptions: { input: { ...appEntries, ...sharedEntries }, preserveEntrySignatures: 'strict' } } };
    },
    configResolved(resolved) {
      config = resolved;
    },
    resolveId(id, importer) {
      if (id.startsWith(prefix)) return id;
      return importer?.startsWith(prefix) ? this.resolve(id, appPackageJson(host), { skipSelf: true }) : undefined;
    },
    async load(id) {
      const module = host.shared.find(({ name }) => id === prefix + name);
      if (!module) return undefined;

      // The package's own file, which in the dev server is not the one it is served from.
      return reExport(host, module, async (name) => {
        const file = await createIdResolver(config)(this.environment, name, appPackageJson(host));
        if (!file) throw new Error(`The shared module ${name} is not installed in ${host.root}.`);
        return file.split('?')[0];
      });
    },
    transformIndexHtml: {
      order: 'post',
      handler(_, { bundle, path }) {
        if (!isBuild) return importMap(path, (name) => `@id/${(prefix + name).replace('\0', '__x00__')}`);

        const chunks = Object.values(bundle ?? {}).filter((output): output is Rollup.OutputChunk => output.type === 'chunk');
        return importMap(path, (name) => {
          const chunk = chunks.find((each) => each.facadeModuleId === prefix + name);
          if (!chunk) throw new Error(`The build made no entry for the shared module ${name}.`);
          return chunk.fileName;
        });
      },
    },
  };
}

/** From the page at `path`, such as `/admin/index.html`, to the folder the app is in. */
function toTheRootFrom(path: string): string {
  return '../'.repeat(path.split('/').length - 2) || './';
}

/** What the entry of the shared module `name` is called: `shared-tanstack-react-query`. */
function entryNameOf(name: string): string {
  return `shared-${name.replace(/[^a-z0-9]+/gi, '-').replace(/^-/, '')}`;
}

/** A module exporting all that the shared `module` exports. `fileOf` finds the file an import comes to. */
async function reExport(host: PluginBuildHost, module: SharedModule, fileOf: (id: string) => Promise<string>): Promise<string> {
  if (module.isCommonJs) return `export { ${commonJsNames(host, module.name).join(', ')} } from '${module.name}';`;

  const source = module.source && sourceOf(host, module.source);
  const from = JSON.stringify(source ?? module.name);
  const file = source ?? await fileOf(module.name);
  // `*` leaves the default out, and naming it fails where there is none.
  const isDefaultToo = hasDefaultExport(file, readFileSync(file, 'utf8'));
  return `export * from ${from};${isDefaultToo ? `\nexport { default } from ${from};` : ''}`;
}

/** The names the CommonJS module `name` exports. Its default is the whole of it, unless it was compiled from an ES module. */
function commonJsNames(host: PluginBuildHost, name: string): string[] {
  const exported = createRequire(appPackageJson(host))(name) as { __esModule?: boolean };
  const names = Object.keys(exported).filter((each) => each !== 'default' && /^[A-Za-z_$][\w$]*$/.test(each));
  return exported.__esModule && !('default' in exported) ? names : ['default', ...names];
}
