import { join, resolve } from 'node:path';
import react from '@vitejs/plugin-react';
import autoprefixer from 'autoprefixer';
import type { InlineConfig, Plugin } from 'vite';
import svgr from 'vite-plugin-svgr';
import { ownClassesOnly } from './ownClasses.ts';
import { type PluginBuildHost, packageOf, sharedNames, sharedPackages } from './pluginHost.ts';
import type { PluginManifest } from './pluginManifest.ts';
import { pluginStyles, withoutArbitraryProperties } from './pluginStyles.ts';

/**
 * The Vite config of the plugin in `folder`, whose `plugin.json` is `manifest`: builds `src/plugin.tsx`, with what it imports,
 * into a plugin folder in `dist`. What the plugin shares with the app stays an import the browser resolves, and everything
 * else is addressed relative to the module, so the plugin does not know where it is served.
 */
export function pluginConfig(host: PluginBuildHost, folder: string, manifest: PluginManifest): InlineConfig {
  const root = resolve(folder);

  return {
    configFile: false,
    root,
    base: './',
    publicDir: false,
    plugins: [
      svgr(),
      react(),
      refuseUnshared(host),
      ownClassesOnly(host),
      writesManifest(host, manifest),
      ...(host.checks?.(manifest) ?? []),
    ],
    css: {
      postcss: { plugins: [pluginStyles(host, manifest.id, [join(root, 'src/**/*.{ts,tsx}')]), withoutArbitraryProperties(), autoprefixer()] },
    },
    worker: { format: 'es' },
    build: {
      outDir: 'dist',
      emptyOutDir: true,
      // Where workers go, which the names below leave out.
      assetsDir: 'ui',
      target: 'es2022',
      modulePreload: false,
      // One stylesheet, for the app to load before it shows the plugin, whatever is lazy inside it.
      cssCodeSplit: false,
      // What a CommonJS package requires of the app comes as a namespace: not every shared module has a default.
      commonjsOptions: { esmExternals: true },
      rollupOptions: {
        input: join(root, 'src/plugin.tsx'),
        preserveEntrySignatures: 'strict',
        external: sharedNames(host),
        output: {
          entryFileNames: 'ui/plugin.js',
          chunkFileNames: 'ui/[name]-[hash].js',
          // Vite's one stylesheet, whose original name is this alone. One imported by its address, with `?url`, has its path.
          assetFileNames: ({ originalFileNames }) => (originalFileNames.includes('style.css') ? 'ui/plugin.css' : 'ui/[name]-[hash][extname]'),
        },
      },
    },
  };
}

/** Refuses a module of a shared package that is not shared itself: bundled, it would bring a second React. */
function refuseUnshared(host: PluginBuildHost): Plugin {
  const names = sharedNames(host);
  const packages = sharedPackages(host);

  return {
    name: `${host.name}:refuse-unshared`,
    enforce: 'pre',
    resolveId(id, importer) {
      if (!names.includes(id) && packages.has(packageOf(id))) {
        this.error(`${id}, which ${importer} imports, is not among the modules the app shares: ${names.join(', ')}.`);
      }
      return undefined;
    },
  };
}

/** Writes plugin.json beside the ui folder. */
function writesManifest(host: PluginBuildHost, manifest: object): Plugin {
  return {
    name: `${host.name}:plugin-manifest`,
    generateBundle() {
      this.emitFile({ type: 'asset', fileName: 'plugin.json', source: `${JSON.stringify(manifest, null, 2)}\n` });
    },
  };
}
