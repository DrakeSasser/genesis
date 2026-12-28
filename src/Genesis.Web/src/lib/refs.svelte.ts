import { api, type RefBook, type RefName } from './api'
import { norm } from './markdown'

/** One entry in one of the DM's books. */
export interface RefAt { book: RefBook; entry: RefName }

export const kindName: Record<RefName['kind'], string> = { item: 'Item', monster: 'Creature', spell: 'Spell', table: 'Table', section: 'Section' }
const order = { monster: 0, item: 0, spell: 0, section: 1, table: 2 }

/** "p. 198", as printed in the book. */
export const pageOf = (b: RefBook, page: number) => `p. ${page + 1 - b.offset > 0 ? page + 1 - b.offset : page + 1}`
export const about = ({ book, entry }: RefAt) => `${entry.kind === 'section' ? '' : kindName[entry.kind] + ', '}${book.name}, ${pageOf(book, entry.page)}`

class Refs {
  books = $state.raw<RefBook[]>([])
  #all = $derived(this.books.flatMap((book) => book.entries.map((entry) => ({ book, entry, n: norm(entry.name), old: entry.aliases?.map(norm) ?? [] }))))
  /** Every name once, for suggestions. */
  names = $derived([...new Set(this.#all.toSorted((a, b) => order[a.entry.kind] - order[b.entry.kind]).map((x) => x.entry.name))])

  async refresh() { this.books = await api.references() }

  /** Everything with exactly this name. Creatures, items and spells come before a section that only mentions them. */
  find(name: string): RefAt[] {
    const n = norm(name)
    return n ? this.#all.filter((x) => x.n === n || x.old.includes(n)).sort((a, b) => order[a.entry.kind] - order[b.entry.kind]) : []
  }
  /** Names that have all of these words, best first. */
  search(query: string, most = 6): RefAt[] {
    const q = norm(query)
    const words = q.split(' ').filter(Boolean)
    if (!words.length) return []
    const rank = (n: string) => (n === q ? 0 : n.startsWith(q) ? 1 : (' ' + n).includes(' ' + q) ? 2 : 3)
    return this.#all.filter((x) => words.every((w) => (' ' + x.n).includes(' ' + w)))
      .sort((a, b) => rank(a.n) - rank(b.n) || order[a.entry.kind] - order[b.entry.kind] || a.n.length - b.n.length).slice(0, most)
  }
  /** What an article is probably about: "Tarokka Cards" finds "Tarokka Deck". */
  guess(name: string): RefAt | undefined {
    const words = norm(name).split(' ').filter((w) => w.length > 2 && !['the', 'and', 'for'].includes(w)).map((w) => w.replace(/s$/, ''))
    if (!words.length) return
    return this.#all.filter((x) => order[x.entry.kind] === 0 && words.every((w) => (' ' + x.n).includes(' ' + w)) && x.n.split(' ').length <= words.length + 2).sort((a, b) => a.n.length - b.n.length)[0]
  }
}
export const refs = new Refs()
