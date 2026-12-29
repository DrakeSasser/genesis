<script lang="ts">
  import { api, type Mode, type RefBook, type RefHit } from './api'
  import { forget } from './bookfile'
  import RefBookForm from './RefBookForm.svelte'
  import RefEntryForm from './RefEntryForm.svelte'
  import { about, refs, type RefAt } from './refs.svelte'
  import { rules, type Rule } from './rules.svelte'
  import RulesList from './RulesList.svelte'
  import { tip } from './tip'

  let { mode, changed, sent, open, openRule }: { /** Books are added and changed in Build. */ mode: Mode; /** What players can see may be different now. */ changed: () => Promise<void>; /** The site is on its way. */ sent: () => void; open: (at: RefAt) => void; openRule: (r: Rule) => void } = $props()

  const KEY = 'genesis-refs'
  let part = $state<'rules' | 'books'>(read())
  function read() { try { return localStorage.getItem(KEY) === 'books' ? 'books' : 'rules' } catch { return 'rules' } }
  function turn(to: typeof part) { part = to; try { localStorage.setItem(KEY, to) } catch { /* until the page closes */ } }

  $effect(() => { if (rules.asked) part = 'rules' })

  let query = $state('')
  let inText = $state.raw<RefHit[]>([])
  let adding = $state(false)
  let entering = $state.raw<RefBook>()
  let error = $state('')
  let timer = 0
  const byName = $derived(refs.search(query, 30))
  const more = $derived(inText.filter((h) => !byName.some((n) => n.book.id === h.book && n.entry.id === h.entry)))
  const kinds = ['monster', 'item', 'spell', 'section', 'table'] as const
  const plural = { monster: 'Creatures', item: 'Items', spell: 'Spells', section: 'Sections', table: 'Tables' }

  function look() {
    clearTimeout(timer)
    const q = query.trim()
    if (q.length < 3) { inText = []; return }
    timer = window.setTimeout(async () => { try { const h = await api.searchReferences(q); if (q === query.trim()) inText = h } catch (e) { error = (e as Error).message } }, 200)
  }
  function openHit(h: RefHit) {
    const book = refs.books.find((b) => b.id === h.book)
    const entry = book?.entries.find((e) => e.id === h.entry)
    if (book && entry) open({ book, entry })
  }
  async function run(work: () => Promise<unknown>) { error = ''; try { await work() } catch (e) { error = (e as Error).message } await refs.refresh() }
  function rename(b: RefBook) { const n = prompt('Name of the book', b.name)?.trim(); if (n && n !== b.name) run(() => api.renameReference(b.id, n)) }
  function remove(b: RefBook) { if (confirm(`Remove ${b.name} from Genesis? Links to it will stop opening${b.shareable ? ', for players as well' : ''}. Your original file isn't touched.`)) { forget(b.id); run(async () => { const r = await api.deleteReference(b.id); after(r.published) }) } }
  function after(published: boolean) { changed(); if (published) sent() }
  function share(b: RefBook, box: HTMLInputElement) {
    const on = box.checked
    if (!confirm(on ? `Let players open entries from ${b.name}?\n\nThey only get entries you link to, in text they can see. They never get the rest of the book.\n\nPlease check you're allowed to share it. Buying a book usually doesn't cover that.` : `Stop sharing ${b.name}? Players can't open its entries from now on. They still see its name and page.`)) { box.checked = !on; return }
    run(async () => { const r = await api.shareReference(b.id, on); after(r.published) })
  }
</script>

{#snippet listed(b: RefBook, k: (typeof kinds)[number], list: RefBook['entries'])}
  {#if list.length}<details><summary>{plural[k]} ({list.length})</summary>
    <ul class="ref-list">{#each k === 'section' ? list : list.toSorted((x, y) => x.name.localeCompare(y.name)) as e (e.id)}<li><button type="button" class="text" onclick={() => open({ book: b, entry: e })}>{e.name}</button> <span class="help">p. {e.page + 1}</span></li>{/each}</ul></details>{/if}
{/snippet}

<header class="intro-row">
  <h1>References</h1>
  {#if mode === 'build' && part === 'books'}<button type="button" class="save" onclick={() => (adding = true)} {@attach tip('Add a PDF, so you can look things up in it')}>Add a book</button>{/if}
</header>
<div class="seg which" role="group" aria-label="What to look in">
  <button type="button" class="quiet" aria-pressed={part === 'rules'} onclick={() => turn('rules')} {@attach tip('The free 2024 and 2014 rules, built in')}>Rules</button>
  <button type="button" class="quiet" aria-pressed={part === 'books'} onclick={() => turn('books')} {@attach tip('The PDFs you have added')}>Your books</button>
</div>
{#if part === 'rules'}<RulesList open={openRule} />{:else}
<p class="help">Your own books, to look things up in and link to. Players see a book's name and page where you link to it. They can only open a linked entry if you make its book shareable.</p>
{#if error}<div class="error" role="alert">{error}</div>{/if}

{#if refs.books.length}
  <input class="ref-search" type="search" placeholder="Search your books" aria-label="Search your books" autocomplete="off" bind:value={query} oninput={look} />
{:else}<p>{mode === 'build' ? 'There are no books here yet. Add one, and Genesis finds the items, creatures and sections in it.' : 'There are no books here yet. You can add one in Build.'}</p>{/if}

{#if query.trim()}
  <ul class="ref-hits" aria-label="Found by name">
    {#each byName as h (h.book.id + h.entry.id)}<li><button type="button" onclick={() => open(h)}><b>{h.entry.name}</b><span class="help">{about(h)}</span></button></li>{/each}
  </ul>
  {#if more.length}<h2>Found in the text</h2>
    <ul class="ref-hits">{#each more as h (h.book + h.entry)}<li><button type="button" onclick={() => openHit(h)}><b>{h.name}</b><span class="help">{h.before}<mark>{h.match}</mark>{h.after}</span></button></li>{/each}</ul>{/if}
  {#if !byName.length && !more.length}<p class="empty" role="status">Nothing found in your books.</p>{/if}
{:else}
  {#each refs.books as b (b.id)}
    <section class="group">
      <div class="what"><div><h2>{b.name}</h2><p class="help">{b.pages} pages, {b.entries.length.toLocaleString()} entries</p></div>
        {#if mode === 'build'}<div class="seg">
          <button type="button" class="quiet" onclick={() => (entering = b)} {@attach tip('Mark out something Genesis missed')}>Add an entry</button>
          <button type="button" class="quiet" aria-label="Rename {b.name}" onclick={() => rename(b)}>Rename</button>
          <button type="button" class="quiet" aria-label="Remove {b.name}" onclick={() => remove(b)}>Remove</button></div>{/if}</div>
      {#if mode === 'build'}<label class="tick" {@attach tip('Only entries you link to, in text they can see. Never the whole book')}><input type="checkbox" checked={b.shareable} onchange={(e) => share(b, e.currentTarget)} /><span>Shareable: players can open entries you link to</span></label>
      {:else if b.shareable}<p class="help">Shareable. Players can open entries you've linked to.</p>{/if}
      {#each kinds as k (k)}
        {@render listed(b, k, b.entries.filter((e) => e.kind === k))}
      {/each}
    </section>
  {/each}
{/if}

{/if}
{#if adding}<RefBookForm close={() => (adding = false)} saved={async () => { await refs.refresh(); adding = false }} />{/if}
{#if entering}<RefEntryForm book={entering} close={() => (entering = undefined)} saved={async () => { await refs.refresh(); entering = undefined }} />{/if}
