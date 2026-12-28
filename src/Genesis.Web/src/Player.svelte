<script lang="ts">
  import { onMount } from 'svelte'
  import type { Book } from './lib/api'
  import BookView from './lib/BookView.svelte'
  import Contents from './lib/Contents.svelte'
  import Cover from './lib/Cover.svelte'
  import DisplaySettings from './lib/DisplaySettings.svelte'
  import PaneToggle from './lib/PaneToggle.svelte'
  import { hold, measureBar } from './lib/place'
  import Recent from './lib/Recent.svelte'
  import SearchBox from './lib/SearchBox.svelte'
  import { load } from './lib/theme'

  // book.json was filtered for this group before it was uploaded, so there is nothing here to hide.
  let book = $state.raw<Book>()
  let failed = $state('')
  let news = $state('')
  let colors = $state(load())
  let last = ''

  const EVERY = 20_000 // how often an open page looks for something new

  async function refresh() {
    try {
      const r = await fetch('./book.json', { cache: 'no-cache' })
      if (r.status === 404) { failed = 'This link no longer works. Ask your DM for a new one.'; return }
      if (!r.ok) throw new Error()
      const text = await r.text()
      failed = ''
      if (text === last) return
      const next: Book = JSON.parse(text)
      const seen = new Set(book?.recent.map((i) => i.when + i.anchor))
      const learned = book ? next.recent.filter((i) => !seen.has(i.when + i.anchor)) : []
      const back = hold()
      book = next; last = text
      if (learned.length) news = learned.length > 3 ? `${learned.length} new things` : learned.map((i) => i.name).join(', ')
      await back()
    } catch { if (!book) failed = "The book didn't load. Check your connection and reload the page." } // otherwise keep showing what is already here
  }

  onMount(() => {
    refresh().then(() => {
      if (book) document.title = book.title
      if (location.hash) document.getElementById(location.hash.slice(1))?.scrollIntoView()
    })
    const timer = setInterval(() => { if (document.visibilityState === 'visible') refresh() }, EVERY)
    return () => clearInterval(timer)
  })
</script>

<svelte:document onvisibilitychange={() => { if (document.visibilityState === 'visible') refresh() }} />

{#if failed}<p class="fatal" role="alert">{failed}</p>{/if}

{#if book}
  <header class="cover"><h1>{book.title}</h1>{#if book.cover}<Cover src="./{book.cover}" {colors} />{/if}</header>
  <div class="bar" {@attach measureBar}><div><PaneToggle /><SearchBox {book} /><DisplaySettings bind:colors /></div></div>
  <div class="view player">
    <Contents {book} />
    <main>
      {#if book.recent?.length}<Recent items={book.recent} />{/if}
      {#if book.chapters.length}<BookView {book} seams={false} open={() => {}} />
      {:else}<p class="empty">Nothing here yet. It fills in as you play.</p>{/if}
    </main>
  </div>
  <div class="toast" role="status">
    {#if news}<a href="#recent" onclick={() => (news = '')}><b>You learned something new:</b> {news}</a><button aria-label="Dismiss" onclick={() => (news = '')}>×</button>{/if}
  </div>
{/if}
