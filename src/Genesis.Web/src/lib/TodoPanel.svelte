<script lang="ts">
  import type { Todo, TodoPlace } from './api'
  import { norm } from './markdown'

  let { todos, fill, go, edit, close }: {
    todos: Todo[]; fill: (t: Todo) => void; go: (p: TodoPlace) => void; edit: (p: TodoPlace) => void; close: () => void
  } = $props()

  let query = $state('')
  const total = $derived(todos.reduce((n, t) => n + t.places.length, 0))
  const shown = $derived(todos.filter((t) => { const q = norm(query); return !q || norm(t.text).includes(q) || t.places.some((p) => norm(`${p.name} ${p.chapter ?? ''}`).includes(q)) }))
  /** By the chapter each one first appears in, in the book's order. */
  const chapters = $derived.by(() => {
    const m = new Map<string, Todo[]>()
    for (const t of shown) { const c = t.places[0].chapter ?? 'Not in the book yet'; m.set(c, [...(m.get(c) ?? []), t]) }
    return [...m]
  })
</script>

<section class="editor todos" aria-label="To-dos">
  <header><h1>To-dos</h1><button type="button" class="quiet" onclick={close}>Close</button></header>
  {#if todos.length}
    <input type="search" aria-label="Search to-dos" placeholder="Search {total} to-dos" bind:value={query} />
  {/if}
  <div class="scroll">
    {#each chapters as [chapter, list] (chapter)}
      <h2>{chapter}</h2>
      {#each list as t (t.text)}
        <div class="group">
          <div class="what"><mark>{t.text || 'No description'}</mark>
            <button type="button" class="quiet" aria-label="Fill in: {t.text}" onclick={() => fill(t)}>{t.places.length > 1 ? `Fill in ${t.places.length} places` : 'Fill in'}</button></div>
          <ul>
            {#each t.places as p (p.where + p.index)}
              <li>
                {#if p.anchor}<button type="button" class="text" aria-label="Show in the book: {p.name}" onclick={() => go(p)}>{p.name}</button>{:else}<b>{p.name}</b>{/if}
                <button type="button" class="text" aria-label="Edit {p.name}" onclick={() => edit(p)}>Edit</button>
                {#if p.before || p.after}<span class="ctx">{p.before}<mark>{t.text}</mark>{p.after}</span>{/if}
              </li>
            {/each}
          </ul>
        </div>
      {/each}
    {:else}<p>{todos.length ? 'No to-dos match that.' : 'Nothing left to do. Add one with the To-do button while editing, and it will be listed here.'}</p>{/each}
  </div>
</section>
