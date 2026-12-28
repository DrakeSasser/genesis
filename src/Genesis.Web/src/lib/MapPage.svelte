<script lang="ts">
  import { untrack, type Snippet } from 'svelte'
  import type { BookMap, BookPin } from './api'
  import Blocks from './Blocks.svelte'
  import Icon from './Icon.svelte'
  import MapView from './MapView.svelte'
  import { tip } from './tip'

  export interface MapPlace { map?: string; pin?: string; /** Open the pin without moving the map to it. */ stay?: boolean }

  let { maps, src, at = $bindable(), article, tools, about, empty, quiet, placing, placed, cancel }: {
    maps: BookMap[]; src: (file: string) => string; /** The open map and pin. */ at: MapPlace; /** Goes to an article in the book. */ article: (anchor: string) => void
    /** For the DM: buttons for the map, and for the open pin. */ tools?: Snippet<[BookMap]>; about?: Snippet<[BookMap, BookPin]>; empty: Snippet
    quiet?: (p: BookPin) => boolean; /** What the next click on the map does, in words. */ placing?: string; placed?: (at: { x: number; y: number }) => void; cancel?: () => void
  } = $props()

  const wide = matchMedia('(min-width: 961px)')
  let view = $state<MapView>()
  let list = $state(wide.matches)
  let names = $state(true)
  let playing = $state(!matchMedia('(prefers-reduced-motion: reduce)').matches)

  const map = $derived(maps.find((m) => m.id === at.map) ?? maps[0])
  const pin = $derived(map?.pins.find((p) => p.id === at.pin))
  const pins = $derived((map?.pins ?? []).toSorted((a, b) => a.name.localeCompare(b.name)))

  let mine: MapPlace | undefined // chosen on this page, rather than by a link from somewhere else
  function set(to: MapPlace) { mine = to; at = to }
  function open(p: BookPin) { set({ map: map.id, pin: p.id }); view?.goTo(p) }
  $effect(() => {
    const [v, to] = [view, at]
    untrack(() => { if (v && pin && to !== mine && !to.stay) { mine = to; v.goTo(pin) } })
  })
  export const goTo = (p: { x: number; y: number }) => view?.goTo(p)
  $effect(() => { if (placing) untrack(() => view?.focus()) })
</script>

<svelte:window onkeydown={(e) => { if (e.key === 'Escape' && placing && !document.querySelector('dialog[open]')) cancel?.() }} />

{#if map}
<div class="mapbar seg">
  {#if maps.length > 1}<select aria-label="Which map" value={map.id} onchange={(e) => set({ map: e.currentTarget.value })}>{#each maps as m (m.id)}<option value={m.id}>{m.name}</option>{/each}</select>
  {:else}<h1>{map.name}</h1>{/if}
    <div class="seg" role="group" aria-label="Zoom">
      <button type="button" class="sq" aria-label="Zoom in" onclick={() => view?.zoomBy(1.5)} {@attach tip('Zoom in. You can also scroll or pinch')}><Icon name="plus" /></button>
      <button type="button" class="sq" aria-label="Zoom out" onclick={() => view?.zoomBy(1 / 1.5)} {@attach tip('Zoom out')}><Icon name="minus" /></button>
      <button type="button" class="sq" aria-label="Show the whole map" onclick={() => view?.fit()} {@attach tip('Show the whole map')}><Icon name="fit" /></button>
    </div>
    <button type="button" class="sq" aria-label="Names on the map" aria-pressed={names} onclick={() => (names = !names)} {@attach tip(names ? 'Hide the names on the map' : 'Show the names on the map')}><Icon name="tag" /></button>
    {#if map.still}<button type="button" class="sq" aria-label={playing ? 'Stop the movement' : 'Play the movement'} onclick={() => (playing = !playing)} {@attach tip(playing ? 'Stop the movement' : 'Play the movement')}><Icon name={playing ? 'pause' : 'play'} /></button>{/if}
    <button type="button" class="sq" aria-label="List of pins" aria-pressed={list} onclick={() => (list = !list)} {@attach tip(list ? 'Hide the list of pins' : 'List every pin')}><Icon name="list" /></button>
  {@render tools?.(map)}
</div>
{/if}

{#if placing}
  <div class="placebar" role="status"><span>{placing} Click the spot, or move the map until it's under the crosshair.</span>
    <button type="button" class="save" onclick={() => view?.placeHere()}>Use the crosshair</button><button type="button" class="quiet" onclick={() => cancel?.()}>Cancel</button></div>
{/if}

{#if map}
  <div class={{ mapbody: true, side: list || pin }}>
    {#key map.id + map.file}<MapView bind:this={view} {map} {src} bind:selected={() => pin?.id, (id) => set({ map: map.id, pin: id })} {names} {playing} placing={!!placing} {quiet} {placed} />{/key}
    {#if pin}
      <aside class="mapside" aria-label={pin.name}>
        <header><h2>{pin.name}</h2><button type="button" class="quiet" onclick={() => set({ map: map.id })}>Close</button></header>
        <Blocks blocks={pin.note} />
        {#if pin.anchor}<p><button type="button" class="text" onclick={() => article(pin.anchor!)}>Read about {pin.anchorName}</button></p>
        {:else if !pin.note.length && !about}<p class="empty">Nothing more is known about this yet.</p>{/if}
        {@render about?.(map, pin)}
      </aside>
    {:else if list}
      <aside class="mapside" aria-label="Pins on this map">
        <header><h2>On this map</h2></header>
        {#each map.markers as m (m.group)}<p><button type="button" class="text" onclick={() => view?.goTo(m)}>★ {m.name}</button></p>{/each}
        <ul>{#each pins as p (p.id)}<li><button type="button" onclick={() => open(p)}><i style:background={p.color}></i>{p.name}{#if quiet?.(p)}<small>Hidden</small>{/if}</button></li>{/each}</ul>
        {#if !pins.length}<p class="empty">No pins yet.</p>{/if}
      </aside>
    {/if}
  </div>
{:else}<div class="nomaps">{@render empty()}</div>{/if}
