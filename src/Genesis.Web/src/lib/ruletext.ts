import MarkdownIt from 'markdown-it'
import { rules, type Rule } from './rules.svelte'

// The rules' own text. Headings start at the second level, because the card's title is the first.
const md = new MarkdownIt({ html: false })
md.core.ruler.push('levels', (state) => {
  const heads = state.tokens.filter((t) => t.type === 'heading_open' || t.type === 'heading_close')
  const least = Math.min(...heads.map((t) => Number(t.tag[1])))
  for (const t of heads) t.tag = `h${Math.min(6, Number(t.tag[1]) - least + 2)}`
})
md.renderer.rules.table_open = () => '<div class="wide-table" role="group" aria-label="Table" tabindex="0"><table>'
md.renderer.rules.table_close = () => '</table></div>'

const conditions = 'Blinded|Charmed|Deafened|Exhaustion|Frightened|Grappled|Incapacitated|Invisible|Paralyzed|Petrified|Poisoned|Prone|Restrained|Stunned|Unconscious'
const open = (r: Rule, words: string) => `<button type="button" class="ref" data-rule="${r.edition}/${r.id}">${words}</button>`
const text = (html: string) => html.replace(/&amp;/g, '&').replace(/&#39;/g, "'").replace(/&quot;/g, '"')

/** An entry as HTML. Conditions, spells, items and creatures named in it can be opened. */
export function renderRule(rule: Rule, markdown: string) {
  const named = (words: string, kinds: string[]) => rules.find(text(words), rule.edition).find((r) => kinds.includes(r.kind) && r.id !== rule.id)
  let held = ''
  return md.render(markdown)
    .replace(/\{rule: (.*?)\|(.*?)\}/g, (_, words: string, id: string) => { const r = rules.at(rule.edition, id); return r ? open(r, words) : words })
    .replace(/<em>([^<]{3,60})<\/em>/g, (all, words: string) => { const r = named(words, ['spell', 'item']); return r ? open(r, all) : all })
    .replace(/<strong>([^<]{3,60})<\/strong>/g, (all, words: string) => { const r = named(words, ['monster']); return r ? open(r, all) : all })
    .replace(/<(\/?)(\w+)[^>]*>|[^<]+/g, (all, end: string | undefined, tag: string | undefined) => {
      if (tag) { if (/^(button|h\d)$/.test(tag)) held = end ? '' : tag; return all }
      if (held) return all
      return all.replace(new RegExp(`\\b(${conditions})\\b`, rule.edition === '2014' ? 'gi' : 'g'), (word) => { const r = rules.at(rule.edition, 'condition-' + word.toLowerCase()); return r && r.id !== rule.id ? open(r, word) : word })
    })
}
