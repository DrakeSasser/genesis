<script lang="ts">
  import { onMount, untrack } from 'svelte'
  import Access from './Access.svelte'
  import { api, type BookPin, type NamedId, type PinSize } from './api'
  import BookLinks from './BookLinks.svelte'
  import PickArticle from './PickArticle.svelte'
  import { refs } from './refs.svelte'
  import TextBox from './TextBox.svelte'
  import Window from './Window.svelte'

  let { map, pin, at, groups, version, saved, remove, close }: {
    /** The map's id. */ map: string; /** Undefined for a new one. */ pin?: BookPin; at: { x: number; y: number }; groups: NamedId[]
    /** The group whose version this is. Without one, it's the base. */ version?: NamedId; saved: (id?: string) => Promise<void>; /** Asks, and then deletes it. */ remove: () => void; close: () => void
  } = $props()

  const was = untrack(() => pin?.edit)
  const had = untrack(() => (was?.knownToAll ? [] : (pin?.knownBy ?? [])))
  let name = $state(was?.name ?? '')
  let note = $state(was?.note ?? '')
  let size = $state<PinSize>(was?.size ?? 'medium')
  let color = $state(was?.color ?? '#c0392b')
  let about = $state(untrack(() => (version ? '' : was?.group)) ?? '')
  let all = $state(untrack(() => (version ? !!pin?.knownBy?.includes(version.id) : (was?.knownToAll ?? false))))
  let shown = $state([...had])
  let article = $state.raw<NamedId>()
  let names = $state.raw<NamedId[]>([])
  let declined = $state('') // a link that was offered and removed
  let error = $state('')
  let busy = $state(false)

  const colors = [['#c0392b', 'Red'], ['#d9822b', 'Orange'], ['#e3b505', 'Yellow'], ['#2e8b57', 'Green'], ['#2471a3', 'Blue'], ['#7d3c98', 'Purple'], ['#f4f1ea', 'White'], ['#2b2838', 'Black']] as const
  const choices = $derived(about ? groups.filter((g) => g.id === about) : groups)
  const gone = $derived(!!about && !choices.length)

  onMount(async () => {
    try { names = await api.names(version?.id); if (was?.article) article = names.find((n) => n.id === was.article) } catch (e) { error = (e as Error).message }
  })
  /** A pin with the same name as an article is nearly always about it. */
  function match() {
    const found = names.find((n) => n.name.toLowerCase() === name.trim().toLowerCase())
    if (found && !article && found.id !== declined) article = found
  }
  function link(a: NamedId) { article = a; if (!name.trim()) name = a.name }

  async function save(e: SubmitEvent) {
    e.preventDefault()
    if (busy) return
    busy = true; error = ''
    try {
      // Given to a different group, it starts again as only the DM's.
      const before = about && about !== (was?.group ?? '') ? [] : had
      const now = shown.filter((g) => choices.some((c) => c.id === g))
      const { id } = await api.savePin(map, pin?.id, { name, note, ...(was ? { x: was.x, y: was.y } : at), size, color, article: article?.id ?? null, group: about || null, knownToAll: !about && all },
        now.filter((g) => !before.includes(g)), before.filter((g) => !now.includes(g)), version?.id)
      await saved(id)
    } catch (x) { error = (x as Error).message; busy = false }
  }
  const id = $props.id()
</script>

<Window title={(pin ? 'Edit pin' : 'New pin') + (version ? ` for ${version.name}` : '')} kind="pinform" {close}>
  {#if error}<div class="error" role="alert">{error}</div>{/if}
  <form id="{id}-f" onsubmit={save}>
    <div class="fields">
      <label class="wide">Name<input id="{id}-name" class="pin-name" data-first bind:value={name} onchange={match} maxlength="120" autocomplete="off" required /></label>
    </div>
    <div><div class="cap" id="{id}-a">Linked article (optional)</div>
      {#if article}<p class="chosen"><b>{article.name}</b> <button type="button" class="text" onclick={() => { declined = article!.id; article = undefined }}>Remove link</button></p><p class="help">The note also shows at the end of that article.</p>
      {:else}<PickArticle {names} label="Linked article" pick={link} />{/if}</div>
    <div><div class="cap" aria-hidden="true">Note</div><TextBox bind:value={note} names={names.map((n) => n.name)} refs={refs.names} label="Note" rows={4} /><BookLinks bind:text={note} /></div>
    <fieldset class="looks"><legend>Size</legend>{#each [['small', 'Small'], ['medium', 'Medium'], ['large', 'Large']] as const as [v, t] (v)}<label><input type="radio" bind:group={size} value={v} />{t}</label>{/each}</fieldset>
    <fieldset class="looks"><legend>Color</legend>
      {#each colors as [v, t] (v)}<label class="swatch"><input type="radio" bind:group={color} value={v} /><i style:background={v}></i>{t}</label>{/each}
      <label class="swatch">Other<input type="color" aria-label="Any other color" bind:value={color} /></label></fieldset>
    <div class="fields">
      {#if was?.group && !version}<label class="wide">Which group is it about?<select bind:value={about}><option value="">Every group</option>{#each groups as g (g.id)}<option value={g.id}>Only {g.name}</option>{/each}{#if gone}<option value={about}>A group that was deleted</option>{/if}</select></label>{/if}
      <Access bind:all bind:groups={shown} {choices} had={had.filter((g) => choices.some((c) => c.id === g))} what="pin" some={!!about} only={version} />
    </div>
  </form>
  {#snippet footer()}
    <button class="save" form="{id}-f" disabled={busy}>{pin ? 'Save' : 'Add pin'}</button>
    {#if pin}<button type="button" class="quiet" disabled={busy} onclick={remove}>{version ? 'Leave out' : 'Delete pin'}</button>{/if}
  {/snippet}
</Window>
