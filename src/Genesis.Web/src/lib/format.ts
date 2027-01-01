// What the formatting buttons do to the text. Nothing here touches the page.
import { sizes, type Size } from './marks'

/** Replace `from` to `to` with `text`, then select `start` to `end`. */
export interface Edit { from: number; to: number; text: string; start: number; end: number }
export type Style = 'bold' | 'italic' | 'underline' | 'strike'

interface Layers { bold: boolean; italic: boolean; underline: boolean; strike: boolean; size?: Size }
/** Some words, the markings right around them, and where it all starts and ends. */
interface Piece { from: number; to: number; words: string; on: Layers }

const pairs = {
  bold: /\*\*(?=\S)(.+?)(?<=\S)\*\*(?!\*(?!\*))/g,
  italic: /(?<!\*)\*(?=[^\s*])(.+?)(?<=[^\s*])\*(?!\*)/g,
  underline: /\+\+(?=\S)(.+?)(?<=\S)\+\+/g,
  strike: /~~(?=\S)(.+?)(?<=\S)~~/g,
  size: /==(?:S|L|XL): (.+?)==/g,
}
/** A marking inside one of these would break it, so it goes around the whole thing. */
const whole = /!?\[\[.*?\]\]|!?\[[^\]\n]*\]\([^)\n]*\)|\{(?:todo|check)\b[^{}\n]*\}/g
/** What a line can start with that isn't its words: a heading, a bullet, a number. */
const lead = /^\s*(?:#{1,6} +|[-*+] +|\d+\. +)?/
const fence = /^\s*:::/

const lineStart = (v: string, at: number) => v.lastIndexOf('\n', at - 1) + 1
const lineEnd = (v: string, at: number) => { const n = v.indexOf('\n', at); return n < 0 ? v.length : n }
const matches = (v: string, a: number, b: number, what: RegExp) => [...v.slice(a, b).matchAll(what)].map((m) => ({ from: a + m.index, to: a + m.index + m[0].length, m }))

/** Takes the markings off the outside of some words, one at a time, and says which there were. */
function peel(v: string, from: number, to: number, min: number, max: number): Piece {
  const on: Layers = { bold: false, italic: false, underline: false, strike: false }
  let [a, b] = [from, to]
  const stars = (n: number) => { if (n >= 2) on.bold = true; if (n % 2) on.italic = true }
  const run = (s: string, end: boolean) => (end ? /\**$/ : /^\*+/).exec(s)?.[0].length ?? 0
  // Inwards, for when the markings were selected too.
  for (let more = true; more;) {
    more = false
    const s = v.slice(a, b)
    const n = Math.min(run(s, false), run(s, true), 3)
    const size = /^==(S|L|XL): (?=.)/.exec(s)
    // "**a** and **b**" starts and ends with markings, but not the same ones.
    const one = (mark: string) => s.startsWith(mark) && s.endsWith(mark) && s.length > mark.length * 2 && !s.slice(mark.length, -mark.length).includes(mark)
    if (n && s.length > n * 2 && one('*'.repeat(n))) { stars(n); a += n; b -= n; more = true }
    else if (one('++')) { on.underline = true; a += 2; b -= 2; more = true }
    else if (one('~~')) { on.strike = true; a += 2; b -= 2; more = true }
    else if (size && s.indexOf('==', 2) === s.length - 2) { on.size = size[1] as Size; a += size[0].length; b -= 2; more = true }
  }
  const words = v.slice(a, b)
  // Outwards, for when only the words were.
  ;[a, b] = [from, to]
  for (let more = true; more;) {
    more = false
    const before = v.slice(min, a), after = v.slice(b, max)
    const n = Math.min(run(before, true), run(after, false), 3)
    const size = /==(S|L|XL): $/.exec(before)
    if (n) { stars(n); a -= n; b += n; more = true }
    else if (before.endsWith('++') && after.startsWith('++')) { on.underline = true; a -= 2; b += 2; more = true }
    else if (before.endsWith('~~') && after.startsWith('~~')) { on.strike = true; a -= 2; b += 2; more = true }
    else if (size && after.startsWith('==')) { on.size = size[1] as Size; a -= size[0].length; b += 2; more = true }
  }
  return { from: a, to: b, words, on }
}

const dress = (words: string, on: Layers) => {
  const s = '*'.repeat((on.bold ? 2 : 0) + (on.italic ? 1 : 0))
  let t = s + words + s
  if (on.strike) t = `~~${t}~~`
  if (on.underline) t = `++${t}++`
  return on.size ? `==${on.size}: ${t}==` : t
}

/** The words to mark: each line of the selection on its own, since a marking can't go past the end of a paragraph. */
function pieces(v: string, s: number, e: number): Piece[] {
  const found: Piece[] = []
  for (let at = lineStart(v, s); at <= e; at = lineEnd(v, at) + 1) {
    const end = lineEnd(v, at)
    const line = v.slice(at, end)
    if (fence.test(line)) continue
    const min = at + lead.exec(line)![0].length
    let [a, b] = [Math.max(s, min), Math.min(e, end)]
    for (const l of matches(v, min, end, whole)) if (l.from < b && l.to > a && (l.from < a || l.to > b)) [a, b] = [Math.min(a, l.from), Math.max(b, l.to)]
    while (a < b && /\s/.test(v[a])) a++
    while (b > a && /\s/.test(v[b - 1])) b--
    if (a < b) found.push(peel(v, a, b, min, end))
    if (end >= v.length) break
  }
  return found
}

/** With nothing selected, the word the cursor is in. */
function wordAt(v: string, at: number): [number, number] {
  const letter = /[\p{L}\p{N}'’-]/u
  let [s, e] = [at, at]
  while (s > 0 && letter.test(v[s - 1])) s--
  while (e < v.length && letter.test(v[e])) e++
  if (lead.exec(v.slice(lineStart(v, at), lineEnd(v, at)))![0].trim() && s < lineStart(v, at) + lead.exec(v.slice(lineStart(v, at), lineEnd(v, at)))![0].length) return [at, at]
  return [s, e]
}

function change(v: string, s: number, e: number, kind: keyof typeof pairs, set: (on: Layers, all: boolean) => void, has: (on: Layers) => boolean, off: boolean): Edit | undefined {
  if (s === e) {
    [s, e] = wordAt(v, s)
    if (s === e) {
      if (off) return
      const on: Layers = { bold: false, italic: false, underline: false, strike: false }
      set(on, false)
      const text = dress('\0', on)
      const at = s + text.indexOf('\0')
      return { from: s, to: s, text: text.replace('\0', ''), start: at, end: at }
    }
  }
  let list = pieces(v, s, e)
  if (!list.length) return
  // In the middle of something longer that already has it: that's what changes.
  list = list.map((p) => {
    if (has(p.on)) return p
    const [a, b] = [lineStart(v, p.from), lineEnd(v, p.to)]
    const around = matches(v, a, b, pairs[kind]).find((l) => l.from < p.from && l.to > p.to)
    return around ? peel(v, around.from, around.to, a, b) : p
  }).filter((p, i, all) => !i || p.from >= all[i - 1].to)
  const all = list.every((p) => has(p.on))
  let text = ''
  let at = list[0].from
  let first = 0, last = 0
  for (const p of list) {
    text += v.slice(at, p.from)
    set(p.on, all)
    // The same marking further in would end this one early.
    const words = p.words.replace(pairs[kind], '$1')
    const done = dress(words, p.on)
    const into = text.length + done.indexOf(words)
    if (p === list[0]) first = into
    last = into + words.length
    text += done
    at = p.to
  }
  const from = list[0].from
  return { from, to: at, text, start: from + first, end: from + last }
}

/** Turns a style on, or off if all of it already has it. */
export const style = (v: string, s: number, e: number, kind: Style) => change(v, s, e, kind, (on, all) => { on[kind] = !all }, (on) => on[kind], false)

/** Undefined is the usual size. */
export const resize = (v: string, s: number, e: number, size?: Size) => change(v, s, e, 'size', (on) => { on.size = size }, (on) => !!on.size, !size)

/** Makes each line a bullet, a number or a heading, or ordinary text again if they all are already. */
export function lines(v: string, s: number, e: number, kind: 'bullets' | 'numbers' | 'heading'): Edit {
  const from = lineStart(v, s)
  const to = lineEnd(v, e > s && v[e - 1] === '\n' ? e - 1 : e)
  const is = { bullets: /^\s*[-*+] +/, numbers: /^\s*\d+\. +/, heading: /^\s*#{2,6} +/ }[kind]
  const all = v.slice(from, to).split('\n')
  const counts = (l: string) => (all.length === 1 || l.trim() !== '') && !fence.test(l)
  const off = all.every((l) => !counts(l) || is.test(l))
  let n = 0
  const text = all.map((l) => {
    if (!counts(l)) return l
    const words = l.replace(lead, '')
    const indent = kind === 'heading' ? '' : /^\s*/.exec(l)![0]
    return indent + (off ? '' : kind === 'bullets' ? '- ' : kind === 'numbers' ? `${++n}. ` : '## ') + words
  }).join('\n')
  // A list or heading needs an empty line on both sides, or the text next to it joins in.
  const same = (l: string) => !l.trim() || fence.test(l) || kind !== 'heading' && is.test(l)
  const before = from ? v.slice(lineStart(v, from - 1), from - 1) : ''
  const after = to < v.length ? v.slice(to + 1, lineEnd(v, to + 1)) : ''
  const top = off || same(before) ? '' : '\n'
  const bottom = off || same(after) ? '' : '\n'
  const start = from + top.length
  return all.length === 1
    ? { from, to, text: top + text + bottom, start: start + text.length, end: start + text.length }
    : { from, to, text: top + text + bottom, start, end: start + text.length }
}

export interface WebLink { from: number; to: number; words: string; address: string }

/** The web link the cursor is in, or the start of a new one from what's selected. */
export function linkAt(v: string, s: number, e: number): WebLink {
  const [a, b] = [lineStart(v, s), lineEnd(v, e)]
  const here = matches(v, a, b, /(?<!!)\[([^\]\n]*)\]\(([^)\s]*)\)/g).find((l) => l.from <= s && l.to >= e)
  if (here) return { from: here.from, to: here.to, words: here.m[1], address: here.m[2] }
  while (s < e && /\s/.test(v[s])) s++
  while (e > s && /\s/.test(v[e - 1])) e--
  const text = v.slice(s, e)
  return { from: s, to: e, ...(/^(https?:\/\/|www\.)\S+$/i.test(text) ? { words: '', address: text } : { words: text.replace(/\s*\n\s*/g, ' '), address: '' }) }
}

/** A full address, or undefined if it isn't one. */
export function address(typed: string): string | undefined {
  let to = typed.trim()
  if (!/^[a-z][a-z0-9+.-]*:/i.test(to) || /^[^/]*:\d+(\/|$)/.test(to)) to = /^[^\s/@]+@[^\s/@]+$/.test(to) ? `mailto:${to}` : `https://${to}`
  let url: URL
  try { url = new URL(to) } catch { return }
  const fine = url.protocol === 'mailto:' ? url.pathname.includes('@') : /^https?:$/.test(url.protocol) && (url.hostname.includes('.') || url.hostname === 'localhost')
  // Brackets and spaces would end the link early. So would the marking for a size.
  return fine ? url.href.replace(/[()\s]/g, (c) => ({ '(': '%28', ')': '%29' })[c] ?? '%20').replace(/==/g, '=%3D') : undefined
}

export function webLink(at: WebLink, words: string, to: string): Edit {
  const shown = words.trim().replace(/[[\]]/g, '') || to.replace(/^https?:\/\/(www\.)?|^mailto:/, '').replace(/\/$/, '')
  const text = `[${shown}](${to})`
  return { from: at.from, to: at.to, text, start: at.from + text.length, end: at.from + text.length }
}

export { sizes }
