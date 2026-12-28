<script lang="ts">
  import { onMount, untrack } from 'svelte'
  import { api, type RefBook } from './api'
  import { wordsIn } from './bookfile'
  import type { Area, RefKind } from './findentries'
  import PagePart from './PagePart.svelte'
  import { kindName, pageOf, type RefAt } from './refs.svelte'
  import Window from './Window.svelte'

  let { book, at, saved, close }: { book: RefBook; /** Undefined to add one. */ at?: RefAt; saved: () => Promise<void>; close: () => void } = $props()

  let name = $state(untrack(() => at?.entry.name ?? ''))
  let kind = $state<RefKind>(untrack(() => at?.entry.kind ?? 'item'))
  let areas = $state.raw<Area[]>([])
  let text = ''
  let page = $state(untrack(() => at?.entry.page ?? Math.max(0, book.offset)))
  let marking = $state(untrack(() => !at))
  let error = $state('')
  let busy = $state(false)
  let paper = $state<HTMLElement>()
  let from: { x: number; y: number } | undefined

  onMount(async () => {
    if (!at) return
    try { const e = await api.reference(book.id, at.entry.id); areas = e.areas; text = e.text } catch (e) { error = (e as Error).message }
  })
  const mark = (a: Omit<Area, 'page'>) => (areas = [{ page, ...a }])
  const point = (e: PointerEvent) => { const r = paper!.querySelector('canvas')!.getBoundingClientRect(); return { x: Math.min(1, Math.max(0, (e.clientX - r.left) / r.width)), y: Math.min(1, Math.max(0, (e.clientY - r.top) / r.height)) } }
  function down(e: PointerEvent) { if (e.button) return; e.preventDefault(); paper!.setPointerCapture(e.pointerId); from = point(e) }
  function drag(e: PointerEvent) {
    if (!from) return
    const to = point(e)
    mark({ x: Math.min(from.x, to.x), y: Math.min(from.y, to.y), w: Math.abs(to.x - from.x), h: Math.abs(to.y - from.y) })
  }
  function up() { from = undefined; if (areas[0] && (areas[0].w < 0.02 || areas[0].h < 0.01)) areas = [] }

  async function save(e: SubmitEvent) {
    e.preventDefault()
    if (busy) return
    if (!areas.length) { error = 'Mark which part of the page it is on.'; return }
    busy = true; error = ''
    try {
      if (marking) text = await wordsIn(book.id, areas[0])
      await api.saveRefEntry(book.id, at?.entry.id, { name, kind, areas, text })
      await saved()
    } catch (x) { error = (x as Error).message; busy = false }
  }
  async function remove() {
    if (!confirm(`Remove ${at!.entry.name} from the list? The book itself isn't changed.`)) return
    busy = true
    try { await api.deleteRefEntry(book.id, at!.entry.id); await saved() } catch (x) { error = (x as Error).message; busy = false }
  }
  const id = $props.id()
  const shown = $derived(areas.filter((a) => a.page === page))
</script>

<Window title={at ? 'Fix an entry' : 'Add an entry'} kind="refcard" {close}>
  {#if error}<div class="error" role="alert">{error}</div>{/if}
  <form id="{id}-f" class="refform" onsubmit={save}>
    <p class="help">In {book.name}</p>
    <div class="fields">
      <label class="wide">Name<input data-first bind:value={name} maxlength="160" autocomplete="off" required /></label>
      <label>Kind<select bind:value={kind}>{#each Object.entries(kindName) as [k, n] (k)}<option value={k}>{n}</option>{/each}</select></label>
      {#if marking}<label>Page<input type="number" min={1 - book.offset} max={book.pages - book.offset} value={page + 1 - book.offset} onchange={(e) => { const p = Number(e.currentTarget.value) - 1 + book.offset; if (Number.isInteger(p) && p >= 0 && p < book.pages) { page = p; areas = [] } }} /></label>{/if}
    </div>
    {#if at && !marking}<p>It covers {areas.length} {areas.length === 1 ? 'part' : 'parts'} of the book, starting on {pageOf(book, at.entry.page)}. <button type="button" class="text" onclick={() => { marking = true; areas = [] }}>Mark it out again</button></p>
    {:else}
      <div><p><b>Drag over the part you want,</b> or choose:</p>
        <div class="seg">
          <button type="button" class="quiet" onclick={() => mark({ x: 0, y: 0, w: 1, h: 1 })}>Whole page</button>
          <button type="button" class="quiet" onclick={() => mark({ x: 0, y: 0, w: 0.5, h: 1 })}>Left column</button>
          <button type="button" class="quiet" onclick={() => mark({ x: 0.5, y: 0, w: 0.5, h: 1 })}>Right column</button>
        </div></div>
      <!-- The buttons above do the same without dragging. -->
      <!-- svelte-ignore a11y_no_static_element_interactions -->
      <div class="paper" bind:this={paper} onpointerdown={down} onpointermove={drag} onpointerup={up} onpointercancel={up}>
        <PagePart book={book.id} area={{ page, x: 0, y: 0, w: 1, h: 1 }} label={pageOf(book, page)} />
        {#each shown as a, i (i)}<i style:left="{a.x * 100}%" style:top="{a.y * 100}%" style:width="{a.w * 100}%" style:height="{a.h * 100}%"></i>{/each}
      </div>
    {/if}
  </form>
  {#snippet footer()}
    <button class="save" form="{id}-f" disabled={busy}>{at ? 'Save' : 'Add entry'}</button>
    {#if at}<button type="button" class="quiet" disabled={busy} onclick={remove}>Remove entry</button>{/if}
  {/snippet}
</Window>
