/**
 * Formatting marks in a greeting's message. The API turns them into HTML (GreetingFormatter.cs), so both
 * sides must agree on them: **bold**, *italic*, __underline__, ~~strikethrough~~ within a line, and lines
 * starting with "- " or "1. " for lists.
 */
export type InlineFormat = 'bold' | 'italic' | 'underline' | 'strike';
export type ListFormat = 'bullets' | 'numbers';
export type TextFormat = InlineFormat | ListFormat;

/** Replace `from`..`to` by `text`, then select `selectFrom`..`selectTo`. */
export interface TextEdit {
  from: number;
  to: number;
  text: string;
  selectFrom: number;
  selectTo: number;
}

/** Outermost first; the closing marks go in the opposite order. */
const INLINE_MARKS: readonly { format: InlineFormat; mark: string }[] = [
  { format: 'underline', mark: '__' },
  { format: 'strike', mark: '~~' },
  { format: 'bold', mark: '**' },
  { format: 'italic', mark: '*' },
];

const LIST_MARK = /^(?:-|\d{1,2}\.)[ \t]+/;
const SAMPLE = 'text';

/** The edit that turns a format on for the selected text, or off when all of it already has it. */
export function toggleFormat(value: string, start: number, end: number, format: TextFormat): TextEdit {
  return format === 'bullets' || format === 'numbers'
    ? toggleList(value, start, end, format)
    : toggleInline(value, start, end, format);
}

interface Piece {
  from: number;
  to: number;
  core: string;
  formats: Set<InlineFormat>;
}

function toggleInline(value: string, start: number, end: number, format: InlineFormat): TextEdit {
  if (start === end) {
    // Only a cursor: format the word it is in, or a sample word to type over.
    while (start > 0 && /[\p{L}\p{N}]/u.test(value[start - 1])) start--;
    while (end < value.length && /[\p{L}\p{N}]/u.test(value[end])) end++;
    if (start === end) {
      const { open, close } = marksOf(new Set([format]));
      return {
        from: start,
        to: end,
        text: open + SAMPLE + close,
        selectFrom: start + open.length,
        selectTo: start + open.length + SAMPLE.length,
      };
    }
  }

  // Marks work within one line, so each selected line gets its own.
  const pieces: Piece[] = [];
  let lineStart = 0;
  for (const line of value.split('\n')) {
    const textStart = lineStart + (LIST_MARK.exec(line)?.[0].length ?? 0);
    const from = Math.max(start, textStart);
    const to = Math.min(end, lineStart + line.length);
    if (from < to && value.slice(from, to).trim()) pieces.push(readPiece(value, from, to, textStart, lineStart + line.length));
    lineStart += line.length + 1;
  }
  if (!pieces.length) return { from: start, to: start, text: '', selectFrom: start, selectTo: end };

  const turnOff = pieces.every((p) => p.formats.has(format));
  const from = pieces[0].from;
  const to = pieces[pieces.length - 1].to;
  let text = '';
  let position = from;
  let selectFrom = from;
  let selectTo = to;
  pieces.forEach((piece, i) => {
    text += value.slice(position, piece.from);
    const formats = new Set(piece.formats);
    if (turnOff) formats.delete(format);
    else formats.add(format);
    const { open, close } = marksOf(formats);
    if (i === 0) selectFrom = from + text.length + open.length;
    text += open + piece.core;
    selectTo = from + text.length;
    text += close;
    position = piece.to;
  });
  return { from, to, text, selectFrom, selectTo };
}

/** The selected part of a line without its outer spaces, and the marks directly around it (selected or not). */
function readPiece(value: string, from: number, to: number, min: number, max: number): Piece {
  while (/\s/.test(value[from])) from++;
  while (/\s/.test(value[to - 1])) to--;

  let coreFrom = from;
  let coreTo = to;
  while (coreFrom < coreTo && isMark(value[coreFrom])) coreFrom++;
  while (coreTo > coreFrom && isMark(value[coreTo - 1])) coreTo--;
  let outerFrom = from;
  let outerTo = to;
  while (outerFrom > min && isMark(value[outerFrom - 1])) outerFrom--;
  while (outerTo < max && isMark(value[outerTo])) outerTo++;

  const open = formatsIn(value.slice(outerFrom, coreFrom));
  const close = formatsIn([...value.slice(coreTo, outerTo)].reverse().join(''));
  const paired = open && close && open.size === close.size && [...open].every((f) => close.has(f));
  return paired && coreFrom < coreTo
    ? { from: outerFrom, to: outerTo, core: value.slice(coreFrom, coreTo), formats: open }
    : { from, to, core: value.slice(from, to), formats: new Set() }; // the marks belong to more or less than the selection
}

function isMark(char: string): boolean {
  return char === '*' || char === '_' || char === '~';
}

/** The formats a run of marks such as "__***" stands for; null when it is not made of whole marks. */
function formatsIn(marks: string): Set<InlineFormat> | null {
  const formats = new Set<InlineFormat>();
  for (const run of marks.match(/\*+|_+|~+/g) ?? []) {
    if (run[0] === '*' && run.length <= 3) {
      if (run.length >= 2) formats.add('bold');
      if (run.length !== 2) formats.add('italic');
    } else if (run === '__') formats.add('underline');
    else if (run === '~~') formats.add('strike');
    else return null;
  }
  return formats;
}

function marksOf(formats: ReadonlySet<InlineFormat>): { open: string; close: string } {
  const marks = INLINE_MARKS.filter((m) => formats.has(m.format)).map((m) => m.mark);
  return { open: marks.join(''), close: marks.reverse().join('') };
}

function toggleList(value: string, start: number, end: number, format: ListFormat): TextEdit {
  const from = value.lastIndexOf('\n', start - 1) + 1;
  const nextBreak = value.indexOf('\n', end > start && value[end - 1] === '\n' ? end - 1 : end);
  const to = nextBreak < 0 ? value.length : nextBreak;

  const lines = value.slice(from, to).split('\n');
  const wanted = format === 'bullets' ? /^-[ \t]+/ : /^\d{1,2}\.[ \t]+/;
  const filled = lines.filter((line) => line.trim());
  const turnOff = filled.length > 0 && filled.every((line) => wanted.test(line));

  let number = 0;
  const text = lines
    .map((line) => {
      if (!line.trim() && lines.length > 1) return line;
      const content = line.replace(LIST_MARK, '');
      if (turnOff) return content;
      return (format === 'bullets' ? '- ' : `${++number}. `) + (content.trim() ? content : SAMPLE);
    })
    .join('\n');
  // One line: leave the cursor at its end, ready to type on. Several: keep them selected for another button.
  return { from, to, text, selectFrom: lines.length > 1 ? from : from + text.length, selectTo: from + text.length };
}
