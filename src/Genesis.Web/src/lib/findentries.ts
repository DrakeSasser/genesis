// Finds the entries in a book: each heading, and the part of the page that belongs to it.
// A PDF only says where each scrap of text goes, so this is worked out from sizes, capitals and positions. It is a good guess, not a certainty.

export type RefKind = 'item' | 'monster' | 'spell' | 'table' | 'section'
/** Part of a page, from 0 to 1 across and down. */
export interface Area { page: number; x: number; y: number; w: number; h: number }
export interface FoundEntry { name: string; kind: RefKind; page: number; areas: Area[]; text: string }
/** A scrap of text: its left end and baseline, in points from the page's top left. */
export interface Scrap { text: string; x: number; y: number; width: number; size: number; end: boolean; /** The PDF's own name for the font. */ font?: string }
export interface PageText { width: number; height: number; scraps: Scrap[] }

interface Line { text: string; page: number; x: number; right: number; y: number; size: number; order: number
  /** Which block of text on the page it is in, as an index into the zones. */ zone: number
  /** Set in small capitals: big first letters, and the rest the same shape but smaller. */ caps: boolean; /** Mostly in capitals, as the file has it. */ loud: boolean; /** Its capitals have been put right. */ recased?: boolean; /** The font, if it's all in one. */ font?: string }
/** One column, or a part of the page that goes across all of them. */
interface Zone { page: number; from: number; to: number; /** Set when a creature's box was cut out of the columns around it. */ box?: number }
interface Heading { line: Line; last: Line; name: string; size: number; kind: RefKind; inside: boolean; /** Found without a name above it. */ bare?: boolean; /** Part of a stat block, but on its own. */ boxed?: boolean }

const letters = (s: string) => s.replace(/[^\p{L}]/gu, '')
const mostlyCapitals = (s: string) => { const l = letters(s); return l.length > 3 && l.replace(/\p{Lu}/gu, '').length / l.length < 0.25 }

/** Parts of a stat block. They belong to the creature above them. */
const BLOCK_PARTS = /^(bonus |legendary |mythic |lair |epic )?(actions|reactions|traits)$|^(regional effects|variant:.*|the lair)$/i
const MONSTER = /^(tiny|small|medium|large|huge|gargantuan)\b[^.]{0,60},/i
const ITEM = /^(wondrous item|weapon|armor|armour|ring|rod|staff|wand|potion|scroll|adventuring gear|tattoo)\b.{0,60}(common|rare|legendary|artifact|unique|varies)/i
const SCHOOL = '(abjuration|conjuration|divination|enchantment|evocation|illusion|necromancy|transmutation)'
const SPELL = new RegExp(`^(level \\d ${SCHOOL}|\\d(st|nd|rd|th)[- ]level ${SCHOOL}|${SCHOOL} cantrip)\\b`, 'i')
/** Labels in a stat block. They are in capitals too, but aren't names. */
const LABEL = /^(STR|DEX|CON|INT|WIS|CHA|AC|HP|CR|XP|PB|DC|MOD|SAVE)\b/
const CREDIT = /^(design(ed)?|written|writing|words|text|created|illustrat(ed|ions?)|art(work)?|edited|editing|layout|cartography|maps?) by\b/i
/** Some fonts draw every letter as a capital and store any mix: "DiEt", "WImmeR". Names like McKay and DinoDragon are fine. */
const scrambled = (s: string) => s.split(/[\s-]+/).some((w) => /\p{Ll}\p{Lu}/u.test(w) && !/^(\p{Lu}[\p{Ll}'’]+)+\p{Lu}\p{Ll}{2,}$/u.test(w.replace(/[^\p{L}'’]/gu, '')))
const DICE = /^[dD](4|6|8|10|12|20|100|lO|l2|2O|lOO)\b/

/** Headings are often drawn twice in one spot, for an outline or a shadow. Only the first counts. */
function once(scraps: Scrap[]) {
  const drawn = new Map<string, Scrap[]>()
  return scraps.map((s) => {
    const k = s.text.trim().toLowerCase()
    if (!k) return s
    const same = drawn.get(k) ?? []
    if (same.some((o) => Math.abs(o.x - s.x) < Math.max(1.5, s.size * 0.12) && Math.abs(o.y - s.y) < Math.max(1.5, s.size * 0.12) && Math.abs(o.size - s.size) < s.size * 0.1)) return { ...s, text: '' }
    drawn.set(k, [...same, s])
    return s
  })
}

function linesOf(p: PageText, page: number): Line[] {
  const lines: Line[] = []
  const made = new Map<Line, Scrap[]>()
  let now: Line | undefined
  for (const s of once(p.scraps)) {
    if (!s.text.trim()) { if (now && s.text && !s.end) now.text += ' '; if (s.end) now = undefined; continue }
    const apart = now && (Math.abs(s.y - now.y) > Math.max(s.size, now.size) * 0.45 || s.x < now.right - s.size * 2 || s.x > now.right + Math.max(18, s.size * 2.4))
    if (!now || apart) lines.push((now = { text: '', page, x: s.x, right: s.x, y: s.y, size: 0, zone: 0, order: 0, caps: false, loud: false }))
    else if (s.x > now.right + s.size * 0.18 && !/\s$/.test(now.text) && !/^\s/.test(s.text)) now.text += ' '
    now.text += s.text
    now.right = Math.max(now.right, s.x + s.width)
    now.size = Math.max(now.size, s.size)
    made.set(now, [...(made.get(now) ?? []), s])
    if (s.end) now = undefined
  }
  for (const l of lines) {
    l.text = l.text.replace(/\s+/g, ' ').trim()
    const [big, small] = [true, false].map((b) => made.get(l)!.filter((s) => letters(s.text) && s.size > l.size * 0.9 === b))
    const count = (list: Scrap[]) => list.reduce((n, s) => n + letters(s.text).length, 0)
    const even = (list: Scrap[]) => Math.max(...list.map((s) => s.size)) - Math.min(...list.map((s) => s.size)) < 0.1
    l.caps = small.length > 0 && big.length > 0 && even(big) && even(small) && small[0].size > l.size * 0.6 && small[0].size < l.size * 0.8 && big.every((s) => letters(s.text).length < 3) && count(small) >= count(big)
    const fonts = new Set(made.get(l)!.map((s) => s.font))
    l.font = fonts.size === 1 ? [...fonts][0] : undefined
    // Wide-set capitals can come out as "Re Ac Tions".
    const piece = /^(bonus|legendary|mythic|lair|epic)?(actions|reactions|traits)$/i.exec(l.text.replace(/\s/g, ''))
    if (piece && /\s\S*\p{Lu}|\p{Ll}\p{Lu}|\p{Ll}\s/u.test(l.text)) { l.text = titled([piece[1], piece[2]].filter(Boolean).join(' ')); l.recased = true; continue }
    l.loud = mostlyCapitals(l.text)
    if (l.caps || (!DICE.test(l.text) && scrambled(l.text) && l.text.split(' ').length < 6)) { l.text = titled(fixMarks(l.text)); l.recased = true }
  }
  return lines.filter((l) => l.text)
}

const crosses = (l: Line, at: number) => l.x < at - 1 && l.right > at + 1

/** Where between two places the page is clearest from top to bottom. */
function clearest(lines: Line[], from: number, to: number) {
  const middle = (from + to) / 2
  let best = { at: middle, crossed: Infinity }
  for (let k = 0; k <= 20; k++) {
    const at = from + ((to - from) * k) / 20
    const crossed = lines.filter((l) => crosses(l, at)).length + Math.abs(at - middle) / (to - from)
    if (crossed < best.crossed) best = { at, crossed }
  }
  return best.at
}

/** Stretches of a two-column page where the text goes right across, such as a title or a boxed table. */
function bands(lines: Line[], at: number, body: number) {
  const out: { top: number; bottom: number; lines: number; size: number }[] = []
  for (const l of lines.filter((l) => crosses(l, at)).sort((a, b) => a.y - b.y)) {
    const last = out.at(-1)
    if (last && l.y - last.bottom < Math.max(l.size, body) * 4) { last.bottom = l.y; last.lines++; last.size = Math.max(last.size, l.size) }
    else out.push({ top: l.y - l.size, bottom: l.y, lines: 1, size: l.size })
  }
  // One line across the middle of a page is more likely a long line that strayed.
  return out.filter((b) => b.lines > 2 || (b.size >= body * 1.2 && !lines.some((l) => l.y < b.top)))
}

/** Splits part of a page into zones, in reading order, and says which each line is in. */
function lay(lines: Line[], page: number, from: number, to: number, body: number, zones: Zone[]) {
  const put = (some: Line[], a: number, b: number, box?: number) => { if (!some.length) return; for (const l of some) l.zone = zones.length; zones.push({ page, from: a, to: b, box }) }
  const wide = to - from
  const long = lines.filter((l) => l.right - l.x > wide * 0.12)
  const part = (l: Line, cuts: number[]) => cuts.filter((c) => (l.x + l.right) / 2 > c).length
  const fair = (some: Line[], cuts: number[], least: number) => cuts.every((c) => some.filter((l) => crosses(l, c)).length <= some.length * 0.15)
    && [...cuts, to].every((_, i) => some.filter((l) => part(l, cuts) === i && !cuts.some((c) => crosses(l, c))).length >= least)

  const at = clearest(long, from + wide * 0.4, from + wide * 0.6)
  const thirds = [clearest(long, from + wide * 0.28, from + wide * 0.38), clearest(long, from + wide * 0.62, from + wide * 0.72)]
  // Three columns: clear at both thirds, while the middle has text all the way down.
  if (long.length >= 15 && long.filter((l) => crosses(l, at)).length > long.length * 0.25 && fair(long, thirds, 4)) {
    ;[0, 1, 2].forEach((i) => put(lines.filter((l) => part(l, thirds) === i), [from, ...thirds][i], [...thirds, to][i]))
    return
  }
  const across = bands(lines, at, body)
  const within = (l: Line) => across.findIndex((b) => l.y >= b.top && l.y <= b.bottom + 2)
  if (long.length >= 8 && fair(long.filter((l) => within(l) < 0), [at], 3)) {
    const column = (l: Line) => part(l, [at])
    // A creature in a box across both columns: the parts at the top of the second column are under a different heading, so read the box by itself.
    const boxes = new Set<number>()
    const cuts = across.flatMap((b) => [b.top, b.bottom + 2])
    for (const l of lines) {
      if (column(l) || within(l) >= 0 || !MONSTER.test(l.text)) continue
      const right = lines.filter((x) => column(x) === 1).sort((a, b) => a.y - b.y)
      const piece = right.find((x) => x.y > l.y && BLOCK_PARTS.test(x.text))
      const above = piece && right.filter((x) => x.y < piece.y && x.size >= body * 1.2 && !BLOCK_PARTS.test(x.text)).at(-1)
      const name = lines.filter((x) => !column(x) && x.y < l.y && l.y - x.y < 40).sort((a, b) => b.y - a.y)[0] ?? l
      if (above && above.y < name.y - name.size && !right.some((x) => x.y < l.y && MONSTER.test(x.text) && x.y > above.y)) { cuts.push(name.y - name.size); boxes.add(name.y - name.size) }
    }
    cuts.sort((a, b) => a - b)
    for (let i = 0; i <= cuts.length; i++) {
      const slice = lines.filter((l) => l.y >= (cuts[i - 1] ?? -Infinity) && l.y < (cuts[i] ?? Infinity))
      if (slice.some((l) => within(l) >= 0)) put(slice, from, to)
      else { const box = boxes.has(cuts[i - 1]) ? zones.length : undefined; put(slice.filter((l) => !column(l)), from, at, box); put(slice.filter((l) => column(l)), at, to, box) }
    }
    return
  }
  put(lines, from, to)
}

const SMALL = new Set(['a', 'an', 'and', 'as', 'at', 'by', 'for', 'from', 'in', 'of', 'on', 'or', 'the', 'to', 'with'])
/** "LANTERN OF TIDES" to "Lantern of Tides". Names that already have lower case are left alone. */
export function tidyName(s: string) {
  s = s.replace(/\s+/g, ' ').replace(/[\s.:·•_|]+$/, '').replace(/^[\s.:·•_|]+/, '').replace(/\s*([-–])\s*(?=\p{L})/gu, (m, d) => (/\s/.test(m) && d === '–' ? ' – ' : d))
  return mostlyCapitals(s) || scrambled(s) ? titled(s) : s
}
function titled(s: string) {
  return s.toLowerCase().split(' ').map((w, i, all) => /^(npc|pc|dm)s?$/.test(w) ? w.replace(/^[a-z]+?(?=s?$)/, (x) => x.toUpperCase()) : /^(ii|iii|iv|vi|vii|viii|ix|xi|xii)$/.test(w) ? w.toUpperCase() : (i && SMALL.has(w) && !/:$/.test(all[i - 1]) ? w : w.replace(/(^|[-(“"/])(\p{L})/gu, (_, a, b) => a + b.toUpperCase()))).join(' ')
}
/** Scans read some digits as letters: "ld8" for 1d8, "+l" for +1. */
export const fixDigits = (s: string) =>
  s.replace(/(?<![A-Za-z])([lI\d]*)d([lIO\d]+)(?![A-Za-z])/g, (m, a, b) => (/[lI\d]/.test(b) ? `${a.replace(/[lI]/g, '1')}d${b.replace(/[lI]/g, '1').replace(/O/g, '0')}` : m)).replace(/([+−-])l\b/g, '$11').replace(/\bl(\d)/g, '1$1')

/** Scans read apostrophes and capital O as digits, and capital I as l: "Heliod1s", "0reskos", "lron". */
const fixMarks = (s: string) => s.replace(/(?<![\p{L}\d])l(?=[bcdfghkmnpqrstvwxz]\p{Ll}|[BCDFGHKMNPQRSTVWXZ])/gu, 'I').replace(/(?<=\p{L})1(?=s\b)/giu, "'").replace(/\s+'s\b/gi, "'s").replace(/(?<![\d.,])0(?=\p{L})/gu, 'O')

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
        if (joined && (bits.slice(from, to - 1).some((w) => /[:;,)]$/.test(w)) || bits.slice(from + 1, to).some((w) => /^\d+[\d.:)]/.test(w)))) continue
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
      const newPart = l.zone !== last.zone || l.page !== last.page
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
  const running = (l: Line) => edge(l) && (/^\W*\d{1,3}\W*$/.test(l.text) || (seen.get(plain(l.text))?.size ?? 0) > Math.max(1, Math.min(2, pages.length / 4)) || plain(l.text).length < 3)

  const lines: Line[] = []
  const zones: Zone[] = []
  all.forEach((page, n) => {
    const kept = page.filter((l) => !running(l))
    const { width, height } = pages[n]
    const middle = width / 2
    // Two facing pages saved as one: each half has its own columns.
    const spread = width > height * 1.2 && kept.filter((l) => crosses(l, middle)).length <= kept.length * 0.05
    if (spread) { lay(kept.filter((l) => (l.x + l.right) / 2 <= middle), n, 0, middle, body, zones); lay(kept.filter((l) => (l.x + l.right) / 2 > middle), n, middle, width, body, zones) }
    else lay(kept, n, 0, width, body, zones)
    kept.sort((a, b) => a.zone - b.zone || (Math.abs(a.y - b.y) < 2 ? a.x - b.x : a.y - b.y))
    for (const l of kept) { l.order = lines.length; lines.push(l) }
  })

  // A font used only for short lines by themselves is a heading font, even at the size of the text.
  const fonts = new Map<string, { all: number; short: number; rows: number; odd: number }>()
  for (const l of lines) if (l.font) {
    const f = fonts.get(l.font) ?? { all: 0, short: 0, rows: 0, odd: 0 }
    f.all += l.text.length; f.rows++
    if (l.text.split(' ').length < 9 && !/[.,;:]$/.test(l.text)) f.short++
    if (l.recased || /\p{Ll}\p{Lu}|^\p{Ll}/u.test(l.text)) f.odd++
    fonts.set(l.font, f)
  }
  const total = lines.reduce((n, l) => n + l.text.length, 0)
  const headingFont = (l: Line) => { const f = l.font ? fonts.get(l.font) : undefined; return !!f && f.rows > 4 && f.short > f.rows * 0.9 && f.all < total * 0.08 }
  /** Set apart by its font, with ordinary text under it. */
  const styled = (l: Line) => {
    if (l.size < body * 1.02 || !headingFont(l) || l.text.split(' ').length > 8 || /[.,;:!?]$/.test(l.text)) return false
    const next = lines[l.order + 1]
    return !!next && next.zone === l.zone && next.font !== l.font && next.y > l.y && next.y - l.y < l.size * 3 && next.size <= l.size
  }
  // A contents page is all headings, but none of them are really there.
  const contents = new Set(all.flatMap((page, n) => (page.filter((l) => /[.…·\ufffd_]{4,}/.test(l.text)).length > 4 || (n < 14 && page.length > 14 && page.filter((l) => /\D\s\d{1,3}$/.test(l.text)).length > page.length * 0.6) ? [n] : [])))

  const alone = (l: Line) => { // nothing else beside it in its column, as there would be in a table
    for (const d of [-2, -1, 1, 2]) { const o = lines[l.order + d]; if (o && o.page === l.page && o.zone === l.zone && Math.abs(o.y - l.y) < Math.min(l.size, o.size) * 0.5) return false }
    return true
  }
  /** A big heading that carries on: "TRICKS, TRAPS," and then "AND TREASURE". */
  const runsOn = (l: Line) => { const o = lines[l.order + 1]; return l.loud && l.size >= body * 1.2 && !!o && o.loud && o.zone === l.zone && Math.abs(o.size - l.size) < l.size * 0.08 && o.y > l.y && o.y - l.y < l.size * 1.5 }
  const could = (l: Line) => {
    const words = l.text.split(' ').length
    if (contents.has(l.page)) return false
    if (letters(l.text).length < 3 || words > 11 || l.text.length > 80 || (/[,;]$/.test(l.text) && !runsOn(l)) || CREDIT.test(l.text)) return false
    const special = styled(l)
    if ((!l.caps && !special && !/^[\p{Lu}\d“"'(]/u.test(l.text)) || DICE.test(l.text)) return false
    const big = l.size >= body * 1.2 && !/[.]$/.test(l.text)
    const capitals = (l.caps || l.loud) && l.size >= body * 0.8 && !/[.!?]$/.test(l.text) && !LABEL.test(l.text)
    return (big || capitals || special) && alone(l)
  }

  // Only scans need their capitals mended. In a clean file it would join words that belong apart.
  const loud = lines.filter((l) => l.loud)
  const stray = loud.filter((l) => l.text.split(' ').some((w) => /^[B-HJ-NP-Z]$/.test(w))).length
  const repair = mender(lines)
  const mend = stray > Math.max(3, loud.length * 0.03) ? repair : fixMarks
  // A creature's name can be set in a way nothing else is, so it is also found from below: its size and type, then its Armor Class.
  const named = new Set<Line>()
  const nameless: Line[] = []
  for (const l of lines) {
    if (!MONSTER.test(l.text) || !lines.slice(l.order + 1, l.order + 5).some((x) => /^(armor class|AC)\b/i.test(x.text))) continue
    const above = lines[l.order - 1]
    if (above && above.page === l.page && above.text.split(' ').length < 12 && above.y < l.y && l.y - above.y < 40 && letters(above.text).length > 2 && !/[.!?]$/.test(above.text)) named.add(above)
    else nameless.push(l)
  }
  // The same goes for spells and items: the line that gives the school or rarity is easier to be sure of than the name above it.
  for (const l of lines) {
    const above = lines[l.order - 1]
    if ((SPELL.test(l.text) || ITEM.test(l.text)) && above && above.zone === l.zone && l.y > above.y && l.y - above.y < l.size * 2.4 && above.text.split(' ').length < 9 && letters(above.text).length > 2 && !/[.,;:!?]$/.test(above.text) && /^[\p{Lu}\p{Ll}]/u.test(above.text) && above.size >= l.size && (above.font !== l.font || above.size > l.size) && alone(above)) named.add(above)
  }
  const heads: Heading[] = []
  for (let i = 0; i < lines.length; i++) {
    if (!could(lines[i]) && !named.has(lines[i])) continue
    const first = lines[i]
    let last = first
    let name = first.text
    // A long name can run onto a second line.
    while (lines[i + 1] && could(lines[i + 1]) && lines[i + 1].page === first.page && lines[i + 1].zone === first.zone && Math.abs(lines[i + 1].size - first.size) < first.size * 0.08
      && lines[i + 1].y - last.y < first.size * 1.5 && name.split(' ').length < 9) { last = lines[++i]; name += ' ' + last.text }
    const next = lines[last.order + 1]
    const near = next && next.page === last.page && next.zone === last.zone ? [next.text, lines[last.order + 2]?.text ?? ''].join(' ') : ''
    const kind: RefKind = MONSTER.test(near) ? 'monster' : ITEM.test(near) ? 'item' : SPELL.test(near) ? 'spell' : DICE.test(near) ? 'table' : 'section'
    const wide = name.split(' ').length > 4 && name.split(' ').filter((w) => w.length < 3).length > name.split(' ').length * 0.6 // "N e o n"
    const flat = headingFont(first) && fonts.get(first.font!)!.odd > 2 // it draws capitals whatever is typed, so nobody checked
    name = first.recased || wide || flat ? tidyName(titled((wide ? repair : mend)(name))) : tidyName(mostlyCapitals(name) ? mend(name) : fixMarks(name))
    if (letters(name).length < 3 || name.split(' ').length > 14 || (name.split(' ').length > 8 && /[.!?] \p{Lu}/u.test(name))) continue
    heads.push({ line: first, last, name, size: first.size, kind, inside: BLOCK_PARTS.test(name) || kind === 'table' })
  }
  // Sometimes the name is part of the picture. The heading before it, on the same page, is nearly always the same creature.
  for (const l of nameless) {
    const taken = new Set(heads.filter((h) => h.kind === 'monster').map((h) => plain(h.name)))
    const before = heads.filter((h) => h.line.page === l.page && h.line.order < l.order && h.kind === 'section' && !h.inside && !taken.has(plain(h.name))).at(-1)
    heads.push({ line: l, last: l, name: before?.name ?? `${l.text.split(',')[0]}, page ${l.page + 1}`, size: body * 1.1, kind: 'monster', inside: false, bare: true })
  }
  heads.sort((a, b) => a.line.order - b.line.order)
  // A well-made file also lists its contents. Use its spelling, and anything missed.
  for (const b of bookmarks) {
    const same = heads.find((h) => h.line.page === b.page && plain(h.name) === plain(b.name))
    // Bookmarks can lose the space where a line broke, so the page's own spelling is kept when it has more.
    const label = tidyName(b.name.replace(/\s+/g, ' '))
    if (same) { if (label.split(' ').length >= same.name.split(' ').length || same.name.split(' ').some((w) => w.length === 1 && !/[aio&\d]/i.test(w))) same.name = label; continue }
    const l = lines.find((x) => x.page === b.page && plain(x.text) === plain(b.name) && plain(b.name).length > 2)
    if (l) heads.push({ line: l, last: l, name: label, size: Math.max(l.size, body * 1.2), kind: 'section', inside: false })
  }
  heads.sort((a, b) => a.line.order - b.line.order)

  // Headings that come up again and again, like "Background" or "Clues", are parts of whatever they are under.
  const times = new Map<string, number>()
  for (const h of heads) times.set(h.name, (times.get(h.name) ?? 0) + 1)
  const minor = (h: Heading) => BLOCK_PARTS.test(h.name) || (h.kind === 'section' && (times.get(h.name) ?? 0) > (h.size <= body * 1.1 ? 2 : 4))
  // "Lair Actions" in a box of its own isn't part of the text before it.
  heads.forEach((h, i) => {
    const under = heads.slice(0, i).filter((x) => !minor(x)).at(-1)
    if (BLOCK_PARTS.test(h.name) && under && under.kind !== 'monster' && lines[h.line.order - 1]?.zone !== h.line.zone) { h.inside = false; h.boxed = true }
  })
  const pageAfter = (n: number) => lines.find((l) => l.page > n)?.page ?? n // past any page that is only a picture

  const found = heads.filter((h) => h.boxed || !minor(h)).map((h) => {
    // It runs until the next heading that isn't smaller, or for two pages.
    const at = heads.indexOf(h)
    let end = lines.length
    for (const n of heads.slice(at + 1)) {
      if (h.kind === 'table' ? !BLOCK_PARTS.test(n.name) : !n.inside && (h.kind !== 'section' || n.size >= h.size * 0.94 || n.kind !== 'section')) { end = n.line.order; break }
    }
    const box = zones[h.line.zone].box
    const mine = lines.slice(h.line.order, end).filter((l) => h.boxed ? l.zone === h.line.zone : h.kind === 'monster' ? l.page <= h.line.page + 1 && (box === undefined || zones[l.zone].box === box) : l.page <= pageAfter(h.line.page))
    const areas: Area[] = []
    const parts = new Map<string, Line[]>() // one for each column of each page, or box across them
    for (const l of mine) { const k = `${l.zone}`; parts.set(k, [...(parts.get(k) ?? []), l]) }
    for (const part of parts.values()) {
      if (letters(part.map((l) => l.text).join('')).length < 6) continue // a smudge the scan read as text
      const { page, zone } = part[0]
      const { width, height } = pages[page]
      const { from, to } = zones[zone]
      const here = lines.filter((l) => l.zone === zone)
      // As wide as the text around it, so tables and indents aren't cut off.
      const left = Math.min(...here.map((l) => l.x)) - 7
      const right = Math.max(...here.map((l) => l.right)) + 7
      const top = part[0].y - part[0].size * 1.05 - (h.bare && part[0] === h.line ? 24 : 3)
      const bottom = Math.max(...part.map((l) => l.y)) + part[part.length - 1].size * 0.45 + 3
      const x0 = Math.max(0, from ? Math.max(left, from - 4) : left)
      const x1 = Math.min(width, to < width ? Math.min(right, to + 4) : right)
      areas.push({ page, x: x0 / width, y: Math.max(0, top) / height, w: (x1 - x0) / width, h: (Math.min(height, bottom) - Math.max(0, top)) / height })
    }
    return { name: h.name, kind: h.kind, page: h.line.page, areas: areas.slice(0, 4), text: prose(h.bare ? mine : mine.slice(h.last.order - h.line.order + 1)) }
  })
  // A label with nothing under it, or something hanging off the page, isn't an entry.
  return found.map((e) => ({ ...e, areas: e.areas.filter((a) => a.w > 0.01 && a.h > 0.006 && a.x + a.w <= 1.001 && a.y + a.h <= 1.001) })).filter((e) => e.areas.length)
}

/** The words inside part of one page. */
export function textIn(p: PageText, a: Area) {
  const inside = p.scraps.filter((s) => { const x = (s.x + s.width / 2) / p.width, y = (s.y - s.size / 3) / p.height; return x >= a.x && x <= a.x + a.w && y >= a.y && y <= a.y + a.h })
  return prose(linesOf({ ...p, scraps: inside }, a.page))
}
