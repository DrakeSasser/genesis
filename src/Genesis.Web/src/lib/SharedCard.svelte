<script lang="ts">
  import type { SharedEntry } from './api'
  import { kindName } from './kinds'
  import Window from './Window.svelte'

  // For players: one entry from a book the DM has marked as shareable.
  let { entry, close }: { entry: SharedEntry; close: () => void } = $props()
  const KEY = 'genesis-shared-text'
  // About as big as it is on paper, and bigger with the reader's text size. On a phone that can be wider than the screen, so it scrolls.
  const least = $derived(entry.wide * 660 * (parseFloat(getComputedStyle(document.documentElement).fontSize) / 16))
  // svelte-ignore state_referenced_locally
  let words = $state(read() ?? (least > innerWidth - 60 && !!entry.text))
  function read() { try { const v = localStorage.getItem(KEY); return v === null ? null : v === '1' } catch { return null } }
  function show(text: boolean) { words = text; try { localStorage.setItem(KEY, text ? '1' : '0') } catch { /* until it closes */ } }
</script>

<Window title={entry.name} kind="refcard" light {close}>
  <p class="help">{entry.kind === 'section' ? '' : kindName[entry.kind] + ', '}{entry.book}, PDF p. {entry.page}</p>
  <div class="seg refbar"><div class="seg" role="group" aria-label="How to show it">
    <button type="button" class="quiet" aria-pressed={!words} onclick={() => show(false)}>Entry</button>
    <button type="button" class="quiet" aria-pressed={words} onclick={() => show(true)}>Text</button>
  </div></div>
  {#if words}<div class="words">{#each entry.text.split('\n\n') as t, i (i)}<p>{t}</p>{:else}<p class="empty">There are no words to show. Look at the page instead.</p>{/each}</div>
    <p class="help">Taken from the page by computer, so check anything that looks odd.</p>
  {:else}<!-- svelte-ignore a11y_no_noninteractive_tabindex -->
    <div class="shared" role="group" aria-label="Pictures of the entry" tabindex="0">{#each entry.files as f, i (f)}<img src="./{f}" style:min-width="{least}px" alt={i ? 'More of this entry' : `${entry.name}, as it looks in the book. Choose Text to read it as words.`} />{/each}</div>{/if}
</Window>
