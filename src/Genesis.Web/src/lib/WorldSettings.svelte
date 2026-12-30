<script lang="ts">
  import { api } from './api'
  import { tip } from './tip'
  import { setWorlds, world, type WorldInfo } from './world.svelte'

  let { leaving, changed }: { /** Asks about anything unsaved. */ leaving: () => boolean; changed: () => Promise<void> } = $props()
  let error = $state('')
  let status = $state('')
  let making = $state('')
  let busy = $state(false)
  const articles = (n: number) => `${n} ${n === 1 ? 'article' : 'articles'}`

  async function open(id: string) {
    await api.openWorld(id)
    await api.worldReady(id)
    location.reload()
  }
  async function run(work: () => Promise<unknown>) {
    if (busy) return
    busy = true; error = ''; status = ''
    try { await work() } catch (e) { error = (e as Error).message }
    busy = false
  }
  const go = (w: WorldInfo) => { if (leaving()) run(async () => { status = `Opening ${w.title}`; await open(w.id) }) }
  function make(e: SubmitEvent) {
    e.preventDefault()
    if (leaving()) run(async () => { const { id } = await api.newWorld(making); status = `Opening ${making.trim()}`; await open(id) })
  }
  function rename(w: WorldInfo, name: string) {
    if (name.trim() !== w.title) run(async () => { setWorlds(await api.renameWorld(name)); await changed(); status = 'Renamed' })
  }
</script>

{#if error}<div class="error" role="alert">{error}</div>{/if}
<p>Each world is a book of its own. They all share your references, the rules and your display settings.</p>
<ul class="types worlds">
  {#each world.all as w (w.id)}
    <li>
      {#if w.id === world.id}<input class="name" aria-label="This world's name" value={w.title} maxlength="80" disabled={busy} onchange={(e) => rename(w, e.currentTarget.value)} />
      {:else}<b>{w.title}</b>{/if}
      {#if w.id === world.id}<span class="help">Open now</span>
      {:else}<button type="button" class="quiet" aria-label="Open {w.title}" disabled={busy} onclick={() => go(w)} {@attach tip('Closes this world and opens that one')}>Open</button>{/if}
      <span class="help wide">{articles(w.articles)}, {w.playerPage ? 'with a player page' : 'no player page'}. Kept in <code>{w.folder}</code></span>
    </li>
  {/each}
</ul>
<form class="new" onsubmit={make}><input id="w-new" aria-label="New world's name" placeholder="New world's name" bind:value={making} maxlength="80" autocomplete="off" required /><button class="quiet" disabled={busy} {@attach tip('Makes an empty book, and opens it')}>Start a world</button></form>
<p role="status">{status}</p>
<p class="help">A new world is just a book, with no page for players. If it grows into something they should read, add one under <b>Player site</b>. To get rid of a world, open another one, then delete its folder.</p>
