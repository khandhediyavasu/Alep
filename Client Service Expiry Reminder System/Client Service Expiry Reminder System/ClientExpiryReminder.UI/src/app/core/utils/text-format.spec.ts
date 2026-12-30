import { describe, expect, it } from 'vitest';
import { TextFormat, toggleFormat } from './text-format';

/** Runs a format on text whose selection is written as [selected]; returns the result the same way. */
function run(marked: string, format: TextFormat): string {
  const start = marked.indexOf('[');
  const end = marked.indexOf(']') - 1;
  const value = marked.replace('[', '').replace(']', '');
  const edit = toggleFormat(value, start, end, format);
  const result = value.slice(0, edit.from) + edit.text + value.slice(edit.to);
  return `${result.slice(0, edit.selectFrom)}[${result.slice(edit.selectFrom, edit.selectTo)}]${result.slice(edit.selectTo)}`;
}

describe('toggleFormat', () => {
  it('turns a format on and off, keeping the text selected', () => {
    expect(run('Dear [client] x', 'bold')).toBe('Dear **[client]** x');
    expect(run('Dear **[client]** x', 'bold')).toBe('Dear [client] x');
    expect(run('Dear [**client**] x', 'bold')).toBe('Dear [client] x');
    expect(run('[a]', 'underline')).toBe('__[a]__');
    expect(run('[a]', 'strike')).toBe('~~[a]~~');
  });

  it('combines formats and takes them off one by one', () => {
    expect(run('**[a]**', 'italic')).toBe('***[a]***');
    expect(run('***[a]***', 'bold')).toBe('*[a]*');
    expect(run('***[a]***', 'italic')).toBe('**[a]**');
    expect(run('***[a]***', 'underline')).toBe('__***[a]***__');
    expect(run('__***[a]***__', 'bold')).toBe('__*[a]*__');
  });

  it('leaves outer spaces out of the marks', () => {
    expect(run('a[ b ]c', 'bold')).toBe('a **[b]** c');
  });

  it('formats the word at the cursor, or a sample word', () => {
    expect(run('Dear cli[]ent', 'bold')).toBe('Dear **[client]**');
    expect(run('Dear **cli[]ent**', 'bold')).toBe('Dear [client]');
    expect(run('Dear []', 'italic')).toBe('Dear *[text]*');
  });

  it('formats each selected line on its own, after its list mark', () => {
    expect(run('[one\n\n- two]', 'bold')).toBe('**[one**\n\n- **two]**');
    expect(run('[**one**\n- **two**]', 'bold')).toBe('[one\n- two]');
  });

  it('makes, changes and removes lists', () => {
    expect(run('x\n[a\nb]\ny', 'bullets')).toBe('x\n[- a\n- b]\ny');
    expect(run('[- a\n- b]', 'numbers')).toBe('[1. a\n2. b]');
    expect(run('[1. a\n2. b]', 'numbers')).toBe('[a\nb]');
    expect(run('a[]b', 'bullets')).toBe('- ab[]');
  });
});
