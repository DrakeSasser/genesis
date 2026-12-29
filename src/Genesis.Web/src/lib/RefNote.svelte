<script lang="ts">
  import { about, refs, type RefAt } from './refs.svelte'

  // At the end of an article: the entry in the DM's own books that it is.
  let { name, shown, open }: { name: string; /** Players can see the source. */ shown: boolean; open: (name: string, at?: RefAt) => void } = $props()
  const at = $derived(refs.find(name)[0])
</script>

<div class="on-map in-book">
  <h6>From your books <small>{!shown || !at ? 'Only you' : at.book.shareable ? 'Players can open this' : 'Players see the book and page'}</small></h6>
  <p><button type="button" class="text" onclick={() => open(name, at)}>{at?.entry.name ?? name}</button></p>
  {#if at}<p class="help">{about(at)}</p>{#if at.entry.start}<p>{at.entry.start}</p>{/if}{:else}<p class="help">Not found in the books on this computer.</p>{/if}
</div>
