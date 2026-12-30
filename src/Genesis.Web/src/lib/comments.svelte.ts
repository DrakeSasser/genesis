import { tick } from 'svelte'
import { letters } from './quote'
import { inWorld } from './world.svelte'

export interface Note { id: string; name: string; dm: boolean; mine: boolean; text: string; when: number; group?: string | null }
export interface Thread {
  id: string; article: string; quote: string; nth: number; /** The words it was on have gone. */ changed: boolean; audience: 'everyone' | 'dm'
  resolved: boolean; canResolve: boolean; notes: Note[]
  /** For the DM: the article's name, who wrote it, and which groups can read it. */
  name?: string; group?: string | null; seenBy?: string[] | null
}
/** What a new comment is on. An empty quote is the whole article. */
export interface Target { article: string; quote: string; nth: number; /** DM-only words, which can't be shown to players. */ secret?: boolean }
export interface Draft extends Target { text: string; audience: 'everyone' | 'dm' }

/** Where comments are kept: the player site for players, Genesis for the DM. */
export interface Source {
  dm: boolean
  load(): Promise<{ threads: Thread[]; state: CommentsState; message?: string | null }>
  add(d: Draft, name: string): Promise<void>
  reply(thread: string, text: string, name: string): Promise<void>
  resolve(thread: string, resolved: boolean): Promise<void>
  remove(thread: string, note: string): Promise<void>
}
export type CommentsState = 'loading' | 'off' | 'ready' | 'on' | 'offline'

const read = (key: string) => { try { return localStorage.getItem(key) } catch { return null } }
const write = (key: string, value: string) => { try { localStorage.setItem(key, value) } catch { /* lasts until the page closes */ } }
const SEEN = 'genesis-comments-seen'
const NAME = 'genesis-name'

export class Comments {
  threads = $state.raw<Thread[]>([])
  state = $state<CommentsState>('loading')
  message = $state('')
  /** Null until the player has been asked. Empty if they'd rather not say yet. */
  name = $state(read(NAME))
  target = $state.raw<Target>()
  active = $state<string>()
  seen = $state(Number(read(inWorld(SEEN))) || 0)
  /** Threads whose words are on the page, by id. */
  found = $state.raw(new Map<string, Range>())

  constructor(readonly source: Source) {}

  fresh = $derived.by(() => this.threads.flatMap((t) => t.notes).filter((n) => !n.mine && n.text && n.when > this.seen).length)
  openIn = $derived.by(() => {
    const m = new Map<string, number>()
    for (const t of this.threads) if (!t.resolved) m.set(t.article, (m.get(t.article) ?? 0) + 1)
    return m
  })

  async refresh() {
    try {
      const { threads, state, message } = await this.source.load()
      this.state = state
      this.message = message ?? ''
      if (JSON.stringify(threads) !== JSON.stringify(this.threads)) this.threads = threads
    } catch { if (this.state === 'on') this.state = 'offline' }
  }
  setName(name: string) { this.name = name.trim().slice(0, 40); write(NAME, this.name) }
  markSeen() {
    const last = Math.max(0, ...this.threads.flatMap((t) => t.notes.map((n) => n.when)))
    if (last > this.seen) { this.seen = last; write(inWorld(SEEN), String(last)) }
  }
}

// Buttons and labels inside an article aren't part of its text.
const SKIP = '.acts, .lab, .beats-here, .seam, .edit, .slot, .on-map, .src'

interface Spelled { letters: string; at: { node: Text; offset: number }[] }
/** An article's letters, and where on the page each one is. */
function spell(article: Element): Spelled {
  const out: Spelled = { letters: '', at: [] }
  const walk = document.createTreeWalker(article, NodeFilter.SHOW_TEXT, (n) => (n.parentElement?.closest(SKIP) ? NodeFilter.FILTER_REJECT : NodeFilter.FILTER_ACCEPT))
  for (let n = walk.nextNode() as Text | null; n; n = walk.nextNode() as Text | null) {
    let offset = 0
    for (const c of n.data) {
      for (const l of letters(c)) { out.letters += l; for (let i = 0; i < l.length; i++) out.at.push({ node: n, offset }) }
      offset += c.length
    }
  }
  return out
}
function starts(s: Spelled, wanted: string) {
  const all: number[] = []
  for (let i = s.letters.indexOf(wanted); i >= 0; i = s.letters.indexOf(wanted, i + 1)) all.push(i)
  return all
}

/** Finds the words each thread is on. */
export function locate(threads: Thread[]) {
  const found = new Map<string, Range>()
  const spelled = new Map<string, Spelled>()
  for (const t of threads) {
    const wanted = letters(t.quote)
    const article = wanted && document.getElementById(t.article)
    if (!article) continue
    let s = spelled.get(t.article)
    if (!s) spelled.set(t.article, (s = spell(article)))
    const all = starts(s, wanted)
    if (!all.length) continue
    const from = all[Math.min(t.nth, all.length - 1)]
    const [a, z] = [s.at[from], s.at[from + wanted.length - 1]]
    const r = document.createRange()
    r.setStart(a.node, a.offset)
    r.setEnd(z.node, Math.min(z.node.length, z.offset + String.fromCodePoint(z.node.data.codePointAt(z.offset)!).length))
    found.set(t.id, r)
  }
  return found
}

/** What the reader has selected, if it is inside one article. */
export function selected(root: Element): (Target & { box: DOMRect }) | undefined {
  const sel = getSelection()
  if (!sel || sel.isCollapsed || !sel.rangeCount) return
  const range = sel.getRangeAt(0)
  const within = (n: Node) => (n instanceof Element ? n : n.parentElement)?.closest('article')
  const article = within(range.startContainer)
  // Selecting a whole paragraph often ends at the very start of the next one.
  const end = within(range.endContainer)
  if (!article || !root.contains(article) || (end !== article && range.endOffset > 0)) return
  const s = spell(article)
  const inside = (i: number) => { try { return range.comparePoint(s.at[i].node, s.at[i].offset) } catch { return 1 } }
  let first = 0
  while (first < s.at.length && inside(first) < 0) first++
  let last = first
  while (last < s.at.length && (inside(last) === 0 && !(s.at[last].node === range.endContainer && s.at[last].offset >= range.endOffset))) last++
  if (last === first) return
  const quote = sel.toString().replace(/\s+/g, ' ').trim()
  const wanted = letters(quote)
  if (!wanted || wanted !== s.letters.slice(first, last)) return // it includes something that isn't article text
  const rects = range.getClientRects()
  const parts = [range.startContainer, range.endContainer].map((n) => (n instanceof Element ? n : n.parentElement))
  const secret = parts.some((p) => p?.closest('aside.dm, aside.hook, .dm-inline, .todo')) || !!range.cloneContents().querySelector('aside.dm, aside.hook, .dm-inline, .todo')
  return { article: article.id, quote, nth: Math.max(0, starts(s, wanted).indexOf(first)), secret, box: rects[rects.length - 1] ?? range.getBoundingClientRect() }
}

/** Scrolls to the words, or to the article if they are gone. */
export async function show(c: Comments, t: Thread) {
  await tick()
  c.active = t.id
  const at = c.found.get(t.id)?.startContainer.parentElement ?? document.getElementById(t.article)
  at?.scrollIntoView({ block: 'center' })
}

// ---- where players' comments come from

export interface PlayerSource extends Source { dm: false }
export function playerSource(link: string): PlayerSource {
  // Marks this browser as the writer of its own comments. It isn't a name or a login.
  const KEY = 'genesis-browser'
  let browser = read(KEY)
  if (!browser) { browser = Array.from(crypto.getRandomValues(new Uint8Array(24)), (b) => b.toString(16).padStart(2, '0')).join(''); write(KEY, browser) }
  const call = async (path: string, body?: unknown) => {
    let r: Response
    try {
      r = await fetch(`../api/g/${link}/comments${path}`, { method: body ? 'POST' : 'GET', cache: 'no-store', headers: { 'X-Browser': browser!, ...(body ? { 'Content-Type': 'application/json' } : {}) }, body: body ? JSON.stringify(body) : undefined })
    } catch { throw new Error("Couldn't send that. Check your connection.") }
    const said = await r.json().catch(() => null)
    if (!r.ok || !said) throw new Error(said?.message ?? "Comments aren't working right now.")
    return said
  }
  return {
    dm: false,
    load: async () => ({ threads: await call(''), state: 'on' }),
    add: (d, name) => call('', { article: d.article, quote: d.quote, nth: d.nth, text: d.text, audience: d.audience, name }),
    reply: (thread, text, name) => call('/reply', { thread, text, name }),
    resolve: (thread, resolved) => call('/resolve', { thread, resolved }),
    remove: (_, note) => call('/delete', { note }),
  }
}
