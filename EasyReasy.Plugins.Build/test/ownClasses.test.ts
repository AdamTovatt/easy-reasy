import { describe, expect, it } from 'vitest';
import { classesInCss } from '../src/classesInCss.ts';
import { unprefixedUtilities } from '../src/ownClasses.ts';
import { sampleHost } from './sampleHost.ts';

describe('a plugin\'s classes that are the app\'s', () => {
  it('are the app\'s utilities, whatever they hold', async () => {
    const utilities = ['flex', 'hover:hidden', 'md:w-[10px]', '2xl:flex', 'grid-cols-[1fr,2fr]', 'text-fg', 'container'];
    const appOnly = ['text-body-md', 'bg-brand-gradient'];
    const own = ['markdown-flex', '2xl:markdown-flex', 'textLayer', 'flexible'];

    expect(await unprefixedUtilities(sampleHost(), [...own, ...utilities, ...appOnly])).toEqual([...utilities, ...appOnly]);
  });

  it('are found in a stylesheet\'s selectors, unescaped', () => {
    const css = '.a:hover > .md\\:b, .w-\\[10px\\] { color: red } @media print { .c.\\32xl\\:d, .e-\\[1fr\\2c 2fr\\] .f {} }';

    expect(classesInCss(css)).toEqual(['a', 'md:b', 'w-[10px]', 'c', '2xl:d', 'e-[1fr,2fr]', 'f']);
  });
});
