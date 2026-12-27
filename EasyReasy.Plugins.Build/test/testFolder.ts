import { spawnSync } from 'node:child_process';
import { mkdirSync, mkdtempSync, readFileSync, rmSync, writeFileSync } from 'node:fs';
import { dirname, join, resolve } from 'node:path';
import { afterEach, beforeEach, vi } from 'vitest';

export interface TestFolder {
  readonly path: string;
  write: (files: Record<string, string>) => void;
  read: (path: string) => string;
  /** Runs a script of the folder's in a Node of its own, from the folder, as a host's own scripts run. */
  run: (script: string, args?: string[], env?: NodeJS.ProcessEnv) => { status: number | null; stdout: string; stderr: string };
}

/**
 * Gives each test a folder called `name` to build in, deleted afterwards, with the build as a release's: Vitest's own
 * NODE_ENV is `test`. It lies in this package, so that it finds the packages installed here.
 */
export function useTestFolder(name: string): TestFolder {
  let home = '';

  const folder: TestFolder = {
    get path() {
      return join(home, name);
    },
    write(files) {
      for (const [path, contents] of Object.entries(files)) {
        mkdirSync(dirname(join(folder.path, path)), { recursive: true });
        writeFileSync(join(folder.path, path), contents);
      }
    },
    read: (path) => readFileSync(join(folder.path, path), 'utf8'),
    run: (script, args = [], env = {}) =>
      spawnSync(process.execPath, [script, ...args], { cwd: folder.path, encoding: 'utf8', env: { ...process.env, ...env } }),
  };

  beforeEach(() => {
    vi.stubEnv('NODE_ENV', 'production');
    mkdirSync(resolve('test-results'), { recursive: true });
    home = mkdtempSync(resolve('test-results/build-'));
    mkdirSync(folder.path);
  });

  afterEach(() => {
    vi.unstubAllEnvs();
    rmSync(home, { recursive: true, force: true });
  });

  return folder;
}
