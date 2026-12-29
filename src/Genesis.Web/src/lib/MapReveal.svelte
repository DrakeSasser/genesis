<script lang="ts">
  import { onMount } from 'svelte'
  import { api, type BookMap, type BookPin, type MapPreview, type NamedId } from './api'
  import { drawShared } from './bookfile'
  import Blocks from './Blocks.svelte'
  import Window from './Window.svelte'

  let { map, pin, group, done, close }: { map: BookMap; /** Undefined to show the map itself. */ pin?: BookPin; group: NamedId; done: () => Promise<void>; close: () => void } = $props()
  let preview = $state.raw<MapPreview>()
  let error = $state('')
  let busy = $state(false)

  onMount(async () => { try { await drawShared(); preview = await api.mapPreview(group.id, map.id, pin?.id) } catch (e) { error = (e as Error).message } })
  async function reveal() {
    if (busy) return
    busy = true; error = ''
    try { await api.revealMap(group.id, map.id, pin?.id); await done() } catch (e) { error = (e as Error).message; busy = false }
  }
</script>

<Window title={pin ? 'Reveal a pin' : 'Reveal the map'} kind="mapreveal" light {close}>
  <p>To <b>{group.name}</b></p>
  {#if error}<div class="error" role="alert">{error}</div>{/if}
  {#if preview}
    {#each preview.blocked as b (b)}<div class="error" role="alert">{b}{b.endsWith('.') ? '' : '. Change the note first, or reveal that article.'}</div>{/each}
    {#if !preview.blocked.length}
      {#if preview.newMap}<img src="/api/maps/files/{map.still ?? map.picture?.copy}" alt="{map.name}, as they'll see it" /><p><b>They'll see the whole of {map.name}</b>{preview.pins.length ? ', with these pins:' : ', with no pins yet.'}</p>{/if}
      {#each preview.pins as p (p.id)}<div class="group"><h2>{p.name}</h2>{#if p.note.length}<Blocks blocks={p.note} />{:else}<p class="empty">Only the name. There's no note players can see.</p>{/if}</div>
      {:else}{#if !preview.newMap}<p>They already have this.</p>{/if}{/each}
      {#if preview.names.length}<p class="note">This names things they haven't learned: {preview.names.join(', ')}.</p>{/if}
      {#each preview.others as o (o)}<p class="note"><b>{o}</b> will also see your latest edits to this pin.</p>{/each}
    {/if}
  {/if}
  {#snippet footer()}<button type="button" class="save" disabled={busy || !preview || !!preview.blocked.length} onclick={reveal}>Reveal to {group.name}</button>{/snippet}
</Window>
