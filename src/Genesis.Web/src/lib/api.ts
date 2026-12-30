import type { Area, RefKind } from './findentries'
import type { CommentsState, Thread } from './comments.svelte'
import { world, type WorldInfo } from './world.svelte'

export interface NamedId { id: string; name: string }
export interface Fact { label: string; value: string }
export interface Block { kind: 'text' | 'dm' | 'hook' | 'read-aloud' | 'stats' | 'source'; text: string; rows?: Fact[] | null; index?: number | null; knownBy?: string[] | null }
export interface RevealItem { article: string; part?: string | null; index?: number | null }
export interface RecentItem { anchor: string; name: string; when: string; blocks: Block[] }
export interface Item extends Versioned {
  id: string | null; anchor: string; name: string; depth: number; isGroup: boolean; runIn: boolean; lead: boolean; words: number
  knownBy: string[]; facts: Fact[]; blocks: Block[]; /** Story beats that happen here. */ beats?: NamedId[] | null
  /** Groups in `knownBy` that only get it at the next publish. */ waiting?: string[] | null
  /** The entry in the DM's books that this is. */ reference?: string | null; /** Players can see which book that is. */ showReference?: boolean | null
}
export interface Paragraph { kind: 'text' | 'dm' | 'hook' | 'read-aloud'; text: string }
/** A difference between the base and a group's version. It has an id if both changed it and it needs a decision. */
export interface ChangedPart { id: string | null; label: string | null; held: boolean; base: Paragraph[]; theirs: Paragraph[] }
export interface VersionChange { id: string; name: string; baseName: string; kind: 'changed' | 'own' | 'dropped' | 'orphan'; type: string; known: boolean; conflicts: number; same: number; version: string; parts: ChangedPart[]; /** For a pin, the map it is on. */ where?: string | null }
/** `used` is how many articles have it. `builtIn` ones are in every world, and can't be changed. */
export interface ArticleType { name: string; used: number; builtIn: boolean }
export interface VersionCount { id: string; changes: number; conflicts: number }
export interface DeleteEffect { id: string; name: string; has: 'changed' | 'learned' | 'reached' }
export interface GroupEvent { when: string; what: 'beat' | 'article' | 'part' | 'map' | 'pin'; name: string; id: string | null; text: string | null }
/** One group at a glance. */
export interface GroupView { id: string; name: string; knows: number; articles: number; here: NamedId | null; next: NamedId | null; history: GroupEvent[]; notes: string; noteBlocks: Block[]; notesVersion: string }
interface VersionStep { article: string; version: string; part?: string; useBase?: boolean }
/** For the DM. In a group's version: "changed" from the base, or their "own", and how many places need a decision. In the base: names of the groups that have changed it. */
export interface Versioned { version?: 'changed' | 'own' | null; conflicts?: number | null; versionsOf?: string[] | null }
export type Chapter = { slug: string; number: number; title: string; intro: Block[]; outro: Block[]; items: Item[] } & Versioned
export interface MapPicture { file: string; /** What players get. */ copy: string; /** One frame of a moving map. */ still: string | null; width: number; height: number }
export type PinSize = 'small' | 'medium' | 'large'
/** Places are parts of the map's width and height, from 0 to 1. */
export interface PinEdit { name: string; note: string; x: number; y: number; size: PinSize; color: string; article: string | null; /** The only group it is about. */ group: string | null; knownToAll: boolean }
export interface BookPin extends Versioned {
  id: string; name: string; x: number; y: number; size: PinSize; color: string; note: Block[]; /** The article it is about. */ anchor?: string | null; anchorName?: string | null
  /** For the DM. */ edit?: PinEdit | null; /** Ids of groups that can see it. */ knownBy?: string[] | null; /** Of those, the ones that get it at the next publish. */ waiting?: string[] | null
}
export interface BookMarker { group: string; name: string; x: number; y: number }
export interface BookMap extends Versioned {
  id: string; name: string; file: string; still?: string | null; width: number; height: number; pins: BookPin[]; markers: BookMarker[]
  knownToAll?: boolean; knownBy?: string[] | null; waiting?: string[] | null; picture?: MapPicture | null
}
/** An entry in one of the DM's books, without its text. Pages count from 0, as the file does. */
export interface RefName { id: string; name: string; kind: RefKind; page: number; start: string; aliases?: string[] | null }
/** `shareable`: players may open the entries that text they can see links to. */
export interface RefBook { id: string; name: string; pages: number; shareable: boolean; entries: RefName[] }
/** An entry from a shareable book, as players get it. `page` counts from 1. */
export interface SharedEntry { key: string; name: string; kind: RefKind; book: string; page: number; text: string; files: string[]; /** Part of the page's width it takes up. */ wide: number }
export interface OpenRule { edition: string; id: string; kind: string; name: string; about: string; text: string }
export interface RuleSharing { monsters: boolean; items: boolean }
export interface RefEntry { id: string; name: string; kind: RefKind; areas: Area[]; text: string }
export interface RefHit { book: string; entry: string; name: string; kind: RefKind; page: number; before: string; match: string; after: string }
export interface MapPreview { name: string; newMap: boolean; pins: BookPin[]; names: string[]; others: string[]; blocked: string[] }
export interface Book {
  maps: BookMap[]
  title: string; cover: string | null; reader: string; readers: NamedId[]; chapters: Chapter[]
  unplaced: NamedId[]; problems: string[]; recent: RecentItem[]; /** For players: what they can open. */ shared?: SharedEntry[] | null
  /** For players: rules something here opens, of a kind they can't look up themselves. */ rules?: OpenRule[] | null
}
export interface Article { id: string; name: string; type: string; knownToAll: boolean; groups: string[]; body: string; version: string; reference?: string | null; showReference: boolean }
export interface ChapterText { title: string; intro: string; outro: string; knownToAll: boolean; version: string }
export interface GroupPreview {
  id: string; name: string; link: string; articles: number; published: boolean
  added: string[]; changed: string[]; removed: string[]; gaps: string[]; blocked: string[]
  /** Book pages they would newly be pointed to, and entries they could newly open. */ sources: string[]; opens: string[]
  /** For a group with its own version: what only the base changed, and how many places need a decision. */ fromBase: string[]; conflicts: number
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
export interface Beat extends Versioned { id: string; name: string; place: NamedId | null; note: string | null; reveals: BeatReveal[]; progress: BeatProgress[] }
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

/** Says which world this page shows, so nothing from an old tab lands in another. */
const from = (): Record<string, string> => (world.id ? { 'X-World': world.id } : {})
function refused(status: number, message?: string): never {
  if (status === 421) world.moved = message ?? 'Another world is open. Reload this page.'
  throw new ApiError(message ?? `Error ${status}`, status)
}

async function call<T>(method: string, path: string, body?: unknown): Promise<T> {
  let r: Response
  try {
    r = await fetch('/api/' + path, {
      method,
      headers: body ? { 'Content-Type': 'application/json', ...from() } : from(),
      body: body ? JSON.stringify(body) : undefined,
    })
  } catch {
    throw new ApiError("Can't reach Genesis. Is its window still open?", 0)
  }
  if (!r.ok) refused(r.status, (await r.json().catch(() => null))?.message)
  return r.json()
}

/** Sends a file as it is. */
async function send(path: string, type: string, data: Blob) {
  let r: Response
  try { r = await fetch('/api/' + path, { method: 'PUT', headers: { 'Content-Type': type, ...from() }, body: data }) } catch { throw new ApiError("The file couldn't be sent. Is the Genesis window still open?", 0) }
  const said = await r.json().catch(() => null)
  if (!r.ok) refused(r.status, said?.message)
  return said
}

const of = (group?: string) => (group ? '?group=' + encodeURIComponent(group) : '')

type AllWorlds = { open: string; worlds: WorldInfo[] }

export const api = {
  worlds: () => call<AllWorlds>('GET', 'worlds'),
  /** Makes an empty one. It isn't open yet. */
  newWorld: (name: string) => call<{ id: string }>('POST', 'worlds', { name }),
  /** The one that's open. */
  renameWorld: (name: string) => call<AllWorlds>('PUT', 'worlds/name', { name }),
  usePlayerPage: (yes: boolean) => call<AllWorlds>('PUT', 'worlds/player-page', { yes }),
  openWorld: (id: string) => call<{ id: string }>('POST', 'worlds/open', { id }),
  /** Genesis starts again to open another world. Waits until it has. */
  async worldReady(id: string) {
    for (let n = 0; n < 100; n++) {
      await new Promise((r) => setTimeout(r, 150))
      try { const r = await fetch('/api/worlds'); if (r.ok && (await r.json()).open === id) return } catch { /* still starting */ }
    }
    throw new ApiError("The other world didn't open. Look in the Genesis window, then reload this page.", 0)
  },
  /** With a group, that group's version. Without one, the base. The same goes for the others here that take a group. */
  book: (group?: string) => call<Book>('GET', 'book' + of(group)),
  names: (group?: string) => call<NamedId[]>('GET', 'names' + of(group)),
  types: () => call<ArticleType[]>('GET', 'types'),
  addType: (name: string) => call<ArticleType[]>('POST', 'types', { name }),
  renameType: (name: string, to: string) => call<ArticleType[]>('PUT', 'types', { name, to }),
  /** `to` is what its articles become, if there are any. */
  removeType: (name: string, to?: string) => call<ArticleType[]>('POST', 'types/remove', { name, to }),
  article: (id: string, group?: string) => call<Article>('GET', 'articles/' + id + of(group)),
  /** `had` is who could see it when it was opened. */
  saveArticle: ({ groups, ...a }: Article, had: string[]) =>
    call<{ article: Article; filled: Replaced[]; published: boolean }>('PUT', 'articles/' + a.id, { ...a, reference: a.reference ?? '', show: groups.filter((g) => !had.includes(g)), hide: had.filter((g) => !groups.includes(g)) }),
  /** `knownToAll` is whether this group can see it. `send` puts it on their page now, without waiting for a publish. */
  saveTheirs: (group: string, { groups: _, ...a }: Article, send: boolean) =>
    call<{ article: Article; filled: Replaced[]; published: boolean }>('PUT', 'articles/' + a.id + of(group), { ...a, reference: a.reference ?? '', show: [], hide: [], send }),
  createArticle: (a: { name: string; type: string; after?: string; chapter?: string; knownToAll: boolean; groups: string[] }, group?: string) => call<Article>('POST', 'articles' + of(group), a),
  deleteEffects: (id: string, group?: string) => call<{ groups: DeleteEffect[]; version: string; own: boolean }>('GET', 'deleting/' + id + of(group)),
  groupPage: (group: string) => call<GroupView>('GET', `groups/${group}/page`),
  saveNotes: (group: string, text: string, version: string) => call<GroupView>('PUT', `groups/${group}/notes`, { text, version }),
  deleteArticle: (article: string, keep: string[], version: string) => call<{ done: boolean }>('POST', 'delete', { article, keep, version }),
  versions: () => call<VersionCount[]>('GET', 'versions'),
  changes: (group: string) => call<VersionChange[]>('GET', 'versions/' + group),
  settle: (group: string, s: VersionStep) => call<{ done: boolean }>('POST', `versions/${group}/settle`, s),
  backToBase: (group: string, s: VersionStep) => call<{ done: boolean }>('POST', `versions/${group}/back`, s),
  leaveOut: (group: string, s: VersionStep) => call<{ done: boolean }>('POST', `versions/${group}/leave-out`, s),
  moveToBase: (group: string, s: VersionStep) => call<{ done: boolean }>('POST', `versions/${group}/to-base`, s),
  keepOrphan: (group: string, s: VersionStep) => call<{ done: boolean }>('POST', `versions/${group}/keep`, s),
  chapter: (slug: string, group?: string) => call<ChapterText>('GET', 'chapters/' + slug + of(group)),
  saveChapter: (slug: string, c: ChapterText, group?: string) => call<{ chapter: ChapterText; filled: Replaced[] }>('PUT', 'chapters/' + slug + of(group), c),
  todos: () => call<Todo[]>('GET', 'todos'),
  fillTodos: (text: string, value: string, places: TodoPlace[]) =>
    call<FilledFile[]>('POST', 'todos/fill', { text, with: value, places: places.map(({ where, index, version }) => ({ where, index, version })) }),
  undoFill: (files: FilledFile[]) => call<{ done: boolean }>('POST', 'todos/undo', files),
  outline: (group?: string) => call<OutlineText>('GET', 'outline' + of(group)),
  publishPreview: () => call<Players>('GET', 'publish'),
  publish: () => call<{ folder: string; groups: GroupPreview[] }>('POST', 'publish', { yes: true }),
  site: () => call<SiteStatus>('GET', 'site'),
  sendSite: () => call<SiteStatus>('POST', 'site', { yes: true }),
  revealPreview: (group: string, items: RevealItem[]) => call<RevealPreview>('POST', 'reveal/preview', { group, items }),
  reveal: (group: string, items: RevealItem[]) => call<{ published: boolean }>('POST', 'reveal', { group, items }),
  takeBack: (group: string, items: RevealItem[]) => call<{ published: boolean }>('POST', 'reveal/undo', { group, items }),
  parts: (article: string, group?: string) => call<PartInfo[]>('GET', 'parts/' + article + of(group)),
  beats: (group?: string) => call<Beat[]>('GET', 'beats' + of(group)),
  addBeat: (b: BeatEdit, group?: string) => call<{ id: string }>('POST', 'beats' + of(group), b),
  saveBeat: (id: string, b: BeatEdit, group?: string) => call<{ id: string }>('PUT', 'beats/' + id + of(group), b),
  moveBeat: (id: string, to: number, group?: string) => call<{ id: string }>('POST', `beats/${id}/move${of(group)}`, { to }),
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
  /** Sends a picture or video as it is, and gets back the name it is kept under. */
  mapFile: async (data: Blob) => (await send('maps/files', 'application/x-genesis-map', data)).file as string,
  references: () => call<RefBook[]>('GET', 'references'),
  reference: (book: string, entry: string) => call<RefEntry>('GET', `references/${book}/entries/${entry}`),
  searchReferences: (q: string) => call<RefHit[]>('GET', 'references/search?q=' + encodeURIComponent(q)),
  referenceFile: async (data: Blob) => (await send('references/file', 'application/x-genesis-reference', data)).id as string,
  saveReference: (id: string, b: { name: string; pages: number; entries: Omit<RefEntry, 'id'>[] }) => call<{ id: string }>('PUT', 'references/' + id, { ...b, entries: b.entries.map(({ name, kind, areas, text }) => ({ id: '', name, kind, areas, text })) }),
  renameReference: (id: string, name: string) => call<{ id: string }>('PUT', `references/${id}/name`, { name }),
  shareReference: (id: string, yes: boolean) => call<{ published: boolean }>('PUT', `references/${id}/shareable`, { yes }),
  ruleSharing: () => call<RuleSharing>('GET', 'rules/sharing'),
  shareRules: (s: RuleSharing) => call<{ published: boolean }>('PUT', 'rules/sharing', s),
  undrawn: () => call<{ key: string; book: string; areas: Area[] }[]>('GET', 'references/undrawn'),
  keepPicture: (key: string, n: number, picture: Blob) => send(`references/pictures/${key}/${n}`, 'application/x-genesis-picture', picture),
  deleteReference: (id: string) => call<{ published: boolean }>('DELETE', 'references/' + id),
  saveRefEntry: (book: string, id: string | undefined, e: Omit<RefEntry, 'id'>) => call<{ id: string }>(id ? 'PUT' : 'POST', `references/${book}/entries${id ? '/' + id : ''}`, { id: id ?? '', ...e }),
  deleteRefEntry: (book: string, id: string) => call<{ id: string }>('DELETE', `references/${book}/entries/${id}`),
  saveMap: (id: string | undefined, m: { name: string; picture: MapPicture; knownToAll: boolean; show: string[]; hide: string[] }, group?: string) => call<{ id: string }>(id ? 'PUT' : 'POST', 'maps' + (id ? '/' + id : '') + of(group), m),
  savePin: (map: string, id: string | undefined, pin: PinEdit, show: string[], hide: string[], group?: string) => call<{ id: string }>(id ? 'PUT' : 'POST', `maps/${map}/pins${id ? '/' + id : ''}${of(group)}`, { pin, show, hide }),
  moveMarker: (map: string, group: string, at: { x: number; y: number } | null) => call<{ published: boolean }>('POST', `maps/${map}/marker`, { group, at }),
  mapPreview: (group: string, map: string, pin?: string) => call<MapPreview>('POST', 'maps/reveal/preview', { group, map, pin }),
  revealMap: (group: string, map: string, pin?: string) => call<{ published: boolean }>('POST', 'maps/reveal', { group, map, pin }),
  saveOutline: (o: OutlineText, group?: string) => call<OutlineText>('PUT', 'outline' + of(group), o),
}
