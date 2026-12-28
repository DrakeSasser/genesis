<script lang="ts">
  import type { BookMap, BookPin } from './api'
  import Blocks from './Blocks.svelte'

  // At the end of an article: what the pins linked to it say.
  let { pins, show, quiet }: { pins: { map: BookMap; pin: BookPin }[]; show: (map: string, pin: string) => void; quiet?: (p: BookPin) => boolean } = $props()
</script>

<div class="on-map">
  <h6>On the map</h6>
  {#each pins as { map, pin } (pin.id)}
    <div><p><button type="button" class="text" onclick={() => show(map.id, pin.id)}><i style:background={pin.color}></i>{pin.name}, on {map.name}</button>{#if quiet?.(pin)}<small>Hidden</small>{/if}</p>
      <Blocks blocks={pin.note} /></div>
  {/each}
</div>
