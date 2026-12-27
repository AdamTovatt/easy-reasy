import { resolve } from 'node:path';
import type { Config } from 'tailwindcss';
import plugin from 'tailwindcss/plugin.js';
import { definePluginHost, type PluginBuildHost } from '../src/index.ts';

const preset: Partial<Config> = {
  darkMode: 'class',
  theme: {
    extend: {
      colors: { fg: 'var(--fg)' },
      borderRadius: { lg: '12px' },
    },
  },
  plugins: [plugin(({ addBase }) => addBase({ ':root': { '--fg': 'black' } }))],
};

/** An app whose folder is this package's, but for what `changes` says. */
export function sampleHost(changes: Partial<PluginBuildHost> = {}): PluginBuildHost {
  return definePluginHost({
    name: 'sample',
    root: resolve('.'),
    shared: [
      { name: 'react', isCommonJs: true },
      { name: 'react/jsx-runtime', isCommonJs: true },
      { name: 'react-dom', isCommonJs: true },
      { name: '@tanstack/react-query' },
      { name: 'react-router-dom', passesOn: ['react-router'] },
      { name: '@sample/plugin', source: 'src/plugin/index.ts' },
    ],
    preset,
    appStyles: { presets: [preset], theme: { extend: { backgroundImage: { 'brand-gradient': 'var(--brand)' } } } },
    appStylesheets: [resolve('test/recipes.css')],
    version: '2.3.4',
    ...changes,
  });
}
