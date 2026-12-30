<script lang="ts">
  import { api, type BookMap, type BookPin, type Mode, type NamedId } from './api'
  import Icon from './Icon.svelte'
  import MapForm from './MapForm.svelte'
  import MapPage, { type MapPlace } from './MapPage.svelte'
  import MapReveal from './MapReveal.svelte'
  import PinForm from './PinForm.svelte'
  import { tip } from './tip'
  import VersionChip from './VersionChip.svelte'
  import { world } from './world.svelte'

  let { maps, mode, groups, group, version, remove, changes, showVersion, at = $bindable(), article, quiet, changed, sent }: {
    /** Already cut down to what matters for the group at the table. */ maps: BookMap[]; mode: Mode; groups: NamedId[]; /** The group at the table. */ group?: NamedId
    /** The group whose version this is. Without one, it's the base. */ version?: NamedId; /** Asks, and then deletes a map or pin. */ remove: (what: NamedId) => void
    /** Shows a map or pin next to the base's. */ changes: (id: string) => void; showVersion: (group: string) => void
    at: MapPlace; article: (anchor: string) => void; quiet: (p: BookPin) => boolean; changed: () => Promise<void>; /** Something may be on its way to the site. */ sent: () => void
  } = $props()

  type Placing = { what: 'new' } | { what: 'marker' } | { what: 'move'; pin: BookPin }
  let placing = $state.raw<Placing>()
  let pinning = $state.raw<{ pin?: BookPin; at: { x: number; y: number } }>()
  let mapping = $state.raw<{ map?: BookMap }>()
  let revealing = $state.raw<{ map: BookMap; pin?: BookPin }>()
  let error = $state('')

  const open = $derived(maps.find((m) => m.id === at.map) ?? maps[0])
  const play = $derived(mode === 'play' ? group : undefined)
  const nameOf = (id: string) => groups.find((g) => g.id === id)?.name ?? 'a deleted group'
  const has = (x: { knownBy?: string[] | null; waiting?: string[] | null }) => !!group && !!x.knownBy?.includes(group.id) && !x.waiting?.includes(group.id)
  const marker = $derived(open?.markers.find((m) => m.group === group?.id))
  const words = $derived(!placing ? undefined : placing.what === 'new' ? 'Where does the pin go?' : placing.what === 'marker' ? `Where are ${group?.name} now?` : `Where does ${placing.pin.name} go?`)

  // Anything half done is dropped when the mode, group or map changes.
  $effect(() => { void [mode, group?.id, open?.id]; placing = undefined })

  async function run(work: () => Promise<unknown>) {
    error = ''
    try { await work(); await changed(); sent() } catch (e) { error = (e as Error).message }
  }
  async function placed(spot: { x: number; y: number }) {
    const p = placing
    placing = undefined
    if (p?.what === 'new') pinning = { at: spot }
    else if (p?.what === 'marker') await run(() => api.moveMarker(open.id, group!.id, spot))
    else if (p?.what === 'move') await run(() => api.savePin(open.id, p.pin.id, { ...p.pin.edit!, ...(version ? { knownToAll: !!p.pin.knownBy?.includes(version.id) } : {}), ...spot }, [], [], version?.id))
  }
  const takeBack = (what: string, name: string) => { if (confirm(`Take ${name} back from ${group!.name}? They may have seen it already.`)) run(() => api.takeBack(group!.id, [{ article: what }])) }

  function who(x: { knownToAll?: boolean; knownBy?: string[] | null; waiting?: string[] | null }, all = x.knownToAll) {
    if (version) return x.waiting?.includes(version.id) ? `${version.name} will see this when you publish.` : x.knownBy?.includes(version.id) ? `${version.name} can see this.` : `Hidden from ${version.name}.`
    if (all) return `Every group that has the map can see this${world.playerPage ? ', once it is published' : ''}.`
    const now = (x.knownBy ?? []).filter((g) => !x.waiting?.includes(g)).map(nameOf)
    const later = (x.waiting ?? []).map(nameOf)
    return [now.length ? `${now.join(' and ')} can see this.` : later.length ? '' : 'Only you can see this.', later.length ? `${later.join(' and ')} will when you publish.` : ''].filter(Boolean).join(' ')
  }
</script>

{#if error}<div class="error" role="alert">{error}</div>{/if}
<MapPage {maps} src={(f) => `/api/maps/files/${f}`} bind:at {article} {quiet} placing={words} {placed} cancel={() => (placing = undefined)}>
  {#snippet tools(map)}
    <VersionChip of={map} changes={() => changes('map/' + map.id)} version={mode === 'build' ? showVersion : undefined} />
    {#if play}
      {#if has(map)}<button type="button" onclick={() => takeBack(`map/${map.id}`, map.name)} disabled={map.knownToAll} {@attach tip(map.knownToAll ? 'Every group has this map' : `${play.name} have this map. Click to take it back`)}>✓ Known</button>
      {:else}<button type="button" class="add" onclick={() => (revealing = { map })} {@attach tip(`Show this map to ${play.name}. You see what they'll get first`)}>Reveal map</button>{/if}
      <button type="button" onclick={() => (placing = { what: 'marker' })} {@attach tip(`Mark where ${play.name} are. They see it straight away if they have the map`)}>{marker ? 'Move' : 'Place'} group</button>
      {#if marker}<button type="button" onclick={() => run(() => api.moveMarker(map.id, play.id, null))} {@attach tip(`Take ${play.name} off this map`)}>Remove group</button>{/if}
    {/if}
    <button type="button" class={{ add: !play }} onclick={() => (placing = { what: 'new' })} {@attach tip('Mark a place, with a note. It starts hidden from players')}>Add pin</button>
    {#if mode === 'build'}<button type="button" class="sq" aria-label="Edit this map" onclick={() => (mapping = { map })} {@attach tip('Rename it, replace the picture, choose who sees it, or delete it')}><Icon name="pencil" /></button>
      <button type="button" onclick={() => (mapping = {})} {@attach tip('Add another map')}>New map</button>{/if}
  {/snippet}
  {#snippet about(map, pin)}
    {#if pin.version || pin.versionsOf?.length}<div class="row-start"><VersionChip of={pin} changes={() => changes('pin/' + pin.id)} version={mode === 'build' ? showVersion : undefined} /></div>{/if}
    <p class="help">{who(pin, pin.edit?.knownToAll)}{pin.edit?.group ? ` It's only about ${nameOf(pin.edit.group)}.` : ''}</p>
    <div class="row-start">
      {#if play && !pin.edit?.knownToAll}
        {#if has(pin)}<button type="button" class="quiet" onclick={() => takeBack(`pin/${pin.id}`, pin.name)} {@attach tip('Take it back')}>✓ Known</button>
        {:else}<button type="button" class="save" onclick={() => (revealing = { map, pin })} {@attach tip(`Show this pin to ${play.name}. You see the exact text first`)}>Reveal</button>{/if}
      {/if}
      <button type="button" class="quiet" onclick={() => (pinning = { pin, at: pin })} {@attach tip('Change its name, note, look, or who sees it')}>Edit</button>
      <button type="button" class="quiet" onclick={() => (placing = { what: 'move', pin })} {@attach tip('Pick a new spot for it')}>Move</button>
    </div>
  {/snippet}
  {#snippet empty()}
    <h1>Maps</h1>
    {#if mode === 'build'}<p>Add a picture of your world, then pin notes and articles to it.</p><button type="button" class="save" onclick={() => (mapping = {})}>Add a map</button>
    {:else}<p>There are no maps yet. You can add one in <b>Build</b>.</p>{/if}
  {/snippet}
</MapPage>

{#if pinning && open}<PinForm map={open.id} pin={pinning.pin} at={pinning.at} {groups} {version} remove={() => { const p = pinning!.pin!; pinning = undefined; remove({ id: 'pin/' + p.id, name: p.name }) }} close={() => (pinning = undefined)} saved={async (id) => { const m = open.id; await run(async () => {}); pinning = undefined; at = { map: m, pin: id, stay: true } }} />{/if}
{#if mapping}<MapForm map={mapping.map} {groups} {version} remove={() => { const m = mapping!.map!; mapping = undefined; remove({ id: 'map/' + m.id, name: m.name }) }} close={() => (mapping = undefined)} saved={async (id) => { await run(async () => {}); mapping = undefined; at = { map: id } }} />{/if}
{#if revealing && group}<MapReveal {...revealing} {group} close={() => (revealing = undefined)} done={async () => { await run(async () => {}); revealing = undefined }} />{/if}
