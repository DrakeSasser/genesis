import MarkdownIt from 'markdown-it'
import type { Block, Book } from './api'
import { marks, unsized } from './marks'

// html: false means anything typed as HTML is shown as text, so the output is safe to insert.
const md = new MarkdownIt({ html: false })
marks(md)

// A "# Line" inside an article is its subtitle. Real headings come from the outline.
md.renderer.rules.heading_open = (t, i) => (t[i].tag === 'h1' ? '<p class="deck">' : '<h6>')
md.renderer.rules.heading_close = (t, i) => (t[i].tag === 'h1' ? '</p>' : '</h6>')

const markers = (html: string) =>
  html
    .replace(/\{todo:?\s*(.*?)\}/gs, '<mark class="todo" role="button" tabindex="0" aria-description="To-do" data-tip="Fill in this to-do">$1</mark>')
    .replace(/\{gap: (.*?)\}/g, '<mark>$1</mark>')
    .replace(/\{missing: (.*?)\}/g, '<button type="button" class="missing" data-tip="No article yet. Click to start one">$1</button>')
    .replace(/\{check ([a-zA-Z ]+?)\s*(\d+)\}/g, '<b>DC $2 $1 check</b>')
    // For the DM. Then for players: the words, followed by the source or as a way to open it.
    .replace(/\{ref: (.*?)\|(.*?)\|(\w*)\}/g, (_, name: string, shown: string, theirs: string) => `<button type="button" class="ref" data-ref="${name.replace(/<[^>]*>/g, '')}" data-tip="Look it up in your books. Players ${theirs === 'open' ? 'can open it too' : theirs ? 'see which book it’s in' : 'only see these words'}">${shown}</button>`)
    .replace(/\{source: (.*?)\|(.*?)\|(\d+)\|(\w*)\}/g, (_, words: string, book: string, page: string, key: string) => key
      ? `<button type="button" class="ref" data-shared="${key}">${words || `See it in ${book}, PDF p. ${page}`}</button>`
      : words ? `${words} <small class="src">(${book}, PDF p. ${page})</small>` : `<span class="src">From ${book}, PDF p. ${page}</span>`)
    .replace(/\{rule: (.*?)\|(\d*)\|([a-z0-9-]*)\|(\w*)\}/g, (_, words: string, edition: string, id: string, theirs: string) => id
      ? `<button type="button" class="ref" data-rule="${edition}/${id}"${theirs ? ` data-tip="Look it up in the ${edition} rules. Players ${theirs === 'open' ? 'can open it too' : 'only see these words'}"` : ''}>${words}</button>`
      : `<span class="unruled" data-tip="Not found in the free rules. Players see plain words">${words}</span>`)
    .replace(/\{dm:?\s*(.*?)\}/gs, '<span class="dm-inline">$1</span>')

export const render = (text: string) => markers(md.render(text))
export const renderInline = (text: string) => markers(md.renderInline(text))

/** For short articles: the name leads into the first sentence instead of standing as a heading. */
export const renderRunIn = (text: string, name: string) =>
  render(text).replace(/^<p>/, `<p><strong class="rh">${md.utils.escapeHtml(name)}.</strong> `)

/** Lower case, without accents, apostrophes or punctuation, so "vashtal" finds Vash'tal. */
export const norm = (s: string) =>
  s.normalize('NFD').replace(/[\u0300-\u036f'’‘]/g, '').toLowerCase().replace(/[^a-z0-9]+/g, ' ').trim()

const plain = (blocks: Block[]) =>
  blocks
    .map((b) => (b.rows ? b.rows.map((r) => `${r.label} ${r.value}`).join(', ') : unsized(b.text)))
    .join(' ')
    .replace(/!\[.*?\]\(.*?\)/g, '')
    .replace(/\[([^\]]*)\]\(.*?\)/g, '$1')
    .replace(/(\+\+|~~)(?=\S)(.+?)(?<=\S)\1/g, '$2')
    .replace(/\{ref: .*?\|(.*?)\|\w*\}/g, '$1')
    .replace(/\{rule: (.*?)\|.*?\}/g, '$1')
    .replace(/\{source: (.*?)\|(.*?)\|(\d+)\|(\w*)\}/g, (_, words: string, book: string, page: string, key: string) => (key && words ? words : `${words} (${book}, PDF p. ${page})`))
    .replace(/\{\w+:?\s*(.*?)\}/gs, '$1')
    .replace(/[*_#]+/g, '')
    .replace(/\s+/g, ' ')
    .trim()

export interface Entry { anchor: string; name: string; text: string; n: string; t: string }

export const buildIndex = (book: Book): Entry[] => [
  ...book.chapters.flatMap((c) => [
    ...(['intro', 'outro'] as const).filter((w) => c[w].length).map((w) => entry(`${w}-${c.slug}`, `${c.title}, ${w}`, plain(c[w]))),
    ...c.items.filter((i) => !i.isGroup).map((i) => entry(i.anchor, i.name, plain([{ kind: 'stats', text: '', rows: i.facts }, ...i.blocks]))),
  ]),
  ...(book.maps ?? []).flatMap((m) => [entry(`map-${m.id}`, `${m.name}, map`, ''), ...m.pins.map((p) => entry(`pin-${p.id}`, `${p.name}, on ${m.name}`, plain(p.note)))]),
]

const entry = (anchor: string, name: string, text: string): Entry => ({ anchor, name, text, n: norm(name), t: norm(text) })

export function search(index: Entry[], query: string) {
  const q = norm(query)
  if (!q) return []
  const rank = (e: Entry) =>
    e.n === q ? 0 : (' ' + e.n).includes(' ' + q) ? 1 : e.n.includes(q) ? 2 : (' ' + e.t).includes(' ' + q) ? 3 : e.t.includes(q) ? 4 : 9
  return index
    .map((e) => ({ e, r: rank(e) }))
    .filter((x) => x.r < 9)
    .sort((a, b) => a.r - b.r)
    .slice(0, 12)
    .map(({ e }) => {
      const at = Math.max(0, e.text.toLowerCase().indexOf(query.trim().toLowerCase()) - 40)
      return { ...e, snippet: (at ? '… ' : '') + e.text.slice(at, at + 110) + (e.text.length > at + 110 ? '…' : '') }
    })
}
