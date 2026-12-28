import type { CommentsState, Thread } from './comments.svelte'

export interface NamedId { id: string; name: string }
export interface Fact { label: string; value: string }
export interface Block { kind: 'text' | 'dm' | 'hook' | 'read-aloud' | 'stats'; text: string; rows?: Fact[] | null; index?: number | null; knownBy?: string[] | null }
export interface RevealItem { article: string; part?: string | null; index?: number | null }
export interface RecentItem { anchor: string; name: string; when: string; blocks: Block[] }
export interface Item {
  id: string | null; anchor: string; name: string; depth: number; isGroup: boolean; runIn: boolean; lead: boolean; words: number
  knownBy: string[]; facts: Fact[]; blocks: Block[]; /** Story beats that happen here. */ beats?: NamedId[] | null
  /** Groups in `knownBy` that only get it at the next publish. */ waiting?: string[] | null
}
export interface Chapter { slug: string; number: number; title: string; intro: Block[]; outro: Block[]; items: Item[] }
export interface Book {
  title: string; cover: string | null; reader: string; readers: NamedId[]; chapters: Chapter[]
  unplaced: NamedId[]; problems: string[]; recent: RecentItem[]
}
export interface Article { id: string; name: string; type: string; knownToAll: boolean; groups: string[]; body: string; version: string }
export interface ChapterText { title: string; intro: string; outro: string; knownToAll: boolean; version: string }
export interface GroupPreview {
  id: string; name: string; link: string; articles: number; published: boolean
  added: string[]; changed: string[]; removed: string[]; gaps: string[]; blocked: string[]
}
/** Every group, and what publishing now would change for each. */
export interface Players { folder: string; groups: GroupPreview[]; published: boolean }
export interface RevealPreview {
  items: RevealItem[]; known: RevealItem[]; undo: RevealItem[]; shown: { name: string; isNew: boolean; facts: Fact[]; blocks: Block[] }[]
  mentions: { id: string; name: string; secret: boolean }[]; others: { group: string; articles: string[] }[]; notes: string[]; blocked: string[]
}
export interface SiteStatus { state: 'off' | 'idle' | 'sending' | 'failed'; address: string | null; message: string | null; sent: string | null }
export interface TodoPlace {
  where: string; index: number; anchor: string | null; nth: number; name: string; chapter: string | null
  kind: 'text' | 'dm' | 'hook' | 'readaloud'; before: string; after: string; version: string
}
/** Every place with exactly the same to-do. */
export interface Todo { text: string; places: TodoPlace[] }
/** A to-do that a save replaced. `with` is null when it isn't clear what replaced it. */
export interface Replaced { text: string; with: string | null }
/** What an undo needs: each file as it was. */
export interface FilledFile { where: string; before: string; version: string }
/** A to-do to fill in, the places to offer, and which of them start ticked. */
export interface Filling { text: string; value: string; places: TodoPlace[]; ticked: boolean; /** Set when an edit already replaced one, and these are the others. */ from?: string }
export interface OutlineText { text: string; version: string }

export interface BeatReveal { article: string; part: string | null; name: string; text: string | null; missing: boolean }
/** `left` is how many of the beat's reveals the group doesn't know yet. */
export interface BeatProgress { group: string; when: string | null; left: number; here: boolean }
export interface Beat { id: string; name: string; place: NamedId | null; note: string | null; reveals: BeatReveal[]; progress: BeatProgress[] }
export interface BeatEdit { name: string; note: string; place?: string; reveals: RevealItem[] }
export interface PartInfo { part: string | null; index: number; text: string }

/** Where a new article starts from. */
export interface NewHere { name: string; after?: NamedId; chapter?: string }

/** Building the world, or playing with a group. Each has its own buttons. */
export type Mode = 'build' | 'play'

/** What the side panel is showing. */
export type Panel =
  | { kind: 'article'; id: string; /** Just made, so the cursor goes in the text. */ fresh?: boolean }
  | { kind: 'chapter'; slug: string; title: string; which: 'intro' | 'outro' }
  | { kind: 'outline' }
  | { kind: 'todos' }
  | { kind: 'comments' }
  | { kind: 'reveal'; title: string; items: RevealItem[]; /** Reaching a story beat, which offers a list to pick from. */ beat?: Beat }
  | { kind: 'beat'; beat?: Beat }

export class ApiError extends Error {
  constructor(message: string, readonly status: number) { super(message) }
}

async function call<T>(method: string, path: string, body?: unknown): Promise<T> {
  let r: Response
  try {
    r = await fetch('/api/' + path, {
      method,
      headers: body ? { 'Content-Type': 'application/json' } : {},
      body: body ? JSON.stringify(body) : undefined,
    })
  } catch {
    throw new ApiError("Can't reach Genesis. Is its window still open?", 0)
  }
  if (!r.ok) throw new ApiError((await r.json().catch(() => null))?.message ?? `Error ${r.status}`, r.status)
  return r.json()
}

export const api = {
  book: () => call<Book>('GET', 'book'),
  names: () => call<NamedId[]>('GET', 'names'),
  types: () => call<string[]>('GET', 'types'),
  article: (id: string) => call<Article>('GET', 'articles/' + id),
  /** `had` is who could see it when it was opened. */
  saveArticle: ({ groups, ...a }: Article, had: string[]) =>
    call<{ article: Article; filled: Replaced[] }>('PUT', 'articles/' + a.id, { ...a, show: groups.filter((g) => !had.includes(g)), hide: had.filter((g) => !groups.includes(g)) }),
  createArticle: (a: { name: string; type: string; after?: string; chapter?: string; knownToAll: boolean; groups: string[] }) => call<Article>('POST', 'articles', a),
  chapter: (slug: string) => call<ChapterText>('GET', 'chapters/' + slug),
  saveChapter: (slug: string, c: ChapterText) => call<{ chapter: ChapterText; filled: Replaced[] }>('PUT', 'chapters/' + slug, c),
  todos: () => call<Todo[]>('GET', 'todos'),
  fillTodos: (text: string, value: string, places: TodoPlace[]) =>
    call<FilledFile[]>('POST', 'todos/fill', { text, with: value, places: places.map(({ where, index, version }) => ({ where, index, version })) }),
  undoFill: (files: FilledFile[]) => call<{ done: boolean }>('POST', 'todos/undo', files),
  outline: () => call<OutlineText>('GET', 'outline'),
  publishPreview: () => call<Players>('GET', 'publish'),
  publish: () => call<{ folder: string; groups: GroupPreview[] }>('POST', 'publish', { yes: true }),
  site: () => call<SiteStatus>('GET', 'site'),
  sendSite: () => call<SiteStatus>('POST', 'site', { yes: true }),
  revealPreview: (group: string, items: RevealItem[]) => call<RevealPreview>('POST', 'reveal/preview', { group, items }),
  reveal: (group: string, items: RevealItem[]) => call<{ published: boolean }>('POST', 'reveal', { group, items }),
  takeBack: (group: string, items: RevealItem[]) => call<{ published: boolean }>('POST', 'reveal/undo', { group, items }),
  parts: (article: string) => call<PartInfo[]>('GET', 'parts/' + article),
  beats: () => call<Beat[]>('GET', 'beats'),
  addBeat: (b: BeatEdit) => call<{ id: string }>('POST', 'beats', b),
  saveBeat: (id: string, b: BeatEdit) => call<{ id: string }>('PUT', 'beats/' + id, b),
  deleteBeat: (id: string) => call<{ id: string }>('DELETE', 'beats/' + id),
  moveBeat: (id: string, to: number) => call<{ id: string }>('POST', `beats/${id}/move`, { to }),
  reachBeat: (id: string, group: string, items: RevealItem[]) => call<{ published: boolean }>('POST', `beats/${id}/reach`, { group, items }),
  unreachBeat: (id: string, group: string) => call<{ id: string }>('POST', `beats/${id}/unreach`, { group }),
  comments: () => call<{ state: CommentsState; message: string | null; threads: Thread[] }>('GET', 'comments'),
  comment: (c: { article: string; quote: string; nth: number; text: string; audience: string }) => call<{ done: boolean }>('POST', 'comments', c),
  commentAction: (what: 'reply' | 'resolve' | 'delete', a: { thread: string; note?: string; text?: string; resolved?: boolean }) => call<{ done: boolean }>('POST', 'comments/' + what, { resolved: false, ...a }),
  commentsOn: () => call<SiteStatus>('POST', 'comments/on', { yes: true }),
  commentsOff: () => call<SiteStatus>('POST', 'comments/off', { yes: true }),
  addGroup: (name: string) => call<{ id: string }>('POST', 'groups', { name }),
  renameGroup: (id: string, name: string) => call<{ id: string }>('PUT', 'groups/' + id, { name }),
  deleteGroup: (id: string) => call<{ published: boolean }>('DELETE', 'groups/' + id),
  newLink: (id: string) => call<{ published: boolean }>('POST', `groups/${id}/link`, { yes: true }),
  saveOutline: (o: OutlineText) => call<OutlineText>('PUT', 'outline', o),
}
