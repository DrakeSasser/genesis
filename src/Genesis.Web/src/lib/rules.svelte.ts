import type { Book, OpenRule } from './api'
import { norm } from './markdown'

// The free 2014 and 2024 rules, for the DM's page and the players'. Both fetch the same kind of files, and the players' leave out what the DM hasn't opened.
export type Edition = '2024' | '2014'
export interface Rule { edition: Edition; id: string; kind: RuleKind; name: string; about: string; was?: string }
export type RuleKind = 'condition' | 'rule' | 'spell' | 'class' | 'species' | 'feat' | 'background' | 'gear' | 'item' | 'monster' | 'feature'
export interface RuleHit { rule: Rule; before: string; match: string; after: string }

/** For a name that several things have, which one is meant. Keep in step with RuleBook in Rules.cs. */
const order: RuleKind[] = ['condition', 'rule', 'spell', 'class', 'species', 'feat', 'background', 'gear', 'item', 'monster', 'feature']
export const ruleKind: Record<RuleKind, string> = {
  condition: 'Condition', rule: 'Rule', spell: 'Spell', class: 'Class', species: 'Species', feat: 'Feat', background: 'Background', gear: 'Equipment', item: 'Magic item', monster: 'Creature', feature: 'Class feature',
}
/** What a link to the rules starts with. "rule" finds any kind. */
export const ruleLink = new RegExp(`^(${order.join('|')}):`, 'i')

type Named = Rule & { n: string; w: string }
type Index = Record<Edition, { credit: string; entries: [string, RuleKind, string, string, string?][] }>

class Rules {
  #base = ''
  #texts = new Map<string, Promise<Record<string, string>>>()
  #own = $state.raw<OpenRule[]>([])
  #all = $state.raw<Named[]>([])
  credit = $state.raw<Record<string, string>>({})
  /** For the DM: which kinds players can look up by themselves. */
  sharing = $state.raw({ monsters: false, items: false })
  /** Words from the search box at the top, for the rules page to look for. */
  asked = $state('')
  ready = $derived(this.#all.length > 0)

  async load(base: string) {
    const r = await fetch(base + 'index.json', { cache: 'no-cache' })
    if (!r.ok) return // a site published before there were rules
    const index = (await r.json()) as Index
    this.#base = base
    this.#texts.clear()
    this.credit = Object.fromEntries(Object.entries(index).map(([e, b]) => [e, b.credit]))
    this.#all = (['2024', '2014'] as const).flatMap((edition) => (index[edition]?.entries ?? []).map(([id, kind, name, about, was]) => ({ edition, id, kind, name, about, was, n: norm(name), w: was ? norm(was) : '' })))
  }
  /** Rules this book opens that players can't look up by themselves. They come with the book. */
  from(book: Book) { this.#own = book.rules ?? [] }

  opens = (kind: RuleKind) => (kind === 'monster' ? this.sharing.monsters : kind === 'item' ? this.sharing.items : true)
  at(edition: string, id: string): Rule | undefined {
    return this.#all.find((r) => r.edition === edition && r.id === id) ?? (this.#own.find((r) => r.edition === edition && r.id === id) as Rule | undefined)
  }
  /** Whether this page has everything of a kind. The players' may only have the ones their book opens. */
  has = (kind: RuleKind) => this.#all.some((r) => r.kind === kind)
  list = (edition: Edition) => this.#all.filter((r) => r.edition === edition)

  /** What a link means: "rule" and a name, or a kind and a name, with "@2014" for that edition. Best first. */
  find(target: string, edition?: Edition): Rule[] {
    const m = /^(?:(\w+):)?([^@]+?)\s*(?:@(\d+))?$/.exec(target)
    if (!m) return []
    const kind = m[1]?.toLowerCase()
    const n = norm(m[2])
    const rank = (r: Rule) => order.indexOf(r.kind)
    const editions = m[3] ? [m[3]] : edition ? [edition] : ['2024', '2014']
    // Another kind only stands in when neither edition has the one that was asked for.
    for (const strict of kind && kind !== 'rule' ? [true, false] : [false]) for (const e of editions) {
      const here = this.#all.filter((r) => r.edition === e && (!strict || r.kind === kind))
      for (const found of [here.filter((r) => r.id === m[2]), here.filter((r) => r.n === n), here.filter((r) => r.w === n)])
        if (n && found.length) return found.toSorted((a, b) => rank(a) - rank(b))
    }
    return []
  }
  /** The shortest link that leads to this one. */
  link(r: Rule) {
    const at = r.edition === '2024' ? '' : '@2014'
    for (const t of [`rule:${r.name}`, `${r.kind}:${r.name}`, `rule:${r.name}${at}`, `${r.kind}:${r.name}${at}`]) if (this.find(t)[0]?.id === r.id && this.find(t)[0].edition === r.edition) return t
    return `rule:${r.id}${at}`
  }
  /** The same thing in the other edition. */
  twin(r: Rule): Rule | undefined {
    const there = this.#all.filter((x) => x.edition !== r.edition && x.kind === r.kind)
    const n = norm(r.name)
    return there.find((x) => x.n === n) ?? there.find((x) => (r.was ? x.n === norm(r.was) : x.w === n))
  }
  /** Names that have all of these words, best first. Without an edition, 2014 only adds what 2024 doesn't have. */
  search(query: string, edition?: Edition, most = 6): Rule[] {
    const q = norm(query)
    const words = q.split(' ').filter(Boolean)
    if (!words.length) return []
    const rank = (r: Named) => (r.n === q ? 0 : r.n.startsWith(q) ? 1 : (' ' + r.n).includes(' ' + q) ? 2 : 3)
    const has = (r: Named) => words.every((w) => (' ' + r.n).includes(' ' + w)) || (!!r.w && words.every((w) => (' ' + r.w).includes(' ' + w)))
    return this.#all.filter((r) => (!edition || r.edition === edition) && has(r) && (edition || r.edition === '2024' || !this.twin(r)))
      .sort((a, b) => rank(a) - rank(b) || order.indexOf(a.kind) - order.indexOf(b.kind) || a.n.length - b.n.length || b.edition.localeCompare(a.edition)).slice(0, most)
  }

  #file(edition: Edition, kind: RuleKind) {
    const name = `${edition}-${kind}.json`
    let f = this.#texts.get(name)
    if (!f) {
      f = fetch(this.#base + name, { cache: 'no-cache' }).then((r) => { if (!r.ok) throw new Error("The rules didn't load. Check your connection and try again."); return r.json() })
      f.catch(() => this.#texts.delete(name))
      this.#texts.set(name, f)
    }
    return f
  }
  async text(r: Rule) { return this.#own.find((o) => o.edition === r.edition && o.id === r.id)?.text ?? (await this.#file(r.edition, r.kind))[r.id] ?? '' }

  /** Where these words are, anywhere in one edition. */
  async inText(query: string, edition: Edition, most = 30): Promise<RuleHit[]> {
    const q = query.trim().toLowerCase()
    const here = this.list(edition)
    const kinds = [...new Set(here.map((r) => r.kind))]
    const texts = new Map(await Promise.all(kinds.map(async (k) => [k, await this.#file(edition, k)] as const)))
    const hits: RuleHit[] = []
    for (const kind of order) for (const rule of here.filter((r) => r.kind === kind)) {
      const t = plainRule(texts.get(kind)?.[rule.id] ?? '')
      const i = t.toLowerCase().indexOf(q)
      if (i < 0) continue
      hits.push({ rule, before: (i > 50 ? '… ' : '') + t.slice(Math.max(0, i - 50), i), match: t.slice(i, i + q.length), after: t.slice(i + q.length, i + q.length + 90) + '…' })
      if (hits.length === most) return hits
    }
    return hits
  }
}
export const rules = new Rules()

const plainRule = (t: string) => t.replace(/\{rule: (.*?)\|.*?\}/g, '$1').replace(/^\|[-:| ]+\|$/gm, '').replace(/[*_#|]+/g, ' ').replace(/\s+/g, ' ')
export const aboutRule = (r: Rule) => `${ruleKind[r.kind]}${r.about && r.about !== ruleKind[r.kind] ? ', ' + r.about.replace(/ \(.*/, '') : ''}, ${r.edition} rules`
