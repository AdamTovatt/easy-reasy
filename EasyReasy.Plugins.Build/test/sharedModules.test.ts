import { once } from 'node:events';
import { createServer as createHttpServer } from 'node:http';
import type { AddressInfo } from 'node:net';
import { join } from 'node:path';
import { build, createServer, type InlineConfig, type Rollup } from 'vite';
import { beforeEach, describe, expect, it } from 'vitest';
import { type SharedModule, sharedModules } from '../src/index.ts';
import { sampleHost } from './sampleHost.ts';
import { useTestFolder } from './testFolder.ts';

const SHARED = sampleHost().shared;
const SHARED_NAMES = SHARED.map(({ name }) => name);

type Output = Rollup.RollupOutput['output'];

function importsIn(page: string): Record<string, string> {
  return (JSON.parse(/<script type="importmap">([^<]+)<\/script>/.exec(page)![1]) as { imports: Record<string, string> }).imports;
}

function pageIn(output: Output): string {
  return String((output.find((each) => each.fileName === 'index.html') as Rollup.OutputAsset).source);
}

/** What the entry of the shared module `name` exports. */
function exportsOf(output: Output, name: string): string[] {
  const address = importsIn(pageIn(output))[name];
  return (output.find((each) => `/${each.fileName}` === address) as Rollup.OutputChunk).exports;
}

describe('the modules shared with plugins', () => {
  const folder = useTestFolder('app');

  function configOf(shared: readonly SharedModule[]): InlineConfig {
    return { root: folder.path, configFile: false, logLevel: 'silent', plugins: [sharedModules(sampleHost({ root: folder.path, shared }))] };
  }

  async function buildApp(config: InlineConfig = {}, shared = SHARED): Promise<Output> {
    const result = await build({ ...configOf(shared), ...config, build: { write: false, ...config.build } });
    return (result as Rollup.RollupOutput).output;
  }

  /**
   * What the dev server serves of each shared module, from where the import map in its page says: the packages as they are,
   * unless `optimizeDeps` has it bundle them first, as it does by default.
   */
  async function serveApp(shared = SHARED, optimizeDeps: InlineConfig['optimizeDeps'] = { noDiscovery: true }): Promise<Record<string, string>> {
    const server = await createServer({
      ...configOf(shared),
      server: { middlewareMode: true, ws: false },
      optimizeDeps,
    });
    const http = createHttpServer(server.middlewares).listen(0, '127.0.0.1');
    try {
      await once(http, 'listening');
      const { port } = http.address() as AddressInfo;
      const get = async (address: string) => {
        const response = await fetch(`http://127.0.0.1:${port}${address}`);
        expect([address, response.status]).toEqual([address, 200]);
        return response.text();
      };
      const imports = importsIn(await server.transformIndexHtml('/', folder.read('index.html')));
      const served: Record<string, string> = {};
      for (const [name, address] of Object.entries(imports)) {
        served[name] = await get(address);
        // What it passes on is served too.
        for (const [, imported] of served[name].matchAll(/ from "(\/[^"]+)"/g)) await get(imported);
      }
      return served;
    } finally {
      http.close();
      http.closeAllConnections();
      await server.close();
    }
  }

  beforeEach(() => {
    folder.write({
      'package.json': '{ "type": "module" }',
      'index.html': '<html><head></head><body><script type="module" src="/src/main.ts"></script></body></html>',
      'src/main.ts': `
        import { useState } from 'react';
        import { useQuery } from '@tanstack/react-query';
        import { Link } from 'react-router-dom';
        import './plugin/index.ts';
        console.log(useState, useQuery, Link);`,
      'src/plugin/index.ts': 'export const fromTheApp = 1;',
    });
  });

  it('each have an entry the import map names, ahead of the app\'s own', async () => {
    const page = pageIn(await buildApp());

    expect(Object.keys(importsIn(page))).toEqual(SHARED_NAMES);
    expect(page.indexOf('importmap')).toBeLessThan(page.indexOf('type="module"'));
  });

  it.each([
    ['react', ['default', 'useState', 'createContext', 'lazy']],
    ['react/jsx-runtime', ['jsx', 'jsxs', 'Fragment']],
    ['react-dom', ['default', 'createPortal', 'flushSync']],
    ['@tanstack/react-query', ['useQuery', 'useQueryClient', 'QueryClient']],
    ['react-router-dom', ['useNavigate', 'Link']],
  ])('export what %s does', async (name, names) => {
    expect(exportsOf(await buildApp(), name)).toEqual(expect.arrayContaining(names));
  });

  it('export a default only where there is one', async () => {
    folder.write({
      'src/plugin/index.ts': 'export const fromTheApp = 1; export default function define() {}',
      'node_modules/esm/package.json': '{ "name": "esm", "type": "module", "exports": { ".": { "import": "./index.js" } } }',
      'node_modules/esm/index.js': 'const all = 1; export { all as default, all as named };',
    });

    const output = await buildApp({}, [...SHARED, { name: 'esm' }]);

    expect(exportsOf(output, '@sample/plugin').sort()).toEqual(['default', 'fromTheApp']);
    expect(exportsOf(output, 'esm').sort()).toEqual(['default', 'named']);
    expect(exportsOf(output, '@tanstack/react-query')).not.toContain('default');
  });

  it('export what a CommonJS package compiled from an ES module does, whatever its names', async () => {
    const compiled = (names: string) => `Object.defineProperty(exports, '__esModule', { value: true }); ${names}`;
    folder.write({
      'node_modules/compiled/package.json': '{ "name": "compiled", "main": "index.js" }',
      'node_modules/compiled/index.js': compiled('exports.all = "all"; exports.delete = "delete"; exports.default = "default";'),
      'node_modules/bare/package.json': '{ "name": "bare", "main": "index.js" }',
      'node_modules/bare/index.js': compiled('exports.one = "one";'),
    });
    const config = { build: { write: true } };

    const output = await buildApp(config, [...SHARED, { name: 'compiled', isCommonJs: true }, { name: 'bare', isCommonJs: true }]);

    expect(exportsOf(output, 'compiled').sort()).toEqual(['all', 'default', 'delete']);
    expect(exportsOf(output, 'bare')).toEqual(['one']);
    const file = join(folder.path, 'dist', importsIn(pageIn(output)).compiled);
    const module = await import(file) as Record<string, unknown>;
    expect([module.all, module.delete, module.default]).toEqual(['all', 'delete', 'default']);
  });

  it('are one copy, the app\'s own', async () => {
    const output = await buildApp({ build: { minify: false } });

    const holding = (module: RegExp) => output.filter((each) => each.type === 'chunk' && Object.keys(each.modules).some((id) => module.test(id)));
    expect(holding(/\/react\/cjs\/react\.production/)).toHaveLength(1);
    expect(holding(/\/@tanstack\/react-query\/.*\/QueryClientProvider\./)).toHaveLength(1);
    expect(holding(/\/react-router\/dist\//)).toHaveLength(1);
    expect(holding(/\/src\/plugin\/index\.ts$/)).toHaveLength(1);
  });

  it('are added to the entries the app names itself', async () => {
    folder.write({ 'other.html': folder.read('index.html') });
    const input = { index: join(folder.path, 'index.html'), other: join(folder.path, 'other.html') };

    const output = await buildApp({ build: { rollupOptions: { input } } });

    expect(output.map((each) => each.fileName)).toEqual(expect.arrayContaining(['index.html', 'other.html']));
    expect(exportsOf(output, '@sample/plugin')).toEqual(['fromTheApp']);
  });

  it('are added to the one entry the app gives', async () => {
    folder.write({ 'other.html': folder.read('index.html') });

    const output = await buildApp({ build: { rollupOptions: { input: join(folder.path, 'other.html') } } });

    expect(output.map((each) => each.fileName).filter((file) => file.endsWith('.html'))).toEqual(['other.html']);
  });

  it('refuse entries given as a list, which has no names to add theirs to', async () => {
    const input = [join(folder.path, 'index.html')];

    await expect(buildApp({ build: { rollupOptions: { input } } })).rejects.toThrow('must be an object, not a list');
  });

  it('are found from the host\'s root, wherever the page is', async () => {
    folder.write({
      'node_modules/hosts/package.json': '{ "name": "hosts", "type": "module", "main": "index.js" }',
      'node_modules/hosts/index.js': 'export const hosts = 1;',
      '../page/index.html': '<html><head></head><body></body></html>',
    });

    const output = await buildApp({ root: join(folder.path, '../page') }, [{ name: 'hosts' }]);

    expect(exportsOf(output, 'hosts')).toEqual(['hosts']);
  });

  it('must be installed', async () => {
    await expect(buildApp({}, [{ name: 'not-there' }])).rejects.toThrow('The shared module not-there is not installed in');
  });

  it.each([['/shop/', '/shop/assets/'], ['./', './assets/'], ['', './assets/']])('are addressed from the app\'s base, %j', async (base, start) => {
    const imports = importsIn(pageIn(await buildApp({ base })));

    expect(Object.keys(imports)).toEqual(SHARED_NAMES);
    expect(Object.values(imports).filter((address) => !address.startsWith(start))).toEqual([]);
  });

  it('are addressed from each page, when the app\'s base is relative', async () => {
    folder.write({ 'admin/users/index.html': folder.read('index.html').replace('/src/main.ts', '../../src/main.ts') });
    const input = { index: join(folder.path, 'index.html'), users: join(folder.path, 'admin/users/index.html') };

    const output = await buildApp({ base: './', build: { rollupOptions: { input } } });

    const page = output.find((each) => each.fileName === 'admin/users/index.html') as Rollup.OutputAsset;
    for (const address of Object.values(importsIn(String(page.source)))) expect(address).toMatch(/^\.\.\/\.\.\/assets\//);
  });

  it('are served by the dev server bundled, as it does with packages', async () => {
    // Named here, since Vite does not finish closing a server that is still bundling what it came upon late.
    const served = await serveApp(SHARED, { include: SHARED_NAMES.filter((name) => name !== '@sample/plugin') });

    expect(Object.keys(served)).toEqual(SHARED_NAMES);
    expect(served.react).toContain('useState');
    expect(served['@tanstack/react-query']).toMatch(/export \* from .*\/\.vite\/deps\/.*react-query/);
  });

  it('are each served by the dev server where the import map says', async () => {
    const served = await serveApp();

    expect(Object.keys(served)).toEqual(SHARED_NAMES);
    expect(served.react).toContain('useState');
    expect(served['react/jsx-runtime']).toContain('jsxs');
    expect(served['react-dom']).toContain('createPortal');
    expect(served['@tanstack/react-query']).toMatch(/export \* from .*react-query/);
    expect(served['react-router-dom']).toMatch(/export \* from .*react-router-dom/);
    expect(served['@sample/plugin']).toMatch(/export \* from .*\/src\/plugin\/index\.ts/);
  });
});
