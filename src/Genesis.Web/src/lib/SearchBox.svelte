<script lang="ts">
  import type { Book } from './api'
  import { buildIndex, search } from './markdown'

  let { book, more }: { book: Book; /** For the DM: things found outside the book. */ more?: (query: string) => { name: string; about: string; open: () => void }[] } = $props()
  let query = $state('')
  let searching = $state(false)
  let root: HTMLElement
  const index = $derived(buildIndex(book))
  const hits = $derived(search(index, query))
  const others = $derived(more?.(query) ?? [])
</script>

<svelte:window onclick={(e) => { if (!root.contains(e.target as Node)) searching = false }} />

<div class="find" bind:this={root}>
  <input id="search" type="search" placeholder="Search the book" aria-label="Search the book" autocomplete="off" bind:value={query}
    onfocus={() => (searching = true)} oninput={() => (searching = true)} onkeydown={(e) => { if (e.key === 'Escape') searching = false }} />
  {#if searching && query.trim()}
    <div class="hits">
      {#each hits as h (h.anchor)}<a href="#{h.anchor}" onclick={() => (searching = false)}><b>{h.name}</b>{h.snippet}</a>
      {:else}{#if !others.length}<p>Nothing found in this version.</p>{/if}{/each}
      {#if others.length}<p class="lab-row">From your books</p>{#each others as o, i (i)}<button type="button" onclick={() => { (document.activeElement as HTMLElement | null)?.blur(); searching = false; o.open() }}><b>{o.name}</b>{o.about}</button>{/each}{/if}
    </div>
  {/if}
</div>
