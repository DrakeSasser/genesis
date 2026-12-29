<script lang="ts">
  import type { Book } from './api'
  import { buildIndex, norm, search } from './markdown'
  import { aboutRule, rules, type Rule } from './rules.svelte'

  // Finds things by name first: in the book, in the DM's own books and in the rules. Then where the book mentions the words.
  interface Hit { name: string; about: string; open: () => void }
  let { book, more, openRule, allRules }: {
    book: Book
    /** For the DM: things found in their own books. */ more?: (query: string) => Hit[]
    openRule: (r: Rule) => void
    /** Shows the rules page, which also looks in the rules' text. */ allRules: () => void
  } = $props()
  let query = $state('')
  let searching = $state(false)
  let root: HTMLElement
  const index = $derived(buildIndex(book))
  const hits = $derived(search(index, query))
  const named = $derived(hits.filter((h) => norm(h.name).includes(norm(query))))
  const mentions = $derived(hits.filter((h) => !named.includes(h)))
  const others = $derived([
    { from: 'From your books', hits: more?.(query) ?? [] },
    { from: 'From the rules', hits: rules.search(query, undefined, 4).map((r): Hit => ({ name: r.name, about: aboutRule(r), open: () => openRule(r) })) },
  ].filter((g) => g.hits.length))
  const label = $derived(rules.ready ? 'Search the book and rules' : 'Search the book')

  function go(open: () => void) { (document.activeElement as HTMLElement | null)?.blur(); searching = false; open() }
</script>

<svelte:window onclick={(e) => { if (!root.contains(e.target as Node)) searching = false }} />

<div class="find" bind:this={root}>
  <input id="search" type="search" placeholder={label} aria-label={label} autocomplete="off" bind:value={query}
    onfocus={() => (searching = true)} oninput={() => (searching = true)} onkeydown={(e) => { if (e.key === 'Escape') searching = false }} />
  {#if searching && query.trim()}
    <div class="hits">
      {#snippet article(h: (typeof hits)[number])}<a href="#{h.anchor}" onclick={() => (searching = false)}><b>{h.name}</b>{h.snippet}</a>{/snippet}
      {#each named as h (h.anchor)}{@render article(h)}{/each}
      {#each others as g (g.from)}<p class="lab-row">{g.from}</p>{#each g.hits as o, i (i)}<button type="button" onclick={() => go(o.open)}><b>{o.name}</b>{o.about}</button>{/each}{/each}
      {#if mentions.length}{#if named.length || others.length}<p class="lab-row">Mentioned in the book</p>{/if}{#each mentions as h (h.anchor)}{@render article(h)}{/each}{/if}
      {#if !hits.length && !others.length}<p>Nothing found in the book{rules.ready ? ', or in the names of the rules' : ''}.</p>{/if}
      {#if rules.ready}<button type="button" class="all" onclick={() => go(() => { rules.asked = query.trim(); allRules() })}>Search all the rules for “{query.trim()}”</button>{/if}
    </div>
  {/if}
</div>
