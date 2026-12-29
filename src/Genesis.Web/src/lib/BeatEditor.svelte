<script lang="ts">
  import { onMount } from 'svelte'
  import { api, type Beat, type NamedId, type PartInfo } from './api'
  import PickArticle from './PickArticle.svelte'

  let { beat, version, dirty = $bindable(), saved, remove, close }: {
    /** Undefined for a new one. */ beat?: Beat; /** The group whose version this is. */ version?: NamedId; dirty: boolean; saved: (id?: string) => Promise<void>; /** Asks, and then deletes it. */ remove: () => void; close: () => void
  } = $props()

  /** One article the party learns about here, and which of its DM-only parts. */
  interface Choice { id: string; name: string; parts: PartInfo[]; picked: number[] }

  // svelte-ignore state_referenced_locally
  let name = $state(beat?.name ?? '')
  // svelte-ignore state_referenced_locally
  let note = $state(beat?.note ?? '')
  // svelte-ignore state_referenced_locally
  let place = $state<NamedId | null>(beat?.place ?? null)
  let learns = $state<Choice[]>([])
  let names = $state.raw<NamedId[]>([])
  let clean = $state('')
  let error = $state('')
  let busy = $state(false)
  const lost = $derived(beat?.reveals.filter((r) => r.missing).length ?? 0)
  const now = $derived(JSON.stringify([name, note, place?.id, learns.map((l) => [l.id, l.picked])]))
  $effect(() => { dirty = clean !== '' && now !== clean })

  const focusNew = (e: HTMLElement) => { if (!beat) e.focus({ preventScroll: true }) } // the browser's autofocus does nothing after a click

  onMount(async () => {
    try {
      names = await api.names(version?.id)
      const ids = [...new Set(beat?.reveals.filter((r) => !r.missing).map((r) => r.article))]
      learns = await Promise.all(ids.map(async (id) => {
        const parts = await api.parts(id, version?.id)
        const wanted = beat!.reveals.filter((r) => r.article === id && r.part).map((r) => r.part)
        return { id, name: names.find((n) => n.id === id)?.name ?? id, parts, picked: parts.filter((p) => p.part && wanted.includes(p.part)).map((p) => p.index) }
      }))
      clean = now
    } catch (e) { error = (e as Error).message }
  })

  async function addArticle(a: NamedId) {
    try { learns.push({ ...a, parts: await api.parts(a.id, version?.id), picked: [] }) } catch (e) { error = (e as Error).message }
  }

  async function run(work: () => Promise<{ id: string }>) {
    if (busy) return
    busy = true; error = ''
    try {
      const { id } = await work()
      clean = now; dirty = false
      await saved(id)
      close()
    } catch (e) { error = (e as Error).message }
    busy = false
  }
  function save(e: SubmitEvent) {
    e.preventDefault()
    const reveals = learns.flatMap((l) => l.picked.length
      ? l.picked.map((i) => { const p = l.parts[i]; return p.part ? { article: l.id, part: p.part } : { article: l.id, index: p.index } })
      : [{ article: l.id }])
    run(() => (beat ? api.saveBeat(beat.id, { name, note, place: place?.id, reveals }, version?.id) : api.addBeat({ name, note, place: place?.id, reveals }, version?.id)))
  }
</script>

<svelte:window onkeydown={(e) => { if ((e.ctrlKey || e.metaKey) && e.key.toLowerCase() === 's') { e.preventDefault(); document.querySelector<HTMLFormElement>('.beat')?.requestSubmit() } }} />

<form class="editor beat" aria-label={beat ? beat.name : 'New beat'} onsubmit={save}>
  <header><h1>{beat ? 'Edit beat' : 'New beat'}{#if version}<small>For {version.name} only</small>{/if}</h1><button type="button" class="quiet" onclick={close}>Close</button></header>
  {#if error}<div class="error" role="alert">{error}</div>{/if}
  <div class="scroll">
    <label>What happens<input id="b-name" bind:value={name} maxlength="120" required {@attach focusNew} placeholder="The party earns the captain's trust" /></label>
    <div>
      <div class="cap">Where it happens (optional)</div>
      {#if place}<p class="chosen"><b>{place.name}</b> <button type="button" class="text" aria-label="Remove {place.name}" onclick={() => (place = null)}>Remove</button></p>
      {:else}<PickArticle {names} label="Where it happens" pick={(a) => (place = a)} />{/if}
    </div>
    <label>Note for you (optional)<textarea bind:value={note} rows="3" placeholder="What has to be true first, or how to bring it about"></textarea></label>
    <fieldset>
      <legend>What the party learns here</legend>
      {#if lost}<p class="note">{lost} of these no longer {lost === 1 ? 'exists' : 'exist'}, and will be dropped when you save.</p>{/if}
      {#each learns as l, n (l.id)}
        <div class="group">
          <div class="what"><b>{l.name}</b><button type="button" class="text" aria-label="Remove {l.name}" onclick={() => learns.splice(n, 1)}>Remove</button></div>
          {#if l.parts.length}
            <div class="checks">
              <label><input type="checkbox" checked disabled />The article, without its DM-only parts</label>
              {#each l.parts as p (p.index)}
                <label><input type="checkbox" checked={l.picked.includes(p.index)}
                  onchange={(e) => (l.picked = e.currentTarget.checked ? [...l.picked, p.index].sort((a, b) => a - b) : l.picked.filter((i) => i !== p.index))} /><span><small>DM only</small> {p.text}</span></label>
              {/each}
            </div>
          {/if}
        </div>
      {/each}
      <PickArticle names={names.filter((n) => !learns.some((l) => l.id === n.id))} label="Add an article" pick={addArticle} />
      <p class="help">You'll see the exact text, and can leave things out, when a group reaches it.</p>
    </fieldset>
  </div>
  <footer>
    <button class="save" disabled={busy || !name.trim() || (!!beat && !dirty)}>{beat ? 'Save' : 'Add beat'}</button>
    <span role="status">{dirty && beat ? 'Unsaved changes' : ''}</span>
    {#if beat}<button type="button" class="quiet" onclick={remove}>{version ? 'Leave out' : 'Delete'}</button>{/if}
  </footer>
</form>
