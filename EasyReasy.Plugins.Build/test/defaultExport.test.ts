import { describe, expect, it } from 'vitest';
import { hasDefaultExport } from '../src/defaultExport.ts';

describe('hasDefaultExport', () => {
  it.each([
    'export default 1;',
    'export default function a() {}',
    'export default class {}',
    'const a = 1; export { a as default };',
    'export { default } from "b";',
    'export * as default from "b";',
  ])('is true of %s', (source) => expect(hasDefaultExport('a.ts', source)).toBe(true));

  it.each([
    'export const a = 1;',
    'export * from "b";',
    'export { default as a } from "b";',
    'export * as a from "b";',
    'function a() {}',
  ])('is false of %s', (source) => expect(hasDefaultExport('a.ts', source)).toBe(false));
});
