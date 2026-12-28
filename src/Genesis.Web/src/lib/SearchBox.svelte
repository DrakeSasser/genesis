<script lang="ts">
  import type { Book } from './api'
  import { buildIndex, search } from './markdown'

  let { book }: { book: Book } = $props()
  let query = $state('')
  let searching = $state(false)
  let root: HTMLElement
  const index = $derived(buildIndex(book))
  const hits = $derived(search(index, query))
</script>

<svelte:window onclick={(e) => { if (!root.contains(e.target as Node)) searching = false }} />

<div class="find" bind:this={root}>
  <input id="search" type="search" placeholder="Search the book" aria-label="Search the book" autocomplete="off" bind:value={query}
    onfocus={() => (searching = true)} oninput={() => (searching = true)} onkeydown={(e) => { if (e.key === 'Escape') searching = false }} />
  {#if searching && query.trim()}
    <div class="hits">
      {#each hits as h (h.anchor)}<a href="#{h.anchor}" onclick={() => (searching = false)}><b>{h.name}</b>{h.snippet}</a>
      {:else}<p>Nothing found in this version.</p>{/each}
    </div>
  {/if}
</div>
