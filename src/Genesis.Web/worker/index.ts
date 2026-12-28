// The comment service. It runs on Cloudflare beside the player pages, which stay plain files and work without it.
// Everything a player may not see is left out here, before anything is sent. The page is never trusted to hide it.
import { letters, lettersOf } from '../src/lib/quote'

/** Filled in by Genesis on each upload. Not a public file. Articles: the name a group's page uses, to Genesis's own id. */
declare const __GENESIS_SITE__: { dm: string; groups: Record<string, { key: string; articles: Record<string, string> }> }
const SITE = __GENESIS_SITE__

interface Statement { bind(...v: unknown[]): Statement; run(): Promise<unknown>; first<T>(): Promise<T | null>; all<T>(): Promise<{ results: T[] }> }
interface Env { DB: { prepare(sql: string): Statement; batch(s: Statement[]): Promise<unknown> }; ASSETS: { fetch(r: URL): Promise<Response> } }

interface Thread { id: string; grp: string | null; article: string; quote: string; nth: number; audience: 'everyone' | 'dm'; browser: string | null; resolved: number | null; created: number }
interface Note { id: string; thread: string; grp: string | null; dm: number; name: string; text: string; browser: string | null; created: number }

class Refused extends Error { constructor(readonly status: number, message: string) { super(message) } }

let ready: Promise<unknown> | undefined
const setUp = (env: Env) => (ready ??= env.DB.batch([
  env.DB.prepare('CREATE TABLE IF NOT EXISTS threads (id TEXT PRIMARY KEY, grp TEXT, article TEXT NOT NULL, quote TEXT NOT NULL, nth INTEGER NOT NULL, audience TEXT NOT NULL, browser TEXT, resolved INTEGER, created INTEGER NOT NULL)'),
  env.DB.prepare('CREATE TABLE IF NOT EXISTS notes (id TEXT PRIMARY KEY, thread TEXT NOT NULL, grp TEXT, dm INTEGER NOT NULL, name TEXT NOT NULL, text TEXT NOT NULL, browser TEXT, created INTEGER NOT NULL)'),
  env.DB.prepare('CREATE INDEX IF NOT EXISTS notes_thread ON notes (thread)'),
  env.DB.prepare('CREATE INDEX IF NOT EXISTS notes_recent ON notes (grp, created)'),
]).catch((e) => { ready = undefined; throw e }))

const hash = async (s: string) => [...new Uint8Array(await crypto.subtle.digest('SHA-256', new TextEncoder().encode(s)))].map((b) => b.toString(16).padStart(2, '0')).join('')

/** What each group can read, by anchor. The pages can't change without a new upload, which starts this program afresh. */
const books = new Map<string, Promise<Map<string, string>>>()
function readable(env: Env, link: string, here: URL) {
  let b = books.get(link)
  if (!b) {
    b = env.ASSETS.fetch(new URL(`/${link}/book.json`, here)).then(async (r) => {
      if (!r.ok) throw new Refused(404, 'This page no longer exists.')
      const book = (await r.json()) as { chapters: { items: { anchor: string; isGroup: boolean; name: string; facts: []; blocks: [] }[] }[] }
      return new Map(book.chapters.flatMap((c) => c.items).filter((i) => !i.isGroup).map((i) => [i.anchor, lettersOf(i)]))
    })
    b.catch(() => books.delete(link))
    books.set(link, b)
  }
  return b
}

function text(v: unknown, most: number, what: string, least = 1) {
  const s = typeof v === 'string' ? v.trim() : ''
  if (s.length < least) throw new Refused(400, `${what} is empty.`)
  if (s.length > most) throw new Refused(400, `${what} is too long. The most is ${most} characters.`)
  return s
}

const threadRow = (env: Env, t: Thread) => env.DB.prepare('INSERT INTO threads VALUES (?,?,?,?,?,?,?,?,?)').bind(t.id, t.grp, t.article, t.quote, t.nth, t.audience, t.browser, t.resolved, t.created)
const noteRow = (env: Env, n: Note) => env.DB.prepare('INSERT INTO notes VALUES (?,?,?,?,?,?,?,?)').bind(n.id, n.thread, n.grp, n.dm, n.name, n.text, n.browser, n.created)

async function player(env: Env, request: Request, url: URL, link: string, rest: string[]) {
  const group = Object.hasOwn(SITE.groups, link) ? SITE.groups[link] : undefined
  if (!group) throw new Refused(404, 'This link no longer works. Ask your DM for a new one.')
  const token = request.headers.get('X-Browser') ?? ''
  const browser = token.length >= 16 && token.length <= 100 ? await hash(token) : null
  const book = await readable(env, link, url)

  /** Everyone's threads and the DM's own, but a DM-only one only in the browser that wrote it. */
  const mayRead = (t: Thread) => (t.audience === 'everyone' ? t.grp === null || t.grp === group.key : t.grp === group.key && browser !== null && t.browser === browser)
  const anchors = new Map(Object.entries(group.articles).map(([anchor, id]) => [id, anchor]))
  const seen = (t: Thread) => { const a = anchors.get(t.article); const has = a !== undefined ? book.get(a) : undefined; return has === undefined ? undefined : !t.quote || has.includes(letters(t.quote)) }

  async function find(id: string) {
    const t = await env.DB.prepare('SELECT * FROM threads WHERE id = ?').bind(id).first<Thread>()
    if (!t || !mayRead(t) || seen(t) === undefined || (t.grp === null && !seen(t))) throw new Refused(404, 'That comment no longer exists.')
    return t
  }

  if (request.method === 'GET' && !rest.length) {
    const threads = (await env.DB.prepare("SELECT * FROM threads WHERE grp = ?1 OR (grp IS NULL AND audience = 'everyone') ORDER BY created").bind(group.key).all<Thread>()).results
    const notes = (await env.DB.prepare('SELECT * FROM notes WHERE grp = ?1 OR grp IS NULL ORDER BY created').bind(group.key).all<Note>()).results
    return threads.flatMap((t) => {
      const there = seen(t)
      // The DM's comments only go to groups that can read the text. The group's own stay, without the words that have gone.
      if (!mayRead(t) || there === undefined || (!there && t.grp === null)) return []
      return [{
        id: t.id, article: anchors.get(t.article), quote: there ? t.quote : '', nth: t.nth, changed: !there, audience: t.audience, resolved: t.resolved !== null, canResolve: t.grp !== null,
        notes: notes.filter((n) => n.thread === t.id).map((n) => ({ id: n.id, name: n.name, dm: n.dm === 1, mine: browser !== null && n.browser === browser, text: n.text, when: n.created })),
      }]
    })
  }

  if (request.method !== 'POST') throw new Refused(405, 'Not allowed.')
  if (!browser) throw new Refused(400, 'This browser could not be recognized. Reload the page.')
  const body = (await request.json().catch(() => ({}))) as Record<string, unknown>

  if (rest[0] === 'resolve') {
    const t = await find(String(body.thread))
    if (t.grp === null) throw new Refused(403, 'Only the DM can resolve this one.')
    await env.DB.prepare('UPDATE threads SET resolved = ? WHERE id = ?').bind(body.resolved ? Date.now() : null, t.id).run()
    return { done: true }
  }
  if (rest[0] === 'delete') {
    const n = await env.DB.prepare('SELECT * FROM notes WHERE id = ? AND grp = ? AND browser = ?').bind(String(body.note), group.key, browser).first<Note>()
    if (!n) throw new Refused(404, 'You can only delete your own comments.')
    await remove(env, n)
    return { done: true }
  }

  const now = Date.now()
  const recent = await env.DB.prepare('SELECT count(*) AS n, sum(browser = ?) AS mine FROM notes WHERE grp = ? AND created > ?').bind(browser, group.key, now - 60_000).first<{ n: number; mine: number | null }>()
  if ((recent?.mine ?? 0) >= 10 || (recent?.n ?? 0) >= 60) throw new Refused(429, 'That was a lot of comments at once. Wait a minute and try again.')
  const note = (thread: string): Note => ({ id: crypto.randomUUID(), thread, grp: group.key, dm: 0, name: text(body.name, 40, 'Your name'), text: text(body.text, 2000, 'The comment'), browser, created: now })

  if (rest[0] === 'reply') {
    const t = await find(String(body.thread))
    await noteRow(env, note(t.id)).run()
    return { id: t.id }
  }
  if (rest.length) throw new Refused(404, 'Not found.')
  const anchor = String(body.article)
  const article = Object.hasOwn(group.articles, anchor) ? group.articles[anchor] : undefined
  const quote = text(body.quote ?? '', 500, 'The text you picked', 0)
  if (!article || !book.get(anchor)?.includes(letters(quote))) throw new Refused(409, 'That text has changed. Reload the page and try again.')
  const t: Thread = { id: crypto.randomUUID(), grp: group.key, article, quote, nth: Math.max(0, Math.min(999, Number(body.nth) || 0)), audience: body.audience === 'everyone' ? 'everyone' : 'dm', browser, resolved: null, created: now }
  await env.DB.batch([threadRow(env, t), noteRow(env, note(t.id))])
  return { id: t.id }
}

/** Deleting a thread's only comment deletes the thread. Otherwise the replies stay, under an empty one. */
async function remove(env: Env, n: Note) {
  const all = (await env.DB.prepare('SELECT * FROM notes WHERE thread = ? ORDER BY created, id').bind(n.thread).all<Note>()).results
  if (all.every((x) => x.id === n.id || !x.text)) await env.DB.batch([env.DB.prepare('DELETE FROM notes WHERE thread = ?').bind(n.thread), env.DB.prepare('DELETE FROM threads WHERE id = ?').bind(n.thread)])
  else if (all[0].id === n.id) await env.DB.prepare("UPDATE notes SET text = '' WHERE id = ?").bind(n.id).run()
  else await env.DB.prepare('DELETE FROM notes WHERE id = ?').bind(n.id).run()
}

/** For Genesis itself, on the DM's computer. */
async function dungeonMaster(env: Env, request: Request, rest: string[]) {
  const key = /^Bearer (.{20,100})$/.exec(request.headers.get('Authorization') ?? '')?.[1]
  if (!key || (await hash(key)) !== SITE.dm) throw new Refused(401, 'Wrong key.')
  if (request.method === 'GET') {
    const threads = (await env.DB.prepare('SELECT id, grp, article, quote, nth, audience, resolved, created FROM threads ORDER BY created').all()).results
    const notes = (await env.DB.prepare('SELECT id, thread, grp, dm, name, text, created FROM notes ORDER BY created').all()).results
    return { threads, notes }
  }
  const body = (await request.json().catch(() => ({}))) as Record<string, unknown>
  const now = Date.now()
  const note = (thread: string): Note => ({ id: crypto.randomUUID(), thread, grp: null, dm: 1, name: 'DM', text: text(body.text, 2000, 'The comment'), browser: null, created: now })
  const thread = String(body.thread)
  switch (rest[0]) {
    case 'thread': {
      const t: Thread = { id: crypto.randomUUID(), grp: null, article: text(body.article, 300, 'The article'), quote: text(body.quote ?? '', 500, 'The text you picked', 0), nth: Number(body.nth) || 0, audience: 'everyone', browser: null, resolved: null, created: now }
      await env.DB.batch([threadRow(env, t), noteRow(env, note(t.id))])
      return { id: t.id }
    }
    case 'reply':
      if (!(await env.DB.prepare('SELECT id FROM threads WHERE id = ?').bind(thread).first())) throw new Refused(404, 'That comment no longer exists.')
      await noteRow(env, note(thread)).run()
      return { id: thread }
    case 'resolve':
      await env.DB.prepare('UPDATE threads SET resolved = ? WHERE id = ?').bind(body.resolved ? now : null, thread).run()
      return { id: thread }
    case 'delete': {
      const n = body.note ? await env.DB.prepare('SELECT * FROM notes WHERE id = ?').bind(String(body.note)).first<Note>() : null
      if (n) await remove(env, n)
      else await env.DB.batch([env.DB.prepare('DELETE FROM notes WHERE thread = ?').bind(thread), env.DB.prepare('DELETE FROM threads WHERE id = ?').bind(thread)])
      return { id: thread }
    }
  }
  throw new Refused(404, 'Not found.')
}

export default {
  async fetch(request: Request, env: Env) {
    const url = new URL(request.url)
    const [api, who, ...rest] = url.pathname.split('/').filter(Boolean)
    if (api !== 'api') return env.ASSETS.fetch(url)
    const answer = (body: unknown, status = 200) => Response.json(body, { status, headers: { 'Cache-Control': 'no-store', 'X-Content-Type-Options': 'nosniff', 'X-Robots-Tag': 'noindex' } })
    try {
      // A JSON body can't be sent here by another website without asking first, and this never says yes.
      if (request.method === 'POST' && !request.headers.get('Content-Type')?.startsWith('application/json')) throw new Refused(415, 'Not allowed.')
      if (Number(request.headers.get('Content-Length') ?? 0) > 20_000) throw new Refused(413, 'That is too long.')
      await setUp(env)
      if (who === 'dm') return answer(await dungeonMaster(env, request, rest))
      if (who === 'g' && rest[0] && rest[1] === 'comments') return answer(await player(env, request, url, rest[0], rest.slice(2)))
      throw new Refused(404, 'Not found.')
    } catch (e) {
      if (e instanceof Refused) return answer({ message: e.message }, e.status)
      console.error(e)
      return answer({ message: "Comments aren't working right now. Try again in a minute." }, 500)
    }
  },
}
