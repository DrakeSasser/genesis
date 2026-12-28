<script lang="ts">
  import { onMount } from 'svelte'
  import Access from './Access.svelte'
  import { api, type Article, type Book, type NewHere } from './api'
  import Window from './Window.svelte'

  let { from, book, created, close }: {
    /** What is already known about it, such as the link that was clicked. */ from: NewHere; book: Book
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

  onMount(async () => { try { types = await api.types() } catch (e) { error = (e as Error).message } })

  async function create(e: SubmitEvent) {
    e.preventDefault()
    if (busy) return
    busy = true; error = ''
    try { await created(await api.createArticle({ name, type, after: from.after?.name, chapter, knownToAll, groups: $state.snapshot(shown) })) }
    catch (x) { error = (x as Error).message; busy = false }
  }
</script>

<Window title="New article" kind="fresh-article" {close}>
  {#if error}<div class="error" role="alert">{error}</div>{/if}
  <form id="{id}-f" class="fields" onsubmit={create}>
    <label class="wide">Name<input id="new-name" data-first bind:value={name} maxlength="120" autocomplete="off" required /></label>
    <label>Type<select id="new-type" bind:value={type}>{#each types as t (t)}<option>{t}</option>{/each}</select></label>
    {#if from.after}<p class="help">Goes after {from.after.name}.</p>
    {:else}<label>Chapter<select id="new-chapter" bind:value={chapter}>{#each book.chapters as c (c.slug)}<option>{c.title}</option>{/each}</select></label>{/if}
    <Access bind:all={knownToAll} bind:groups={shown} choices={groups} />
  </form>
  {#snippet footer()}<button class="save" form="{id}-f" disabled={busy}>Create and write</button>{/snippet}
</Window>
