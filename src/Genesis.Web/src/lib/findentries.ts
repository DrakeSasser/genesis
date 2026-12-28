// Finds the entries in a book: each heading, and the part of the page that belongs to it.
// A PDF only says where each scrap of text goes, so this is worked out from sizes, capitals and positions. It is a good guess, not a certainty.

export type RefKind = 'item' | 'monster' | 'spell' | 'table' | 'section'
/** Part of a page, from 0 to 1 across and down. */
export interface Area { page: number; x: number; y: number; w: number; h: number }
export interface FoundEntry { name: string; kind: RefKind; page: number; areas: Area[]; text: string }
/** A scrap of text: its left end and baseline, in points from the page's top left. */
export interface Scrap { text: string; x: number; y: number; width: number; size: number; end: boolean }
export interface PageText { width: number; height: number; scraps: Scrap[] }

interface Line { text: string; page: number; x: number; right: number; y: number; size: number; column: number; order: number }
interface Heading { line: Line; last: Line; name: string; size: number; kind: RefKind; inside: boolean; /** Found without a name above it. */ bare?: boolean }

const letters = (s: string) => s.replace(/[^\p{L}]/gu, '')
const mostlyCapitals = (s: string) => { const l = letters(s); return l.length > 3 && l.replace(/\p{Lu}/gu, '').length / l.length < 0.25 }

/** Parts of a stat block. They belong to the creature above them. */
const BLOCK_PARTS = /^(bonus |legendary |mythic |lair |epic )?(actions|reactions|traits)$|^(regional effects|variant:.*|the lair)$/i
const MONSTER = /^(tiny|small|medium|large|huge|gargantuan)\b[^.]{0,60},/i
const ITEM = /^(wondrous item|weapon|armor|armour|ring|rod|staff|wand|potion|scroll|adventuring gear|tattoo)\b.{0,60}(common|rare|legendary|artifact|unique|varies)/i
const SPELL = /^(level \d [a-z]+ \(|\d(st|nd|rd|th)[- ]level|(abjuration|conjuration|divination|enchantment|evocation|illusion|necromancy|transmutation) cantrip)\b/i
const DICE = /^d(4|6|8|10|12|20|100|lO|l2|2O|lOO)\b/

function linesOf(p: PageText, page: number): Line[] {
  const lines: Line[] = []
  let now: Line | undefined
  for (const s of p.scraps) {
    if (!s.text.trim()) { if (now && s.text && !s.end) now.text += ' '; if (s.end) now = undefined; continue }
    const apart = now && (Math.abs(s.y - now.y) > Math.max(s.size, now.size) * 0.45 || s.x < now.right - s.size * 2 || s.x > now.right + Math.max(18, s.size * 2.4))
    if (!now || apart) lines.push((now = { text: '', page, x: s.x, right: s.x, y: s.y, size: 0, column: 0, order: 0 }))
    else if (s.x > now.right + s.size * 0.18 && !/\s$/.test(now.text) && !/^\s/.test(s.text)) now.text += ' '
    now.text += s.text
    now.right = Math.max(now.right, s.x + s.width)
    now.size = Math.max(now.size, s.size)
    if (s.end) now = undefined
  }
  for (const l of lines) l.text = l.text.replace(/\s+/g, ' ').trim()
  return lines.filter((l) => l.text)
}

/** Where the gap between two columns is, or undefined for a page with one. */
function gutter(lines: Line[], width: number) {
  const body = lines.filter((l) => l.right - l.x > width * 0.12)
  if (body.length < 8) return
  let best = { at: 0, crossed: Infinity }
  for (let k = 0.4; k <= 0.6; k += 0.01) {
    const at = width * k
    const crossed = body.filter((l) => l.x < at - 1 && l.right > at + 1).length + Math.abs(k - 0.5) * 2
    if (crossed < best.crossed) best = { at, crossed }
  }
  const sides = [body.filter((l) => l.right <= best.at + 1).length, body.filter((l) => l.x >= best.at - 1).length]
  return best.crossed <= body.length * 0.15 && Math.min(...sides) >= 3 ? best.at : undefined
}

const SMALL = new Set(['a', 'an', 'and', 'as', 'at', 'by', 'for', 'from', 'in', 'of', 'on', 'or', 'the', 'to', 'with'])
/** "SIREN SONG LYRE" to "Siren Song Lyre". Names that already have lower case are left alone. */
export function tidyName(s: string) {
  s = s.replace(/\s+/g, ' ').replace(/[\s.:·•_|]+$/, '').replace(/^[\s.:·•_|]+/, '').replace(/\s*([-–])\s*(?=\p{L})/gu, (m, d) => (/\s/.test(m) && d === '–' ? ' – ' : d))
  if (!mostlyCapitals(s)) return s
  return s.toLowerCase().split(' ').map((w, i) => (i && SMALL.has(w) ? w : w.replace(/(^|[-(“"/])(\p{L})/gu, (_, a, b) => a + b.toUpperCase()))).join(' ')
}
/** Scans read some digits as letters: "ld8" for 1d8, "+l" for +1. */
export const fixDigits = (s: string) =>
  s.replace(/(?<![A-Za-z])([lI\d]*)d([lIO\d]+)(?![A-Za-z])/g, (m, a, b) => (/[lI\d]/.test(b) ? `${a.replace(/[lI]/g, '1')}d${b.replace(/[lI]/g, '1').replace(/O/g, '0')}` : m)).replace(/([+−-])l\b/g, '$11').replace(/\bl(\d)/g, '1$1')

/** Scans read apostrophes and capital O as digits: "Heliod1s", "0reskos". */
const fixMarks = (s: string) => s.replace(/(?<=\p{L})1(?=s\b)/giu, "'").replace(/\s+'s\b/gi, "'s").replace(/(?<![\d.,])0(?=\p{L})/gu, 'O')

/**
 * Scans leave stray spaces inside wide-set capitals: "FLEE C E MA N E LION". The book's own sentences spell the same words properly,
 * so each space is kept or dropped by which reading uses words the book knows.
 */
function mender(lines: Line[]) {
  const words = new Map<string, number>()
  for (const l of lines) if (!mostlyCapitals(l.text)) for (const w of fixMarks(l.text).toLowerCase().match(/[\p{L}']+/gu) ?? []) words.set(w, (words.get(w) ?? 0) + 1)
  // Some sentences are run together as well ("ofthe"), and those would undo the repair.
  for (const [w, n] of words) for (const small of ['of', 'the', 'to', 'in', 'and', 'for']) if (w.startsWith(small) && (words.get(w.slice(small.length)) ?? 0) > n) { words.delete(w); break }
  const known = (w: string) => { const k = w.toLowerCase().replace(/^[^\p{L}]+|[^\p{L}]+$/gu, '').replace(/'s$/, ''); return k.length === 1 ? (/[aio]/.test(k) ? 1 : 0) : (words.get(k) ?? 0) + (k.endsWith('s') ? (words.get(k.slice(0, -1)) ?? 0) : 0) }
  const parts = (w: string) => w.split(/[-–/]/).filter(Boolean)
  return (name: string) => {
    const bits = name.split(' ')
    if (bits.length < 2 || bits.length > 24) return fixMarks(name)
    const best: { cost: number; from: number; word: string }[] = [{ cost: 0, from: 0, word: '' }]
    for (let to = 1; to <= bits.length; to++) {
      best[to] = { cost: Infinity, from: 0, word: '' }
      for (let from = Math.max(0, to - 9); from < to; from++) {
        const word = fixMarks(bits.slice(from, to).join(''))
        const real = parts(word).length > 0 && parts(word).every((w) => known(w) > 0 || !/\p{L}/u.test(w))
        const joined = to - from > 1
        // Two real words side by side are more likely two words than one.
        const fine = joined && bits.slice(from, to).every((w) => letters(w).length > 2 && known(w) > 1)
        const swallowed = bits.slice(from, to).filter((w) => letters(w).length > 1 && known(w) > 1).length
        const cost = best[from].cost + (real ? 1 + 1 / (1 + Math.min(...parts(word).map(known))) : 3 + (letters(word).length < 3 ? 1 : 0)) + (fine ? 1.5 : 0) + (joined && !real ? 0.4 + swallowed * 1.3 + (letters(word).length > 13 ? 2 : 0) : 0)
        if (cost < best[to].cost) best[to] = { cost, from, word }
      }
    }
    const out: string[] = []
    for (let at = bits.length; at > 0; at = best[at].from) out.unshift(best[at].word)
    return out.join(' ')
  }
}

/** Lines joined into paragraphs, with words split across lines put back together. */
function prose(lines: Line[]) {
  let out = ''
  let last: Line | undefined
  for (const l of lines) {
    if (last) {
      const newPart = l.column !== last.column || l.page !== last.page
      const indented = !newPart && l.x > last.x + l.size * 0.6
      const gap = !newPart && l.y - last.y > Math.max(l.size, last.size) * 1.75
      if (/\p{L}[-\u00ad]$/u.test(out) && /^\p{Ll}/u.test(l.text)) out = out.slice(0, -1)
      else out += gap || (indented && /[.!?:”"]$/.test(out)) || Math.abs(l.size - last.size) > last.size * 0.18 ? '\n\n' : ' '
    }
    out += l.text
    last = l
  }
  return fixMarks(fixDigits(out))
}

/** How far the page numbers printed in the book are from the file's own count. Usually the cover, or a few pages at the front. */
export function pageOffset(pages: PageText[]) {
  const votes = new Map<number, number>()
  pages.forEach((p, n) => {
    for (const l of linesOf(p, n)) {
      const m = (l.y > p.height * 0.92 || l.y < p.height * 0.06) && /^(?:\D*\s)?(\d{1,3})(?:\s\D*)?$/.exec(l.text)
      if (m) { const off = n + 1 - Number(m[1]); votes.set(off, (votes.get(off) ?? 0) + 1) }
    }
  })
  const [off, n] = [...votes].sort((a, b) => b[1] - a[1])[0] ?? [0, 0]
  return n >= Math.max(3, pages.length * 0.1) ? off : 0
}

export function findEntries(pages: PageText[], bookmarks: { name: string; page: number }[] = []): FoundEntry[] {
  const all = pages.map((p, i) => linesOf(p, i))
  const weight = new Map<number, number>()
  for (const l of all.flat()) { const s = Math.round(l.size * 2) / 2; weight.set(s, (weight.get(s) ?? 0) + l.text.length) }
  const body = [...weight].sort((a, b) => b[1] - a[1])[0]?.[0] ?? 10

  // Page numbers and the chapter name along the edge repeat from page to page.
  const plain = (s: string) => s.toLowerCase().replace(/[\d\W]+/g, '')
  const edge = (l: Line) => { const h = pages[l.page].height; return l.y > h * 0.935 || l.y < h * 0.045 }
  const seen = new Map<string, Set<number>>()
  for (const l of all.flat()) if (edge(l)) { const k = plain(l.text); seen.set(k, (seen.get(k) ?? new Set()).add(l.page)) }
  const running = (l: Line) => edge(l) && (/^\W*\d{1,3}\W*$/.test(l.text) || (seen.get(plain(l.text))?.size ?? 0) > 2 || plain(l.text).length < 3)

  const lines: Line[] = []
  const splits = all.map((page, n) => {
    const kept = page.filter((l) => !running(l))
    const at = gutter(kept, pages[n].width)
    for (const l of kept) l.column = at !== undefined && (l.x + l.right) / 2 > at ? 1 : 0
    kept.sort((a, b) => a.column - b.column || (Math.abs(a.y - b.y) < 2 ? a.x - b.x : a.y - b.y))
    for (const l of kept) { l.order = lines.length; lines.push(l) }
    return at
  })

  const alone = (l: Line) => { // nothing else beside it in its column, as there would be in a table
    for (const d of [-2, -1, 1, 2]) { const o = lines[l.order + d]; if (o && o.page === l.page && o.column === l.column && Math.abs(o.y - l.y) < l.size * 0.5) return false }
    return true
  }
  const could = (l: Line) => {
    const words = l.text.split(' ').length
    if (letters(l.text).length < 3 || words > 11 || l.text.length > 80 || /[,;]$/.test(l.text)) return false
    if (!/^[\p{Lu}\d“"'(]/u.test(l.text) || DICE.test(l.text)) return false
    const big = l.size >= body * 1.2 && !/[.]$/.test(l.text)
    const capitals = mostlyCapitals(l.text) && l.size >= body * 0.8 && !/[.!?]$/.test(l.text) && !/^(STR|DEX|CON|INT|WIS|CHA)\b/.test(l.text)
    return (big || capitals) && alone(l)
  }

  const mend = mender(lines)
  const offset = pageOffset(pages)
  // A creature's name can be set in a way nothing else is, so it is also found from below: its size and type, then its Armor Class.
  const creature = new Set<Line>()
  const nameless: Line[] = []
  for (const l of lines) {
    if (!MONSTER.test(l.text) || !lines.slice(l.order + 1, l.order + 5).some((x) => /^(armor class|AC)\b/i.test(x.text))) continue
    const above = lines[l.order - 1]
    if (above && above.page === l.page && above.text.split(' ').length < 12 && above.y < l.y && l.y - above.y < 40 && letters(above.text).length > 2 && !/[.!?]$/.test(above.text)) creature.add(above)
    else nameless.push(l)
  }
  const heads: Heading[] = []
  for (let i = 0; i < lines.length; i++) {
    if (!could(lines[i]) && !creature.has(lines[i])) continue
    const first = lines[i]
    let last = first
    let name = first.text
    // A long name can run onto a second line.
    while (lines[i + 1] && could(lines[i + 1]) && lines[i + 1].page === first.page && lines[i + 1].column === first.column && Math.abs(lines[i + 1].size - first.size) < first.size * 0.08
      && lines[i + 1].y - last.y < first.size * 1.5 && name.split(' ').length < 9) { last = lines[++i]; name += ' ' + last.text }
    const next = lines[last.order + 1]
    const near = next && next.page === last.page && next.column === last.column ? [next.text, lines[last.order + 2]?.text ?? ''].join(' ') : ''
    const kind: RefKind = MONSTER.test(near) ? 'monster' : ITEM.test(near) ? 'item' : SPELL.test(near) ? 'spell' : DICE.test(near) ? 'table' : 'section'
    name = tidyName(mostlyCapitals(name) ? mend(name) : fixMarks(name))
    if (letters(name).length < 3) continue
    heads.push({ line: first, last, name, size: first.size, kind, inside: BLOCK_PARTS.test(name) || kind === 'table' })
  }
  // Sometimes the name is part of the picture. The heading before it, on the same page, is nearly always the same creature.
  for (const l of nameless) {
    const taken = new Set(heads.filter((h) => h.kind === 'monster').map((h) => plain(h.name)))
    const before = heads.filter((h) => h.line.page === l.page && h.line.order < l.order && h.kind === 'section' && !h.inside && !taken.has(plain(h.name))).at(-1)
    heads.push({ line: l, last: l, name: before?.name ?? `${l.text.split(',')[0]}, page ${l.page + 1 - offset}`, size: body * 1.1, kind: 'monster', inside: false, bare: true })
  }
  heads.sort((a, b) => a.line.order - b.line.order)
  // A well-made file also lists its contents. Use its spelling, and anything missed.
  for (const b of bookmarks) {
    const same = heads.find((h) => h.line.page === b.page && plain(h.name) === plain(b.name))
    if (same) { same.name = b.name; continue }
    const l = lines.find((x) => x.page === b.page && plain(x.text) === plain(b.name) && plain(b.name).length > 2)
    if (l) heads.push({ line: l, last: l, name: b.name, size: Math.max(l.size, body * 1.2), kind: 'section', inside: false })
  }
  heads.sort((a, b) => a.line.order - b.line.order)

  return heads.filter((h) => !BLOCK_PARTS.test(h.name)).map((h) => {
    // It runs until the next heading that isn't smaller, or for two pages.
    const at = heads.indexOf(h)
    let end = lines.length
    for (const n of heads.slice(at + 1)) {
      if (h.kind === 'table' ? !BLOCK_PARTS.test(n.name) : !n.inside && (h.kind !== 'section' || n.size >= h.size * 0.94 || n.kind !== 'section')) { end = n.line.order; break }
    }
    const mine = lines.slice(h.line.order, end).filter((l) => l.page <= h.line.page + 1)
    const areas: Area[] = []
    const parts = new Map<string, Line[]>() // one for each column of each page
    for (const l of mine) { const k = `${l.page}/${l.column}`; parts.set(k, [...(parts.get(k) ?? []), l]) }
    for (const part of parts.values()) {
      if (letters(part.map((l) => l.text).join('')).length < 6) continue // a smudge the scan read as text
      const { page, column } = part[0]
      const { width, height } = pages[page]
      const split = splits[page]
      const here = lines.filter((l) => l.page === page && l.column === column)
      // As wide as the text around it, so tables and indents aren't cut off.
      const left = Math.min(...here.map((l) => l.x)) - 7
      const right = Math.max(...here.map((l) => l.right)) + 7
      const top = part[0].y - part[0].size * 1.05 - (h.bare && part[0] === h.line ? 24 : 3)
      const bottom = Math.max(...part.map((l) => l.y)) + part[part.length - 1].size * 0.45 + 3
      const x0 = Math.max(0, split !== undefined && column === 1 ? Math.max(left, split - 4) : left)
      const x1 = Math.min(width, split !== undefined && column === 0 ? Math.min(right, split + 4) : right)
      areas.push({ page, x: x0 / width, y: Math.max(0, top) / height, w: (x1 - x0) / width, h: (Math.min(height, bottom) - Math.max(0, top)) / height })
    }
    return { name: h.name, kind: h.kind, page: h.line.page, areas: areas.slice(0, 4), text: prose(h.bare ? mine : mine.slice(h.last.order - h.line.order + 1)) }
  })
}

/** The words inside part of one page. */
export function textIn(p: PageText, a: Area) {
  const inside = p.scraps.filter((s) => { const x = (s.x + s.width / 2) / p.width, y = (s.y - s.size / 3) / p.height; return x >= a.x && x <= a.x + a.w && y >= a.y && y <= a.y + a.h })
  return prose(linesOf({ ...p, scraps: inside }, a.page))
}
