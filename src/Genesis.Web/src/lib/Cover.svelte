<script lang="ts">
  import { recolor, type Colors } from './theme'

  let { src, colors }: { src: string; colors: Colors } = $props()
  let svg = $state('')
  const system = matchMedia('(prefers-color-scheme: dark)')
  let dark = $state(system.matches)

  $effect(() => {
    let current = true
    fetch(src).then((r) => (r.ok ? r.text() : '')).then((t) => { if (current) svg = t }, () => {})
    return () => { current = false }
  })
  $effect(() => {
    const change = () => (dark = system.matches)
    system.addEventListener('change', change)
    return () => system.removeEventListener('change', change)
  })
  const url = (text: string) => 'data:image/svg+xml;charset=utf-8,' + encodeURIComponent(text)
  const drawn = $derived(svg && recolor(svg, colors, dark))
  // The art keeps its shape. Its left edge, stretched across, carries the ground and the sky to both sides of the page.
  const edge = $derived.by(() => {
    const tag = drawn.match(/<svg\b[^>]*>/)?.[0]
    const box = tag?.match(/viewBox="([-\d.]+) ([-\d.]+) [\d.]+ ([\d.]+)"/)
    return tag && box && drawn.replace(tag, tag.replace(/ (width|height|preserveAspectRatio)="[^"]*"/g, '').replace(box[0], `viewBox="${box[1]} ${box[2]} 1 ${box[3]}" width="1" height="${box[3]}" preserveAspectRatio="none"`))
  })
</script>

{#if edge}<img class="horizon" src={url(edge)} alt="" />{/if}
<div class="art">{#if drawn}<img src={url(drawn)} alt="" />{/if}</div>
