<script lang="ts">
  import { isRule, linksIn, setShown } from './booklinks'
  import { refs } from './refs.svelte'
  import { aboutRule, rules } from './rules.svelte'

  // Under a text box: what players may see about each link in it to the DM's books or the rules.
  let { text = $bindable() }: { text: string } = $props()
  const links = $derived(linksIn(text).map((l) => {
    if (isRule(l)) {
      const r = rules.find(`${l.kind}:${l.name}`)[0]
      return { ...l, to: r && r.name.toLowerCase() !== l.words.toLowerCase() ? r.name : '', then: !r ? 'Not found in the free rules, so players only see the words' : `${aboutRule(r)}. ${l.show ? 'Players can open it' : 'Players only see the words'}` }
    }
    const at = refs.find(l.name)[0]
    return { ...l, to: l.words === l.name ? '' : l.name, then: !at ? 'Not found in the books on this computer, so players only see the words' : !l.show ? 'Players only see the words' : at.book.shareable ? 'Players can open it' : `Players see “${at.book.name}, PDF p. ${at.entry.page + 1}”` }
  }))
</script>

{#if links.length}
  <fieldset class="book-links"><legend>Links to your books and the rules</legend>
    <p class="help">Tick the ones players can see the source of, or open. Links with your own words start unticked, in case the source gives something away. So do creatures and magic items.</p>
    {#each links as l, n (n)}
      <label class="tick"><input type="checkbox" checked={l.show} onchange={(e) => (text = setShown(text, n, e.currentTarget.checked))} />
        <span><b>{l.words}</b>{#if l.to}, linked to {l.to}{/if} <span class="help">{l.then}</span></span></label>
    {/each}
  </fieldset>
{/if}
