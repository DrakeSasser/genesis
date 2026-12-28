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
  const art = $derived(svg && 'data:image/svg+xml;charset=utf-8,' + encodeURIComponent(recolor(svg, colors, dark)))
</script>

<div class="art">{#if art}<img src={art} alt="" />{/if}</div>
