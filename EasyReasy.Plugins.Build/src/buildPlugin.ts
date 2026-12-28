import { execFileSync } from 'node:child_process';
import { createRequire } from 'node:module';
import { stripVTControlCharacters } from 'node:util';
import * as vite from 'vite';
import type { Rollup } from 'vite';
import { pluginConfig } from './pluginConfig.ts';
import type { PluginBuildHost } from './pluginHost.ts';
import { readManifest } from './pluginManifest.ts';
import { PluginRefusedError } from './pluginRefusedError.ts';

/**
 * Checks the types of the plugin in `folder`, by its own `tsconfig.json`, and builds it into its `dist`, with the .NET
 * project in its `server` folder when its `plugin.json` names a server assembly. Answers whether it was built: when the
 * plugin is refused, it writes the reason and sets the process's exit code to 1. Any other error is thrown.
 */
export async function buildPlugin(host: PluginBuildHost, folder: string): Promise<boolean> {
  try {
    await build(host, folder);
    return true;
  } catch (error) {
    if (!isRefusal(error)) throw error;
    console.error(error.message);
    process.exitCode = 1;
    return false;
  }
}

/** The Vite plugins that throw what is wrong with a stylesheet and an SVG as they come upon it. */
const READERS_OF_THE_PLUGINS_FILES: ReadonlySet<string | undefined> = new Set(['vite:css', 'vite-plugin-svgr']);

/** Whether `error` says what is wrong with the plugin, rather than that something here or in one of the host's checks is. */
function isRefusal(error: unknown): error is Error {
  if (error instanceof PluginRefusedError) return true;
  if (!(error instanceof Error)) return false;

  // What a Vite plugin says with `this.error` gets this name; an error it did not mean to throw keeps its own.
  return error.name === 'RollupError'
    || READERS_OF_THE_PLUGINS_FILES.has((error as Rollup.RollupError).plugin)
    // Vite throws a plain error for a package that is not installed, its message in color where the output has it.
    || stripVTControlCharacters(error.message).startsWith('[vite]: Rollup failed to resolve import');
}

async function build(host: PluginBuildHost, folder: string): Promise<void> {
  const manifest = readManifest(host, folder);
  // Before the types, since the host may refuse the plugin by its manifest.
  const config = pluginConfig(host, folder, manifest);

  run('Checking its types', folder, process.execPath, [createRequire(import.meta.url).resolve('typescript/bin/tsc'), '--noEmit', '-p', '.']);
  await vite.build(config);

  if (manifest.serverAssembly) {
    // For no one runtime, so one plugin folder is for every platform. After the build above, which empties dist.
    run('Publishing its server part', folder, 'dotnet', ['publish', 'server', '--configuration', 'Release', '--output', 'dist']);
  }
}

function run(step: string, folder: string, command: string, args: string[]): void {
  try {
    execFileSync(command, args, { cwd: folder, stdio: 'inherit' });
  } catch (error) {
    throw new PluginRefusedError(`${step} failed.`, { cause: error });
  }
}
