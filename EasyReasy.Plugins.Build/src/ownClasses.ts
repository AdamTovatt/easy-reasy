import { readFileSync } from 'node:fs';
import postcss from 'postcss';
import tailwindcss from 'tailwindcss';
import type { Plugin, Rollup } from 'vite';
import { classesInCss } from './classesInCss.ts';
import { classesInSource } from './classesInSource.ts';
import type { PluginBuildHost } from './pluginHost.ts';

/** Fails the build of a plugin on a utility without its class prefix, in its source or in its stylesheet. */
export function ownClassesOnly(host: PluginBuildHost): Plugin {
  const inSource = new Map<string, string>();

  return {
    name: `${host.name}:own-classes-only`,
    enforce: 'pre',
    transform(code, id) {
      const file = id.split('?')[0];
      if (/\.tsx?$/.test(file) && !file.includes('/node_modules/')) {
        for (const each of classesInSource(file, code)) inSource.set(each, file);
      }
      return undefined;
    },
    generateBundle: {
      // After Vite has written the stylesheet.
      order: 'post',
      async handler(_, bundle) {
        const stylesheets = Object.values(bundle).filter((output): output is Rollup.OutputAsset => output.type === 'asset' && output.fileName.endsWith('.css'));
        const inCss = stylesheets.flatMap((output) => classesInCss(String(output.source)));
        const refused = await unprefixedUtilities(host, [...inSource.keys(), ...inCss]);
        if (refused.length > 0) {
          this.error(`Utilities without the plugin's class prefix: ${refused.map((each) => `${each} (${inSource.get(each) ?? 'its stylesheet'})`).join(', ')}.`);
        }
      },
    },
  };
}

/**
 * Those of `classes` that are utilities of the app's, which have no prefix. The app's stylesheet has many
 * of them, so a plugin using one is styled by it or not as the app happens to, and a plugin shipping one
 * changes the app: a plugin's utility loaded after the app's `hidden` un-hides what the app hid.
 */
export async function unprefixedUtilities(host: PluginBuildHost, classes: Iterable<string>): Promise<string[]> {
  const candidates = [...new Set(classes)];
  // `block` keeps Tailwind from warning that it found nothing, which is how it should be.
  const content = [{ raw: ['block', ...candidates].join(' '), extension: 'html' }];
  const stylesheets = (host.appStylesheets ?? []).map((path) => readFileSync(path, 'utf8'));
  const directives = ['@tailwind base; @tailwind components; @tailwind utilities;', ...stylesheets].join('\n');
  const { root } = await postcss([tailwindcss({ ...host.appStyles, content })]).process(directives, { from: undefined });

  const generated = new Set(classesInCss(root.toString()));
  return candidates.filter((candidate) => generated.has(candidate));
}
