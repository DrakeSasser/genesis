<script lang="ts">
  import type { NamedId } from './api'
  import { norm } from './markdown'

  let { names, label, pick }: { names: NamedId[]; label: string; pick: (a: NamedId) => void } = $props()
  let query = $state('')
  let at = $state(0)
  let open = $state(false)
  const id = $props.id()
  const hits = $derived.by(() => {
    const q = norm(query)
    const rank = (n: NamedId) => (norm(n.name).startsWith(q) ? 0 : (' ' + norm(n.name)).includes(' ' + q) ? 1 : 2)
    return q ? names.filter((n) => norm(n.name).includes(q)).sort((a, b) => rank(a) - rank(b)).slice(0, 7) : []
  })
  const showing = $derived(open && hits.length > 0)

  function choose(a: NamedId) { query = ''; open = false; at = 0; pick(a) }
  function key(e: KeyboardEvent) {
    if (e.key === 'Enter') { e.preventDefault(); if (showing) choose(hits[at]) } // never submits the form around it
    else if (!showing) return
    else if (e.key === 'ArrowDown') { e.preventDefault(); at = (at + 1) % hits.length }
    else if (e.key === 'ArrowUp') { e.preventDefault(); at = (at + hits.length - 1) % hits.length }
    else if (e.key === 'Escape') { e.preventDefault(); open = false }
  }
</script>

<div class="picker">
  <input type="text" role="combobox" aria-label={label} placeholder="Type an article's name" autocomplete="off" aria-expanded={showing} aria-controls="{id}-list" aria-autocomplete="list"
    aria-activedescendant={showing ? `${id}-${at}` : undefined} bind:value={query} oninput={() => { open = true; at = 0 }} onkeydown={key} onblur={() => (open = false)} />
  <ul id="{id}-list" class="suggest" role="listbox" aria-label={label} hidden={!showing}>
    {#each hits as h, i (h.id)}
      <!-- svelte-ignore a11y_click_events_have_key_events -->
      <li id="{id}-{i}" role="option" aria-selected={i === at} class={{ on: i === at }} onmousedown={(e) => { e.preventDefault(); choose(h) }}>{h.name}</li>
    {/each}
  </ul>
  {#if open && query.trim() && !hits.length}<p class="help">No article matches that.</p>{/if}
</div>
