import { join, resolve } from 'node:path';
import { pathToFileURL } from 'node:url';
import { normalizePath, type Plugin } from 'vite';
import svgr from 'vite-plugin-svgr';
import type { ViteUserConfig } from 'vitest/config';
import { type PluginBuildHost, packageOf, appPackageJson, sharedPackages, sourceOf } from './pluginHost.ts';

export interface PluginTestOptions {
  /** Which test files to run, by part of their path. All of them when left out. */
  filters?: string[];
  /** More modules of the app's own that plugins' tests may import, such as helpers: from name to file, from the host's `root`. */
  modules?: Readonly<Record<string, string>>;
  /**
   * What the app's own files import the app's folders by, such as `{ '@': 'src' }` for `@/lib/cn`: from name to folder, from the
   * host's `root`. It is for those files alone: a plugin's build does not know it, so in the plugin's own it fails here too, but
   * for an import of types, which is gone before anything looks for it.
   */
  alias?: Readonly<Record<string, string>>;
}

/**
 * Runs the tests of the plugin in `folder`, the .test.ts and .test.tsx files in its `src`, in happy-dom, with what it shares
 * with the app being the app's. Sets the process's exit code when one fails.
 */
export async function testPlugin(host: PluginBuildHost, folder: string, { filters = [], modules = {}, alias = {} }: PluginTestOptions = {}): Promise<void> {
  // Only here, so that an app's Vite config does not load the test runner.
  const { startVitest } = await import('vitest/node');
  const vitest = await startVitest('test', filters, { root: resolve(folder), config: false, run: true }, testConfig(host, resolve(folder), modules, alias));
  await vitest.close();
}

function testConfig(
  host: PluginBuildHost,
  folder: string,
  modules: Readonly<Record<string, string>>,
  alias: Readonly<Record<string, string>>,
): ViteUserConfig {
  const packages = join(folder, 'node_modules');

  return {
    plugins: [svgr(), modulesOfTheApp(host, modules), aliasInTheApp(host, folder, alias)],
    // Vite refuses a file from elsewhere that is imported with a query, as the app's `icon.svg?react` is.
    server: { fs: { allow: [folder, sourceOf(host, '.')] } },
    test: {
      environment: 'happy-dom',
      include: ['src/**/*.test.{ts,tsx}'],
      // The plugin's own packages, which may import what Node cannot, such as a stylesheet.
      server: { deps: { inline: [new RegExp(`^${escapeRegExp(normalizePath(packages))}/`)] } },
      execArgv: ['--import', requiresFromTheApp(host, packages)],
    },
  };
}

/** Has every import of a shared module, and of anything else in a shared package, come to the app's copy. */
function modulesOfTheApp(host: PluginBuildHost, modules: Readonly<Record<string, string>>): Plugin {
  const shared = host.shared.flatMap(({ name, source }) => (source ? [[name, source] as const] : []));
  const files = new Map([...shared, ...Object.entries(modules)]);
  const packages = sharedPackages(host);

  return {
    name: `${host.name}:modules-of-the-app`,
    enforce: 'pre',
    resolveId(id) {
      const source = files.get(id);
      if (source) return sourceOf(host, source);
      return packages.has(packageOf(id)) ? this.resolve(id, appPackageJson(host), { skipSelf: true }) : undefined;
    },
  };
}

/** Has the app's own files find each other by `alias`, and no file of the plugin's, which may lie in the app's folder. */
function aliasInTheApp(host: PluginBuildHost, folder: string, alias: Readonly<Record<string, string>>): Plugin {
  const app = sourceOf(host, '.');
  const plugin = normalizePath(folder);
  const sources = Object.entries(alias).map(([name, source]) => [name.replace(/\/$/, ''), source] as const);

  return {
    name: `${host.name}:alias-in-the-app`,
    enforce: 'pre',
    resolveId(id, importer) {
      if (!importer?.startsWith(`${app}/`) || importer.startsWith(`${plugin}/`)) return undefined;
      const found = sources.find(([name]) => id === name || id.startsWith(`${name}/`));
      if (!found) return undefined;
      const [name, source] = found;
      return this.resolve(sourceOf(host, source) + id.slice(name.length), importer, { skipSelf: true });
    },
  };
}

/**
 * The address of a module that has Node find what the packages in `ofThePlugin` require of a shared package in the app's copy:
 * Vite does not see what a CommonJS module requires. What they import comes to the app's copy by Vite.
 */
function requiresFromTheApp(host: PluginBuildHost, ofThePlugin: string): string {
  const code = `
    import { createRequire, registerHooks } from 'node:module';
    import { pathToFileURL } from 'node:url';
    const packages = new Set(${JSON.stringify([...sharedPackages(host)])});
    const ofThePlugin = ${JSON.stringify(`${pathToFileURL(ofThePlugin).href}/`)};
    const app = ${JSON.stringify(pathToFileURL(appPackageJson(host)).href)};
    const { resolve } = createRequire(app);
    ${packageOf.toString()}
    registerHooks({
      resolve(id, context, next) {
        if (!packages.has(packageOf(id))) return next(id, context);
        // Node takes no other parent for a require, so it is asked anew from the app, which comes back here.
        if (context.parentURL?.startsWith(ofThePlugin)) return { url: pathToFileURL(resolve(id)).href, shortCircuit: true };
        if (context.parentURL !== app) return next(id, context);
        // The file an import gets, or a package with one for each would be there twice.
        return next(id, { ...context, conditions: context.conditions.map((each) => (each === 'require' ? 'import' : each)) });
      },
    });`;
  return `data:text/javascript,${encodeURIComponent(code)}`;
}

function escapeRegExp(text: string): string {
  return text.replace(/[\\^$.*+?()[\]{}|]/g, '\\$&');
}
