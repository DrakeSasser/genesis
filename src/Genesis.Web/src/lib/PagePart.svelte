<script lang="ts">
  import type { Area } from './findentries'
  import { draw, sizeOf } from './bookfile'

  let { book, area, label, most = Infinity }: { /** The book's id. */ book: string; area: Area; label: string; /** Never wider than this many times its printed size. */ most?: number } = $props()
  let room = $state(0)
  let size = $state.raw<{ width: number; height: number }>()
  let canvas = $state<HTMLCanvasElement>()
  let error = $state('')
  let slow = $state(false)

  // It grows with the reader's text size, up to the space there is.
  const text = parseFloat(getComputedStyle(document.documentElement).fontSize) / 16
  const width = $derived(size ? Math.min(room, size.width * most * text) : 0)

  $effect(() => { const [b, a] = [book, area]; let on = true; error = ''; sizeOf(b, a).then((s) => { if (on) size = s }, () => { if (on) error = "This page couldn't be opened." }); return () => { on = false } })
  $effect(() => {
    if (!canvas || !size || width < 20) return
    // Pages made for printing can take a few seconds the first time. Quick ones say nothing.
    const timer = setTimeout(() => (slow = true), 400)
    const done = () => { clearTimeout(timer); slow = false }
    const stop = draw(canvas, book, area, width, () => { done(); error = "This page couldn't be drawn." }, done)
    return () => { done(); stop() }
  })
</script>

<div class="page-part" bind:clientWidth={room}>
  {#if error}<p class="error">{error}</p>
  {:else}{#if slow}<p class="drawing" role="status">Drawing the page. This can take a few seconds.</p>{/if}<!-- svelte-ignore a11y_no_interactive_element_to_noninteractive_role --><canvas bind:this={canvas} role="img" aria-label={label} style:width="{width}px" style:aspect-ratio={size ? `${size.width} / ${size.height}` : '4 / 3'}></canvas>{/if}
</div>
