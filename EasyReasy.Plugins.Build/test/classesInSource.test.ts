import { describe, expect, it } from 'vitest';
import { classesInSource } from '../src/classesInSource.ts';

describe('the classes a source file names', () => {
  it('are found in class attributes and calls to cn, and nowhere else in the source', () => {
    const source = `
      const table = 'table';
      export const A = () => <Card className="one two" title="hidden" iconClassName={on ? 'three' : \`four \${five} six\`}>
        <p className={cn('seven', { eight: on }, ['nine'])} />{cn('ten')}
      </Card>;`;

    expect(classesInSource('a.tsx', source).sort()).toEqual(['eight', 'four', 'nine', 'one', 'seven', 'six', 'ten', 'three', 'two']);
  });

  it('are what an expression can come to, not what it compares or looks up by', () => {
    const source = `
      export const A = () => <>
        <p className={status === 'hidden' ? styles['table'] : t('fixed')} />
        <p className={['sticky'].includes(kind) ? 'one' : (kind as 'flex')} />
        <p className={given || 'two' + suffix} />
        <p className={{ grid: 'three', inline: 'four' }[variant]} />
        <p className={['five', t(cn('six'))].join(' ')} />
        <p className={cn({ seven: 'static' === status, eight: status === 'block' }, isOpen && 'eleven')} />
        <p className={({ isActive }) => (isActive ? 'nine' : 'ten')} />
      </>;`;

    expect(classesInSource('a.tsx', source).sort()).toEqual(['eight', 'eleven', 'five', 'four', 'nine', 'one', 'seven', 'six', 'ten', 'three', 'two']);
  });

  it('are found in a call to cn that a condition makes', () => {
    const source = 'export const A = () => <p className={is(cn(\'one\')) ? \'two\' : \'three\'} />;';

    expect(classesInSource('a.tsx', source).sort()).toEqual(['one', 'three', 'two']);
  });

  it('are the keys of an object, given a value or not', () => {
    expect(classesInSource('a.ts', 'cn(\'one\', { two, three: on });')).toEqual(['one', 'two', 'three']);
  });

  it.each(['const get = <T>(x: T) => x;', 'const x = <string>y;'])('are found after %s, which only a .ts file may hold', (before) => {
    expect(classesInSource('a.ts', `${before} cn('flex');`)).toEqual(['flex']);
  });
});
