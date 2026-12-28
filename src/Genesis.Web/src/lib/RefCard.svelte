<script lang="ts">
  import { api, type RefEntry } from './api'
  import Icon from './Icon.svelte'
  import PagePart from './PagePart.svelte'
  import { about, pageOf, refs, type RefAt } from './refs.svelte'
  import { tip } from './tip'
  import Window from './Window.svelte'

  let { name, first, library, edit, close }: {
    /** What to look up. */ name: string; /** Which one, when that is already known. */ first?: RefAt; /** Opens the page of books. */ library: () => void
    /** For Build: opens an entry for changes. */ edit?: (at: RefAt) => void; close: () => void
  } = $props()

  const KEY = 'genesis-ref-text'
  const all = $derived.by(() => { const found = refs.find(first?.entry.name ?? name); return first && !found.some((f) => f.entry.id === first.entry.id && f.book.id === first.book.id) ? [first, ...found] : found })
  // svelte-ignore state_referenced_locally
  let n = $state(Math.max(0, first ? all.findIndex((f) => f.entry.id === first!.entry.id && f.book.id === first!.book.id) : 0))
  const at = $derived(all[Math.min(n, all.length - 1)])
  let entry = $state.raw<RefEntry>()
  let words = $state(read())
  let page = $state<number>()
  let error = $state('')
  let said = $state('')

  function read() { try { return localStorage.getItem(KEY) === '1' } catch { return false } }
  function show(text: boolean) { words = text; page = undefined; try { if (text) localStorage.setItem(KEY, '1'); else localStorage.removeItem(KEY) } catch { /* until it closes */ } }
  $effect(() => {
    const [b, e] = [at?.book.id, at?.entry.id]
    entry = undefined; page = undefined; error = ''
    if (b && e) api.reference(b, e).then((r) => { if (at?.entry.id === e) entry = r }, (x: Error) => (error = x.message))
  })
  async function copy() {
    const link = `[[ref:${at.entry.name}]]`
    try { await navigator.clipboard.writeText(link); said = 'Copied. Paste it into any article' } catch { said = `Type ${link} in an article` }
  }
</script>

<Window title={at?.entry.name ?? name} kind="refcard" light {close}>
  {#if error}<div class="error" role="alert">{error}</div>{/if}
  {#if at}
    <p class="help">{about(at)}</p>
    <div class="seg refbar">
      <div class="seg" role="group" aria-label="How to show it">
        <button type="button" class="quiet" aria-pressed={!words && page === undefined} onclick={() => show(false)} {@attach tip('As it looks in the book')}>Entry</button>
        <button type="button" class="quiet" aria-pressed={words && page === undefined} onclick={() => show(true)} {@attach tip('Only the words, in your own font and size')}>Text</button>
        <button type="button" class="quiet" aria-pressed={page !== undefined} onclick={() => (page ??= at.entry.page)} {@attach tip('The whole page, and the ones around it')}>Page</button>
      </div>
      {#if all.length > 1}<select aria-label="Other entries with this name" value={String(Math.min(n, all.length - 1))} onchange={(e) => (n = Number(e.currentTarget.value))}>{#each all as a, i (a.book.id + a.entry.id)}<option value={String(i)}>{about(a)}</option>{/each}</select>{/if}
      {#if page !== undefined}
        <div class="seg turn"><button type="button" class="sq quiet" aria-label="Previous page" disabled={page <= 0} onclick={() => page!--} {@attach tip('Previous page')}><Icon name="left" /></button>
          <span role="status">{pageOf(at.book, page)}</span>
          <button type="button" class="sq quiet" aria-label="Next page" disabled={page >= at.book.pages - 1} onclick={() => page!++} {@attach tip('Next page')}><Icon name="right" /></button></div>
      {/if}
    </div>
    {#if page !== undefined}<PagePart book={at.book.id} area={{ page, x: 0, y: 0, w: 1, h: 1 }} label="{at.book.name}, {pageOf(at.book, page)}. Choose Text to read an entry as words." />
    {:else if !entry}<p class="help">Opening it.</p>
    {:else if words}<div class="words">{#each entry.text.split('\n\n') as t, i (i)}<p>{t}</p>{:else}<p class="empty">There are no words to show. Look at the page instead.</p>{/each}</div>
      <p class="help">Taken from the page by computer, so check anything that looks odd.</p>
    {:else}{#each entry.areas as a, i (i)}<PagePart book={at.book.id} area={a} most={1.9} label={i ? 'More of this entry' : `${at.entry.name}, as it looks in the book. Choose Text to read it as words.`} />{/each}{/if}
  {:else if refs.books.length}<p>There's nothing called <b>{name}</b> in your books. It may have been renamed, or the book may not be on this computer.</p>
  {:else}<p>You haven't added any books on this computer yet.</p>{/if}
  {#snippet footer()}
    {#if at}<button type="button" class="quiet" onclick={copy} {@attach tip('Copies a link you can paste into any article')}>Copy link</button><span role="status">{said}</span>
      {#if edit}<button type="button" class="quiet" onclick={() => edit(at)} {@attach tip('Fix its name, kind, or the part of the page it covers')}>Fix this entry</button>{/if}
    {:else}<button type="button" class="save" onclick={library}>Open references</button>{/if}
  {/snippet}
</Window>
