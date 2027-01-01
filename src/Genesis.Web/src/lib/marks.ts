// Underline, text size and web links: what articles can have on top of Markdown. Also used by the comment service, so nothing here needs a page.
import type MarkdownItClass from 'markdown-it'

type MarkdownIt = InstanceType<typeof MarkdownItClass>

/** Medium is the size everything else is, so it has no marking. */
export const sizes = ['S', 'L', 'XL'] as const
export type Size = (typeof sizes)[number]

/** Takes the sizes out and leaves the words. Their letters would otherwise count as part of the text. */
export const unsized = (text: string) => text.replace(/==(?:S|L|XL): ([\s\S]*?)==/g, '$1')

/** Teaches Markdown `++underline++` and `==L: large words==`. Sizes are relative, so they grow with the reader's own text size. */
export function marks(md: MarkdownIt) {
  const between = (name: string, tag: string, read: RegExp, attrs: (m: RegExpExecArray) => [string, string][], close: string) =>
    md.inline.ruler.before('emphasis', name, (state, silent) => {
      const open = read.exec(state.src.slice(state.pos, state.posMax))
      if (!open) return false
      // "C++, D++" is not underlined.
      if (/\w/.test(state.src[state.pos - 1] ?? '') && /[^\p{L}\p{N}*_=~[{]/u.test(state.src[state.pos + open[0].length] ?? '')) return false
      const start = state.pos + open[0].length
      const end = state.src.indexOf(close, start)
      if (end <= start || end + close.length > state.posMax || /\s/.test(state.src[end - 1]) && close === '++') return false
      if (!silent) {
        const max = state.posMax
        state.push(`${name}_open`, tag, 1).attrs = attrs(open)
        state.pos = start
        state.posMax = end
        state.md.inline.tokenize(state)
        state.push(`${name}_close`, tag, -1)
        state.posMax = max
      }
      state.pos = end + close.length
      return true
    })
  between('underline', 'u', /^\+\+(?=[^\s+])/, () => [], '++')
  between('size', 'span', /^==(S|L|XL): /, (m) => [['class', `size-${m[1].toLowerCase()}`]], '==')

  const plain = md.renderer.rules.link_open ?? ((t, i, o, _, self) => self.renderToken(t, i, o))
  md.renderer.rules.link_open = (t, i, o, env, self) => {
    const to = String(t[i].attrGet('href') ?? '')
    if (/^(https?|mailto):/i.test(to)) {
      t[i].attrSet('class', 'web')
      t[i].attrSet('target', '_blank')
      t[i].attrSet('rel', 'noopener noreferrer')
      t[i].attrSet('title', `Opens ${to.replace(/^https?:\/\/(www\.)?|^mailto:/, '').replace(/\/$/, '')} in a new tab`)
    }
    return plain(t, i, o, env, self)
  }
}
