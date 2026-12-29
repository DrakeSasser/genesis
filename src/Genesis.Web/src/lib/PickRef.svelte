<script lang="ts">
  import { about, refs } from './refs.svelte'

  /** Which entry in the DM's books an article is. */
  let { value = $bindable(), show = $bindable(), name }: { value: string; /** Players can see the source. */ show: boolean; /** The article's name, for a first guess. */ name: string } = $props()
  let query = $state('')
  let at = $state(0)
  let open = $state(false)
  const id = $props.id()
  const hits = $derived(refs.search(query, 7))
  const showing = $derived(open && hits.length > 0)
  const guess = $derived(value ? undefined : refs.guess(name))
  const now = $derived(value ? refs.find(value)[0] : undefined)

  function choose(n: string) { value = n; query = ''; open = false; at = 0 }
  function key(e: KeyboardEvent) {
    if (e.key === 'Enter') { e.preventDefault(); if (showing) choose(hits[at].entry.name) }
    else if (!showing) return
    else if (e.key === 'ArrowDown') { e.preventDefault(); at = (at + 1) % hits.length }
    else if (e.key === 'ArrowUp') { e.preventDefault(); at = (at + hits.length - 1) % hits.length }
    else if (e.key === 'Escape') { e.preventDefault(); open = false }
  }
</script>

<div class="wide pickref">
  <span class="cap" id="{id}-l">In your books</span>
  {#if value}<p class="chosen"><b>{value}</b> <span class="help">{now ? about(now) : 'Not found on this computer'}</span> <button type="button" class="text" onclick={() => (value = '')}>Remove</button></p>
    <label class="tick"><input type="checkbox" bind:checked={show} /><span>{now?.book.shareable ? 'Let players open it, at the end of the article' : 'Show players the book and page, at the end of the article'}</span></label>
  {:else}
    {#if guess}<p class="chosen">Is this <b>{guess.entry.name}</b>? <span class="help">{about(guess)}</span> <button type="button" class="text" onclick={() => choose(guess.entry.name)}>Yes, link it</button></p>{/if}
    <div class="picker">
      <input type="text" role="combobox" aria-labelledby="{id}-l" placeholder="Search your books" autocomplete="off" aria-expanded={showing} aria-controls="{id}-list" aria-autocomplete="list"
        aria-activedescendant={showing ? `${id}-${at}` : undefined} bind:value={query} oninput={() => { open = true; at = 0 }} onkeydown={key} onblur={() => (open = false)} />
      <ul id="{id}-list" class="suggest" role="listbox" aria-labelledby="{id}-l" hidden={!showing}>
        {#each hits as h, i (h.book.id + h.entry.id)}
          <!-- svelte-ignore a11y_click_events_have_key_events -->
          <li id="{id}-{i}" role="option" aria-selected={i === at} class={{ on: i === at }} onmousedown={(e) => { e.preventDefault(); choose(h.entry.name) }}>{h.entry.name} <span class="help">{about(h)}</span></li>
        {/each}
      </ul>
    </div>
  {/if}
</div>
