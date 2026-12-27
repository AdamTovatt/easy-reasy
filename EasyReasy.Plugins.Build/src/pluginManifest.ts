import { readFileSync } from 'node:fs';
import { basename, join, resolve } from 'node:path';
import type { PluginBuildHost } from './pluginHost.ts';

/** What the build reads of a `plugin.json`; the rest passes through it. */
export interface PluginManifest {
  id: string;
  serverAssembly?: string;
}

/** The `plugin.json` in `folder`, whose id must be one the plugin can be loaded and released under. */
export function readManifest(host: PluginBuildHost, folder: string): PluginManifest {
  const manifest = JSON.parse(readFileSync(join(folder, 'plugin.json'), 'utf8')) as PluginManifest;
  checkId(host, manifest.id, basename(resolve(folder)));
  return manifest;
}

function checkId(host: PluginBuildHost, id: string, folderName: string): void {
  if (id !== folderName) throw new Error(`plugin.json has the id ${id}; it must be its folder's name, ${folderName}.`);

  // The server's own rule, which would skip the plugin.
  if (!/^[a-z0-9-]+$/.test(id)) throw new Error(`The id ${id} must be lowercase letters, digits and hyphens.`);

  // It is released as <host>-<id>.zip: an updater that picks the one release asset ending in the machine's
  // -<runtime id>.zip would find two when a plugin's ends like a server's, and every installed server would stop updating.
  if (/-(linux|osx|win)(-[a-z0-9]+)*$/.test(`-${id}`)) {
    throw new Error(`The plugin ${id} would be released as ${host.name}-${id}.zip, a name that reads as a server's.`);
  }
}
