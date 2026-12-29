<script lang="ts">
  import { untrack } from 'svelte'
  import { api, type BookMap, type GroupEvent, type GroupView, type NamedId, type VersionChange } from './api'
  import Blocks from './Blocks.svelte'
  import { refs } from './refs.svelte'
  import TextBox from './TextBox.svelte'
  import { tip } from './tip'
  import VersionPage from './VersionPage.svelte'

  // One group at a glance: where they are, the DM's notes, what they have done, and what is different for them.
  let { group, maps, first, dirty = $bindable(), edit, go, showMap, showBeats, changed }: {
    group: NamedId; maps: BookMap[]; /** A change to start at. */ first?: string; /** Notes that aren't saved. */ dirty: boolean
    edit: (c: VersionChange) => void; /** To an article. */ go: (id: string) => void; showMap: (map: string, pin?: string) => void; showBeats: () => void; changed: () => Promise<void>
  } = $props()

  let view = $state.raw<GroupView>()
  let names = $state.raw<NamedId[]>([])
  let error = $state('')
  let status = $state('')
  let text = $state<string>() // while writing
  let busy = $state(false)
  let all = $state(false)
  $effect(() => { dirty = text !== undefined && text !== view?.notes })

  const id = $derived(group.id)
  $effect(() => { id; untrack(() => { view = undefined; text = undefined; all = false; load() }) })
  async function load() {
    try { [view, names] = await Promise.all([api.groupPage(id), api.names(id)]); error = '' } catch (e) { error = (e as Error).message }
  }

  const long = (d: Date) => d.toLocaleDateString(undefined, { day: 'numeric', month: 'long', year: 'numeric' })
  const days = $derived.by(() => {
    const result: { day: string; beats: GroupEvent[]; learned: GroupEvent[] }[] = []
    for (const e of view?.history ?? []) {
      const day = long(new Date(e.when))
      if (result.at(-1)?.day !== day) result.push({ day, beats: [], learned: [] })
      ;(e.what === 'beat' ? result.at(-1)!.beats : result.at(-1)!.learned).push(e)
    }
    return result
  })
  const placed = $derived(maps.flatMap((map) => { const at = map.markers.find((m) => m.group === id); return at ? [{ map, at }] : [] }))

  async function save() {
    if (busy || text === undefined || !view) return
    busy = true; error = ''
    try { view = await api.saveNotes(id, text, view.notesVersion); text = undefined; status = 'Notes saved' } catch (e) { error = (e as Error).message }
    busy = false
  }
  /** Newest at the top, so the last session is what you see first. */
  function session() { text = `## ${long(new Date())}\n\n\n\n${text ?? view!.notes}`.trimEnd() + '\n' }
  function open(e: GroupEvent) {
    if (e.what === 'map') showMap(e.id!)
    else if (e.what === 'pin') { const m = maps.find((x) => x.pins.some((p) => p.id === e.id)); if (m) showMap(m.id, e.id!) }
    else if (e.what === 'beat') showBeats()
    else go(e.id!)
  }
  const wide = 900 // how wide the map is drawn behind its little window
</script>

<svelte:window onkeydown={(e) => { if (text !== undefined && (e.ctrlKey || e.metaKey) && e.key.toLowerCase() === 's') { e.preventDefault(); save() } }} />

<header class="intro-row"><h1>{group.name}</h1></header>
{#if error}<div class="error" role="alert">{error}</div>{/if}
<span class="sr" role="status">{status}</span>
{#if view}
  <p class="help">They know {view.knows} of {view.articles} articles.</p>

  <section class="where" aria-labelledby="g-where">
    <h2 id="g-where">Where they are</h2>
    <div class="cards">
      <div class="group">
        <h3>In the story</h3>
        {#if view.here}<p>Last reached: <b>{view.here.name}</b></p>{:else}<p>They haven't reached a story beat yet.</p>{/if}
        {#if view.next}<p>Next in your plan: <b>{view.next.name}</b></p>{/if}
        <button type="button" class="quiet" onclick={showBeats}>Story beats</button>
      </div>
      {#each placed as p (p.map.id)}
        <div class="group">
          <h3>{p.map.name}</h3>
          <button type="button" class="peek" aria-label="Show {group.name} on {p.map.name}" onclick={() => showMap(p.map.id)} {@attach tip('Open the map')}>
            <img src="/api/maps/files/{p.map.still ?? p.map.picture?.copy}" alt="" style:width="{wide}px" style:left="calc(50% - {p.at.x * wide}px)" style:top="calc(50% - {(p.at.y * wide * p.map.height) / p.map.width}px)" /><i>★</i>
          </button>
        </div>
      {:else}{#if maps.length}<div class="group"><h3>On a map</h3><p>You haven't placed them on a map yet. In Play, open <b>Maps</b> and choose <b>Place group</b>.</p></div>{/if}{/each}
    </div>
  </section>

  <section aria-labelledby="g-notes">
    <div class="what"><h2 id="g-notes">Your notes</h2>
      <div class="choose">
        <button type="button" class="quiet" onclick={session} {@attach tip("Adds today's date at the top of the notes")}>New session</button>
        {#if text === undefined && view.notes}<button type="button" class="quiet" onclick={() => (text = view!.notes)}>Edit notes</button>{/if}
      </div></div>
    <p class="help">What happened, what they promised, who they upset. Only you ever see these.</p>
    {#if text !== undefined}
      <TextBox bind:value={text} names={names.map((n) => n.name)} refs={refs.names} label="Notes about {group.name}" rows={12} />
      <div class="choose"><button type="button" class="save" disabled={busy || !dirty} onclick={save}>Save notes</button><button type="button" class="quiet" onclick={() => { if (!dirty || confirm('Drop what you changed in the notes?')) text = undefined }}>Cancel</button></div>
    {:else if view.notes}<div class="noted"><Blocks blocks={view.noteBlocks} /></div>
    {:else}<button type="button" class="quiet" onclick={() => (text = '')}>Write something</button>{/if}
  </section>

  <section aria-labelledby="g-done">
    <h2 id="g-done">What they've done</h2>
    {#each all ? days : days.slice(0, 4) as d (d.day)}
      <div class="day"><h3>{d.day}</h3>
        {#each d.beats as b (b.id)}<p><b>✓ {b.name}</b></p>{/each}
        {#if d.learned.length}<ul>{#each d.learned as l, i (i)}<li><button type="button" class="text" onclick={() => open(l)}>{l.name}</button>{#if l.text}<span class="ctx">DM only: {l.text}</span>{:else if l.what === 'pin' || l.what === 'map'}<span class="ctx">{l.what === 'pin' ? 'On a map' : 'The map'}</span>{/if}</li>{/each}</ul>{/if}
      </div>
    {:else}<p class="empty">Nothing yet. Story beats they reach and things you reveal are listed here by date.</p>{/each}
    {#if !all && days.length > 4}<button type="button" class="quiet" onclick={() => (all = true)}>Show {days.length - 4} more {days.length === 5 ? 'day' : 'days'}</button>{/if}
  </section>

  <VersionPage {group} {first} {edit} go={(c) => (c.type === 'map' ? showMap(c.id.slice(4)) : c.type === 'pin' ? open({ what: 'pin', id: c.id.slice(4), name: '', when: '', text: null }) : c.type === 'beat' || c.id === 'beat-order' ? showBeats() : go(c.id))} changed={async () => { await changed(); await load() }} />
{/if}
