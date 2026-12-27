import { execFileSync } from 'node:child_process';
import { createRequire } from 'node:module';
import { build } from 'vite';
import { pluginConfig } from './pluginConfig.ts';
import type { PluginBuildHost } from './pluginHost.ts';
import { readManifest } from './pluginManifest.ts';

/**
 * Checks the types of the plugin in `folder`, by its own `tsconfig.json`, and builds it into its `dist`, with the .NET
 * project in its `server` folder when its `plugin.json` names a server assembly. Throws when any of it fails.
 */
export async function buildPlugin(host: PluginBuildHost, folder: string): Promise<void> {
  const manifest = readManifest(host, folder);

  run('Checking its types', folder, process.execPath, [createRequire(import.meta.url).resolve('typescript/bin/tsc'), '--noEmit', '-p', '.']);
  await build(pluginConfig(host, folder, manifest));

  if (manifest.serverAssembly) {
    // For no one runtime, so one plugin folder is for every platform. After the build above, which empties dist.
    run('Publishing its server part', folder, 'dotnet', ['publish', 'server', '--configuration', 'Release', '--output', 'dist']);
  }
}

function run(step: string, folder: string, command: string, args: string[]): void {
  try {
    execFileSync(command, args, { cwd: folder, stdio: 'inherit' });
  } catch (error) {
    throw new Error(`${step} failed.`, { cause: error });
  }
}
