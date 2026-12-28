import { execFileSync } from 'node:child_process';
import { mkdirSync, readdirSync } from 'node:fs';
import { createRequire } from 'node:module';
import { join, resolve } from 'node:path';
import { expect, it } from 'vitest';
import { useTestFolder } from './testFolder.ts';

const folder = useTestFolder('host');

// Node strips no types under node_modules, so what is published is not what the other tests run.
it('works as it is published', () => {
  const installed = join(folder.path, 'node_modules/@easyreasy/plugin-build');
  mkdirSync(installed, { recursive: true });
  execFileSync('npm', ['pack', '--pack-destination', folder.path], { cwd: resolve('.'), stdio: 'pipe', shell: process.platform === 'win32' });
  const archive = readdirSync(folder.path).find((file) => file.endsWith('.tgz'))!;
  execFileSync('tar', ['-xzf', archive, '--strip-components=1', '-C', installed], { cwd: folder.path });
  folder.write({
    'package.json': '{ "type": "module" }',
    'tsconfig.json': '{ "compilerOptions": { "strict": true, "noEmit": true, "module": "NodeNext", "target": "ES2023", "types": ["node"], "skipLibCheck": true }, "include": ["*.ts"] }',
    'host.ts': `
      import * as all from '@easyreasy/plugin-build';
      const host = all.definePluginHost({ name: 'shop', root: import.meta.dirname, shared: [], preset: {}, appStyles: {}, version: '1.0.0' });
      // @ts-expect-error A host has a name, which is only known to be missing where the types are found.
      all.definePluginHost({ root: host.root });
      console.log(host.name, Object.keys(all).sort().join(' '));`,
  });

  execFileSync(process.execPath, [createRequire(import.meta.url).resolve('typescript/bin/tsc'), '-p', '.'], { cwd: folder.path, stdio: 'pipe' });
  const { stdout, stderr } = folder.run('host.ts');

  expect(stdout.trim(), stderr).toBe('shop PluginRefusedError buildPlugin definePluginHost sharedModules testPlugin');
});
