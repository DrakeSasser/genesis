// Shared by the page and the comment service, so both agree on whether some text is still there.

import { unsized } from './marks'

/** Letters and numbers only, so spacing, punctuation and accents never matter. */
export const letters = (s: string) => s.normalize('NFKD').toLowerCase().replace(/[^\p{L}\p{N}]+/gu, '')

interface Row { label: string; value: string }
interface ArticleText { name: string; facts: Row[]; blocks: { text: string; rows?: Row[] | null }[] }

const plain = (markdown: string) =>
  unsized(markdown).replace(/\{(?:source|rule): ([^|}]*)[^}]*\}/g, '$1').replace(/!\[[^\]]*\]\([^)]*\)/g, '').replace(/\[([^\]]*)\]\([^)]*\)/g, '$1').replace(/^\s*(?:\d+\.|[-*+])\s+/gm, '')

/** Everything a reader sees in one article, in order. */
export const lettersOf = (a: ArticleText) => {
  const rows = (r?: Row[] | null) => (r ?? []).map((x) => `${x.label} ${plain(x.value)}`).join(' ')
  return letters([a.name, rows(a.facts), ...a.blocks.map((b) => `${plain(b.text)} ${rows(b.rows)}`)].join(' '))
}
