<script lang="ts">
  import { onMount } from 'svelte'
  import Access from './Access.svelte'
  import { api, type Article, type Book, type NamedId, type NewHere } from './api'
  import Window from './Window.svelte'

  let { from, book, version, created, close }: {
    /** What is already known about it, such as the link that was clicked. */ from: NewHere; book: Book; /** The only group that gets it. Without one, it goes in the base. */ version?: NamedId
    created: (a: Article) => Promise<void>; close: () => void
  } = $props()

  // svelte-ignore state_referenced_locally
  let name = $state(from.name)
  // svelte-ignore state_referenced_locally
  let chapter = $state(from.chapter ?? book.chapters[0]?.title ?? '')
  let type = $state('person')
  let types = $state<string[]>([])
  let knownToAll = $state(false)
  let shown = $state<string[]>([])
  let error = $state('')
  let busy = $state(false)
  const groups = $derived(book.readers.filter((r) => r.id !== 'dm'))
  const id = $props.id()

  onMount(async () => { try { types = (await api.types()).map((t) => t.name); if (!types.includes(type)) type = types[0] } catch (e) { error = (e as Error).message } })

  async function create(e: SubmitEvent) {
    e.preventDefault()
    if (busy) return
    busy = true; error = ''
    try { await created(await api.createArticle({ name, type, after: from.after?.name, chapter, knownToAll, groups: $state.snapshot(shown) }, version?.id)) }
    catch (x) { error = (x as Error).message; busy = false }
  }
</script>

<Window title={version ? `New article for ${version.name}` : 'New article'} kind="fresh-article" {close}>
  {#if error}<div class="error" role="alert">{error}</div>{/if}
  <form id="{id}-f" class="fields" onsubmit={create}>
    <label class="wide">Name<input id="new-name" data-first bind:value={name} maxlength="120" autocomplete="off" required /></label>
    <label>Type<select id="new-type" bind:value={type}>{#each types as t (t)}<option>{t}</option>{/each}</select></label>
    {#if from.after}<p class="help">Goes after {from.after.name}.</p>
    {:else}<label>Chapter<select id="new-chapter" bind:value={chapter}>{#each book.chapters as c (c.slug)}<option>{c.title}</option>{/each}</select></label>{/if}
    {#if version}<label class="tick"><input type="checkbox" bind:checked={knownToAll} /><span>{version.name} can see it <span class="help">Only they get this article. The base and other groups don't.</span></span></label>
    {:else}<Access bind:all={knownToAll} bind:groups={shown} choices={groups} />{/if}
  </form>
  {#snippet footer()}<button class="save" form="{id}-f" disabled={busy}>Create and write</button>{/snippet}
</Window>
