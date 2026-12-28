<script lang="ts">
  import { untrack } from 'svelte'
  import Access from './Access.svelte'
  import { api, type BookMap, type NamedId } from './api'
  import { openMap, sendMap, type ReadyMap } from './mapfile'
  import Window from './Window.svelte'

  let { map, groups, saved, removed, close }: { /** Undefined for a new one. */ map?: BookMap; groups: NamedId[]; saved: (id: string) => Promise<void>; removed: () => Promise<void>; close: () => void } = $props()

  const had = untrack(() => (map?.knownToAll ? [] : (map?.knownBy ?? [])))
  let name = $state(untrack(() => map?.name ?? ''))
  let all = $state(untrack(() => map?.knownToAll ?? false))
  let shown = $state([...had])
  let ready = $state.raw<ReadyMap>()
  let picture = $state('')
  let error = $state('')
  let doing = $state('')
  let over = $state(false)
  let choosing: HTMLInputElement

  async function choose(file: File | undefined) {
    if (!file || doing) return
    doing = 'Opening it'; error = ''
    try {
      ready = await openMap(file)
      if (picture) URL.revokeObjectURL(picture)
      picture = URL.createObjectURL(ready.still ?? ready.copy)
      if (!name.trim()) name = ready.name
    } catch (e) { error = (e as Error).message }
    doing = ''
    choosing.value = ''
  }
  async function save(e: SubmitEvent) {
    e.preventDefault()
    if (doing || !(ready || map)) return
    doing = 'Saving'; error = ''
    try {
      const { id } = await api.saveMap(map?.id, {
        name, picture: ready ? await sendMap(ready) : map!.picture!, knownToAll: all,
        show: shown.filter((g) => !had.includes(g)), hide: had.filter((g) => !shown.includes(g)),
      })
      await saved(id)
    } catch (x) { error = (x as Error).message; doing = '' }
  }
  async function remove() {
    if (!confirm(`Delete ${map!.name} and its ${map!.pins.length} ${map!.pins.length === 1 ? 'pin' : 'pins'}? This can't be undone.`)) return
    doing = 'Deleting'
    try { await api.deleteMap(map!.id); await removed() } catch (x) { error = (x as Error).message; doing = '' }
  }
  const id = $props.id()
</script>

<Window title={map ? 'Edit map' : 'New map'} kind="mapform" {close}>
  {#if error}<div class="error" role="alert">{error}</div>{/if}
  <form id="{id}-f" onsubmit={save}>
    <label class={{ drop: true, over }} ondragover={(e) => { e.preventDefault(); over = true }} ondragleave={() => (over = false)} ondrop={(e) => { e.preventDefault(); over = false; choose(e.dataTransfer?.files[0]) }}>
      <input bind:this={choosing} type="file" data-first accept="image/*,video/mp4,video/webm,.mp4,.m4v,.mov,.webm,.dd2vtt,.df2vtt,.uvtt" onchange={(e) => choose(e.currentTarget.files?.[0])} />
      {#if ready}<img src={picture} alt="The map you chose" />{:else if map}<img src="/api/maps/files/{map.still ?? map.picture?.copy}" alt="The map now" />{/if}
      <b>{doing || (ready || map ? 'Choose a different file' : 'Choose a file, or drop it here')}</b>
      {#if !ready}<span class="help">Pictures (PNG, JPG, WebP, GIF, AVIF, BMP, SVG), moving maps (MP4, WebM, GIF), and map maker files (.dd2vtt, .uvtt, .df2vtt). Up to 95 MB, any shape.{map ? ' Pins keep their places.' : ''}</span>{/if}
    </label>
    {#if ready}{#each ready.notes as n (n)}<p class="note">{n}</p>{/each}{/if}
    <div class="fields">
      <label class="wide">Name<input id="{id}-name" bind:value={name} maxlength="120" autocomplete="off" required /></label>
      <Access bind:all bind:groups={shown} choices={groups} {had} what="map" />
    </div>
    <p class="help">Anything drawn into the picture is shown with it. If it has secrets on it, use a version without them and add those as pins.</p>
  </form>
  {#snippet footer()}
    <button class="save" form="{id}-f" disabled={!!doing || !(ready || map)}>{doing || (map ? 'Save' : 'Add map')}</button>
    {#if map}<button type="button" class="quiet" disabled={!!doing} onclick={remove}>Delete map</button>{/if}
  {/snippet}
</Window>
