<script lang="ts">
  import { onMount, tick } from 'svelte'
  import { locate, selected, type Comments, type Target } from './comments.svelte'
  import Icon from './Icon.svelte'

  // Draws comments over the book: the highlights, and the button that appears when text is selected.
  // The highlights are painted by the browser, so the article's own text is never touched.
  let { comments, book, start, openThread }: {
    comments: Comments; /** Changes when the text does. */ book: unknown; start: (t: Target) => void; openThread: (id: string) => void
  } = $props()

  let pick = $state.raw<(Target & { box: DOMRect }) | undefined>()
  let timer = 0
  let pressing = false // a tap on the button can clear the selection before it counts as a click
  const main = () => document.querySelector('main:not([hidden])')

  $effect(() => {
    void book
    const threads = comments.threads
    let on = true
    tick().then(() => { if (on) comments.found = locate(threads.filter((t) => !t.resolved)) })
    return () => { on = false }
  })
  $effect(() => {
    if (!('highlights' in CSS)) return // an older browser: the count beside the article still shows
    const all = [...comments.found]
    CSS.highlights.set('comment', new Highlight(...all.map(([, r]) => r)))
    CSS.highlights.set('comment-now', new Highlight(...all.filter(([id]) => id === comments.active).map(([, r]) => r)))
    return () => { CSS.highlights.delete('comment'); CSS.highlights.delete('comment-now') }
  })

  function look() {
    clearTimeout(timer)
    timer = window.setTimeout(() => { if (pressing) return; const m = main(); pick = m ? selected(m) : undefined }, 120)
  }
  /** A click on highlighted words opens their comment. */
  function clicked(e: MouseEvent) {
    const t = e.target as Element
    if (!t.closest?.('main article') || t.closest('a, button, [role=button]') || !getSelection()?.isCollapsed) return
    const doc = document as Document & { caretPositionFromPoint?: (x: number, y: number) => { offsetNode: Node; offset: number } | null; caretRangeFromPoint?: (x: number, y: number) => Range | null }
    const p = doc.caretPositionFromPoint?.(e.clientX, e.clientY)
    const r = p ? undefined : doc.caretRangeFromPoint?.(e.clientX, e.clientY)
    const [node, offset] = p ? [p.offsetNode, p.offset] : r ? [r.startContainer, r.startOffset] : []
    if (!node) return
    // The smallest one wins when comments overlap.
    const hit = [...comments.found].filter(([, x]) => x.isPointInRange(node, offset!)).sort((a, b) => a[1].toString().length - b[1].toString().length)[0]
    if (hit) openThread(hit[0])
  }
  function press(e: PointerEvent) {
    e.preventDefault()
    pressing = true
    setTimeout(() => { pressing = false; if (pick) look() }, 700)
  }
  function go() {
    if (!pick) return
    const { box: _, ...target } = pick
    pick = undefined
    getSelection()?.removeAllRanges()
    start(target)
  }
  onMount(() => () => clearTimeout(timer))
</script>

<svelte:document onselectionchange={look} onclick={clicked} />
<svelte:window onscroll={() => { if (pick) look() }} onresize={() => (pick = undefined)} />

{#if pick}
  <button type="button" class="pick-text" style:left="{Math.max(8, Math.min(pick.box.right - 60, innerWidth - 140))}px" style:top="{Math.min(pick.box.bottom + 10, innerHeight - 56)}px"
    onpointerdown={press} onclick={go}><Icon name="comment" />Comment</button>
{/if}
