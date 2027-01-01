<script lang="ts">
  import { lines, linkAt, resize, style, webLink, type Edit, type Style, type WebLink } from './format'
  import { norm } from './markdown'
  import type { Size } from './marks'
  import { aboutRule, ruleLink, rules } from './rules.svelte'

  let { value = $bindable(), names, refs = [], label, rows = 12, plain = false, onlink }: { value: string; names: string[]; /** Names of entries in the DM's books, offered after "ref:". */ refs?: string[]; label: string; rows?: number; /** Its text isn't an article's, so it can't be formatted. */ plain?: boolean; /** Ctrl+K, if there's somewhere to type an address. */ onlink?: () => void } = $props()
  let box: HTMLTextAreaElement
  let hits = $state<{ put: string; name: string; about?: string }[]>([])
  let at = $state(0)

  // execCommand is old, but it is the only way to change a textarea and keep Ctrl+Z working.
  function put(start: number, end: number, text: string, selectFrom?: number, selectTo?: number) {
    box.focus()
    box.setSelectionRange(start, end)
    if (!document.execCommand('insertText', false, text)) {
      box.setRangeText(text, start, end, 'end')
      value = box.value
    }
    if (selectFrom !== undefined) box.setSelectionRange(selectFrom, selectTo ?? selectFrom)
  }

  const apply = (e?: Edit) => { if (e) put(e.from, e.to, e.text, e.start, e.end); else box.focus() }
  /** Turns a style on or off for the selected words, or for the word the cursor is in. */
  export const dress = (kind: Style) => apply(style(value, box.selectionStart, box.selectionEnd, kind))
  export const size = (to?: Size) => apply(resize(value, box.selectionStart, box.selectionEnd, to))
  export const list = (kind: 'bullets' | 'numbers' | 'heading') => apply(lines(value, box.selectionStart, box.selectionEnd, kind))
  export const webLinkHere = () => linkAt(value, box.selectionStart, box.selectionEnd)
  export const putWebLink = (at: WebLink, words: string, to: string) => apply(webLink(at, words, to))
  export const focus = () => box.focus()

  /** Puts the selected words in a block of their own, splitting the paragraph if needed. */
  export function block(kind: 'dm' | 'hook' | 'read-aloud') {
    let [s, e] = [box.selectionStart, box.selectionEnd]
    while (s < e && /\s/.test(value[s])) s++
    while (e > s && /\s/.test(value[e - 1])) e--
    const text = value.slice(s, e)
    let from = s, to = e
    while (from > 0 && /\s/.test(value[from - 1])) from--
    while (to < value.length && /\s/.test(value[to])) to++
    const open = (from ? '\n\n' : '') + `:::${kind}\n`
    put(from, to, `${open}${text}\n:::${to < value.length ? '\n\n' : '\n'}`, from + open.length, from + open.length + text.length)
  }

  /** Removes the ::: lines around the cursor, so the text is no longer in a block. */
  export function unblock() {
    const lines = value.split('\n')
    const line = value.slice(0, box.selectionStart).split('\n').length - 1
    let a = line
    while (a >= 0 && !/^\s*:::/.test(lines[a])) a--
    if (a >= 0 && /^\s*:::\s*$/.test(lines[a]) && a === line) { a--; while (a >= 0 && !/^\s*:::/.test(lines[a])) a-- }
    if (a < 0 || /^\s*:::\s*$/.test(lines[a])) return false
    let z = a + 1
    while (z < lines.length && !/^\s*:::\s*$/.test(lines[z])) z++
    const start = lines.slice(0, a).join('\n').length + (a ? 1 : 0)
    const end = lines.slice(0, z + 1).join('\n').length
    const inner = lines.slice(a + 1, z).join('\n')
    put(start, end, inner, start, start + inner.length)
    return true
  }

  export function mark(before: string, after: string) {
    const [s, e] = [box.selectionStart, box.selectionEnd]
    const text = value.slice(s, e)
    put(s, e, before + text + after, s + before.length, s + before.length + text.length)
    suggest()
  }

  function suggest() {
    const m = /\[\[([^\]|\n]*)$/.exec(value.slice(0, box.selectionStart))
    const book = m && /^ref:(.*)$/i.exec(m[1])
    if (book) {
      const words = norm(book[1]).split(' ').filter(Boolean)
      hits = words.length ? refs.filter((n) => words.every((w) => (' ' + norm(n)).includes(' ' + w))).sort((a, b) => a.length - b.length).slice(0, 7).map((n) => ({ put: 'ref:' + n, name: n })) : []
      at = 0
      return
    }
    if (m && ruleLink.test(m[1])) {
      const kind = m[1].slice(0, m[1].indexOf(':')).toLowerCase()
      hits = rules.search(m[1].slice(kind.length + 1).replace(/@.*/, ''), undefined, 60).filter((r) => kind === 'rule' || r.kind === kind).slice(0, 7).map((r) => ({ put: rules.link(r), name: r.name, about: aboutRule(r) }))
      at = 0
      return
    }
    const q = m ? norm(m[1]) : ''
    hits = m ? names.filter((n) => norm(n).includes(q)).sort((a, b) => Number(!norm(a).startsWith(q)) - Number(!norm(b).startsWith(q))).slice(0, 7).map((n) => ({ put: n, name: n })) : []
    at = 0
  }

  function choose(name: string) {
    const start = value.slice(0, box.selectionStart).lastIndexOf('[[') + 2
    const closed = value.startsWith(']]', box.selectionEnd)
    put(start, box.selectionEnd, name + (closed ? '' : ']]'))
    if (closed) box.setSelectionRange(box.selectionStart + 2, box.selectionStart + 2)
    hits = []
  }

  const keys: Record<string, Style> = { b: 'bold', i: 'italic', u: 'underline' }
  function key(e: KeyboardEvent) {
    if (!plain && (e.ctrlKey || e.metaKey) && !e.altKey && !e.shiftKey) {
      const k = e.key.toLowerCase()
      if (keys[k]) { e.preventDefault(); dress(keys[k]); return }
      if (k === 'k' && onlink) { e.preventDefault(); onlink(); return }
    }
    if (!hits.length) return
    if (e.key === 'ArrowDown') at = (at + 1) % hits.length
    else if (e.key === 'ArrowUp') at = (at + hits.length - 1) % hits.length
    else if (e.key === 'Enter' || e.key === 'Tab') choose(hits[at].put)
    else if (e.key === 'Escape') { hits = []; e.stopPropagation() }
    else return
    e.preventDefault()
  }
</script>

<div class="box">
  <textarea bind:this={box} bind:value {rows} aria-label={label} spellcheck="true" oninput={suggest} onkeydown={key} onblur={() => setTimeout(() => { if (document.activeElement !== box) hits = [] }, 150)}></textarea>
  {#if hits.length}
    <ul class="suggest" aria-label="Articles to link">
      {#each hits as h, i (h.put)}<li><button type="button" class={{ on: i === at }} onmousedown={(e) => { e.preventDefault(); choose(h.put) }}>{h.name}{#if h.about}{" "}<small>{h.about}</small>{/if}</button></li>{/each}
    </ul>
  {/if}
</div>
