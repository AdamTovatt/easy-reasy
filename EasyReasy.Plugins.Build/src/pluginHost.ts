import { realpathSync } from 'node:fs';
import { resolve } from 'node:path';
import type { Config } from 'tailwindcss';
import { normalizePath, type Plugin } from 'vite';
import type { PluginManifest } from './pluginManifest.ts';

/** A module of the app's own that plugins get from it. */
export interface AppModule {
  /** What a plugin imports it as. */
  name: string;
  /** The file it is, from the host's `root`. */
  source: string;
  isCommonJs?: never;
  passesOn?: never;
}

/** A package's module that plugins get from the app rather than bringing their own. */
export interface PackageModule {
  /** What it is imported as, by plugins and the app alike. */
  name: string;
  source?: never;
  /** A CommonJS module, whose names a module that passes everything on has to spell out. */
  isCommonJs?: boolean;
  /** Packages it passes on parts of, which bring a second copy of those when imported themselves. */
  passesOn?: readonly string[];
}

export type SharedModule = AppModule | PackageModule;

/** An app that takes plugins, and what they are built against. */
export interface PluginBuildHost {
  /** Lowercase letters, digits and hyphens. Starts the names of what is the host's in a build. */
  name: string;
  /** The full path of the app's folder, which holds its package.json: where the shared modules are looked for. */
  root: string;
  /**
   * The modules plugins share with the app, so there is one React and one of each context whoever draws. Part of what the
   * `api` in a `plugin.json` promises: raise it when one goes.
   */
  shared: readonly SharedModule[];
  /** The Tailwind config with the scales and colours plugins get, under a class prefix of their own. Its plugins are left out. */
  preset: Partial<Config>;
  /** The app's whole Tailwind config, to tell which classes are its utilities. */
  appStyles: Partial<Config>;
  /** The full paths of stylesheets that define more of the app's utilities, in `@layer utilities` or `components`. */
  appStylesheets?: readonly string[];
  /** The version every built plugin gets, for plugins released with the app. The one in its own `plugin.json` when left out. */
  version?: string;
  /**
   * Checks of the host's own on the plugin with this `plugin.json`: Vite plugins to run in its build. A check refuses the plugin
   * by throwing a `PluginRefusedError`, here when it needs the manifest alone, or in any hook.
   */
  checks?: (manifest: PluginManifest) => readonly Plugin[];
}

/** Types a host as it is written down. */
export function definePluginHost(host: PluginBuildHost): PluginBuildHost {
  return host;
}

/** The names of the modules plugins share with the app. */
export function sharedNames(host: PluginBuildHost): string[] {
  return host.shared.map(({ name }) => name);
}

/** The packages of which a plugin may import only the shared modules. */
export function sharedPackages(host: PluginBuildHost): Set<string> {
  return new Set(host.shared.flatMap(({ name, passesOn = [] }) => [packageOf(name), ...passesOn]));
}

/**
 * The file an app's own module is, as Vite writes paths: with slashes, also on Windows, and without the links the host's `root`
 * may go through, as Vite writes the files that one imports.
 */
export function sourceOf(host: PluginBuildHost, source: string): string {
  return normalizePath(resolve(realpathSync(host.root), source));
}

/** The path of the app's `package.json`. Resolved as if imported from it, a shared package is the app's copy. */
export function appPackageJson(host: PluginBuildHost): string {
  return normalizePath(resolve(host.root, 'package.json'));
}

/** The package the module `name` is of. */
export function packageOf(name: string): string {
  return name.split('/').slice(0, name.startsWith('@') ? 2 : 1).join('/');
}
