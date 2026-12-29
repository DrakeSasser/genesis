<script lang="ts">
  import { linksIn, setShown } from './booklinks'
  import { refs } from './refs.svelte'

  // Under a text box: what players may see about each link to the DM's books in it.
  let { text = $bindable() }: { text: string } = $props()
  const links = $derived(linksIn(text).map((l) => ({ ...l, at: refs.find(l.name)[0] })))
</script>

{#if links.length}
  <fieldset class="book-links"><legend>Links to your books</legend>
    <p class="help">Tick the ones where players can see the source. Links with your own words start unticked, in case the source gives something away.</p>
    {#each links as l, n (n)}
      <label class="tick"><input type="checkbox" checked={l.show} onchange={(e) => (text = setShown(text, n, e.currentTarget.checked))} />
        <span><b>{l.words}</b>{#if l.words !== l.name}, linked to {l.name}{/if}
          <span class="help">{!l.at ? "Not found in the books on this computer, so players only see the words" : !l.show ? 'Players only see the words' : l.at.book.shareable ? 'Players can open it' : `Players see “${l.at.book.name}, PDF p. ${l.at.entry.page + 1}”`}</span></span></label>
    {/each}
  </fieldset>
{/if}
