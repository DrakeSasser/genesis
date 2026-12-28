<script lang="ts">
  import type { Book } from './api'
  import Icon from './Icon.svelte'
  import { closed, layout, narrowest, paneStep, saveClosed, setLayout, standardLayout, toPercent, widest } from './layout.svelte'
  import { hold } from './place'
  import { tip } from './tip'

  interface Branch { anchor: string; name: string; inside: Branch[] }

  let { book }: { book: Book } = $props()
  let open = $state(matchMedia('(min-width: 961px)').matches)
  let said = $state('')
  let max = $state(widest())
  let nav: HTMLElement

  /** The book lists its items flat, each with a depth. Here they become sections inside sections. */
  const tree = $derived(book.chapters.map((c) => {
    const top: Branch = { anchor: `ch-${c.slug}`, name: `${c.number}. ${c.title}`, inside: [] }
    const path = [{ depth: -1, at: top }]
    for (const i of c.items) {
      while (path[path.length - 1].depth >= i.depth) path.pop()
      const at: Branch = { anchor: i.anchor, name: i.name, inside: [] }
      path[path.length - 1].at.inside.push(at)
      path.push({ depth: i.depth, at })
    }
    return top
  }))
  const sections = (list: Branch[]): Branch[] => list.flatMap((b) => (b.inside.length ? [b, ...sections(b.inside)] : []))

  function flip(b: Branch) {
    if (!closed.delete(b.anchor)) closed.add(b.anchor)
    saveClosed()
  }
  function all(expand: boolean) {
    open = true
    if (expand) closed.clear()
    else for (const s of sections(tree)) closed.add(s.anchor)
    saveClosed()
    said = expand ? 'All sections expanded' : 'All sections collapsed'
  }

  let drag: { offset: number; back: () => Promise<void> } | undefined
  function grab(e: PointerEvent & { currentTarget: HTMLElement }) {
    if (e.button) return
    e.currentTarget.setPointerCapture(e.pointerId)
    drag = { offset: e.clientX - nav.getBoundingClientRect().right, back: hold(true) }
  }
  function move(e: PointerEvent) {
    if (!drag) return
    setLayout({ pane: toPercent(e.clientX - drag.offset - nav.getBoundingClientRect().left) }, false)
    drag.back()
  }
  function drop() {
    if (drag) setLayout({})
    drag = undefined
  }
  function resize(pane: number) {
    const back = hold(true)
    setLayout({ pane })
    back()
  }
  function key(e: KeyboardEvent) {
    const now = Math.min(layout.pane, widest())
    const to = { ArrowLeft: now - paneStep, ArrowRight: now + paneStep, Home: narrowest, End: widest() }[e.key]
    if (to === undefined) return
    e.preventDefault()
    resize(to)
  }
</script>

<svelte:window onresize={() => (max = widest())} />

{#snippet branch(b: Branch, chapter: boolean)}
  <li>
    <div class={{ row: true, chapter }}>
      {#if b.inside.length}
        <button class="tog" aria-label="{b.name}, sections inside" aria-expanded={!closed.has(b.anchor)} aria-controls="in-{b.anchor}" onclick={() => flip(b)}
          {@attach tip(`${closed.has(b.anchor) ? 'Expand' : 'Collapse'} ${b.name}`)}><Icon name="chevron" /></button>
      {/if}
      <a href="#{b.anchor}">{b.name}</a>
    </div>
    {#if b.inside.length}<ul id="in-{b.anchor}" hidden={closed.has(b.anchor)}>{#each b.inside as x (x.anchor)}{@render branch(x, false)}{/each}</ul>{/if}
  </li>
{/snippet}

<nav id="contents" aria-label="Contents" bind:this={nav}>
  <div class="top">
    <button class="head" aria-expanded={open} aria-controls="contents-list" onclick={() => (open = !open)} {@attach tip(open ? 'Collapse the contents list' : 'Expand the contents list')}><Icon name="chevron" />Contents</button>
    <button class="tog" aria-label="Expand all sections" onclick={() => all(true)} {@attach tip('Expand all sections')}><Icon name="expand" /></button>
    <button class="tog" aria-label="Collapse all sections" onclick={() => all(false)} {@attach tip('Collapse all sections')}><Icon name="collapse" /></button>
    <span class="sr" role="status">{said}</span>
  </div>
  <ol id="contents-list" hidden={!open}>{#each tree as c (c.anchor)}{@render branch(c, true)}{/each}</ol>
</nav>

<!-- A separator that can take focus is a control (the ARIA "window splitter"), which Svelte's check doesn't know about. -->
<!-- svelte-ignore a11y_no_noninteractive_tabindex, a11y_no_noninteractive_element_interactions -->
<div class="split" role="separator" aria-orientation="vertical" aria-label="Contents width" aria-controls="contents" tabindex="0"
  aria-valuemin={narrowest} aria-valuemax={max} aria-valuenow={Math.min(layout.pane, max)} aria-valuetext="{Math.min(layout.pane, max)}%"
  onpointerdown={grab} onpointermove={move} onpointerup={drop} onpointercancel={drop} onkeydown={key} ondblclick={() => resize(standardLayout.pane)}
  {@attach tip('Drag to resize, or use the arrow keys. Double-click to reset.')}><span></span></div>
