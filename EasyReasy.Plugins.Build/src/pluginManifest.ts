import { readFileSync } from 'node:fs';
import { basename, join, resolve } from 'node:path';
import type { PluginBuildHost } from './pluginHost.ts';

/** What the build reads of a `plugin.json`; the rest passes through it. */
export interface PluginManifest {
  id: string;
  version: string;
  serverAssembly?: string;
}

/** The `plugin.json` in `folder`, its id and version checked, with the host's version if it gives one. */
export function readManifest(host: PluginBuildHost, folder: string): PluginManifest {
  const manifest = JSON.parse(readFileSync(join(folder, 'plugin.json'), 'utf8')) as Partial<PluginManifest> & { id: string };
  checkId(manifest.id, basename(resolve(folder)));

  const version = host.version ?? manifest.version;
  if (typeof version !== 'string' || !version.trim()) throw new Error(`The plugin ${manifest.id} has no version: give one in its plugin.json, or in the host for all.`);
  return { ...manifest, version };
}

function checkId(id: string, folderName: string): void {
  if (id !== folderName) throw new Error(`plugin.json has the id ${id}; it must be its folder's name, ${folderName}.`);

  // The server's own rule, which would skip the plugin.
  if (!/^[a-z0-9-]+$/.test(id)) throw new Error(`The id ${id} must be lowercase letters, digits and hyphens.`);
}
