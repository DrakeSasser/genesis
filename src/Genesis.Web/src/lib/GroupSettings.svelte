<script lang="ts">
  import { api, type GroupPreview, type Players, type SiteStatus } from './api'
  import { world } from './world.svelte'

  let { players, site, changed, sent }: {
    players?: Players; site?: SiteStatus; /** Groups were added, renamed or removed. */ changed: () => Promise<void>
    /** Something may be on its way to the site. */ sent: () => void
  } = $props()
  let adding = $state('')
  let error = $state('')
  let status = $state('')
  const live = $derived(!!site && site.state !== 'off')

  async function run(work: () => Promise<unknown>, done: string) {
    error = ''; status = ''
    try { await work(); status = done } catch (e) { error = (e as Error).message }
    await changed()
    sent()
  }
  async function copy(link: string) {
    try { await navigator.clipboard.writeText(link); status = 'Link copied' } catch { status = 'Select the link and copy it' }
  }
  function rename(g: GroupPreview, name: string) {
    if (name.trim() !== g.name) run(() => api.renameGroup(g.id, name), 'Renamed')
  }
  function add(e: SubmitEvent) {
    e.preventDefault()
    const name = adding
    run(async () => { await api.addGroup(name); adding = '' }, `${name} added. They know nothing yet.`)
  }
</script>

{#if error}<div class="error" role="alert">{error}</div>{/if}
{#each players?.groups ?? [] as g (g.id)}
  <div class="group">
    <input class="name" aria-label="Group name" value={g.name} maxlength="60" onchange={(e) => rename(g, e.currentTarget.value)} />
    <p>Knows {g.articles} {g.articles === 1 ? 'article' : 'articles'}.</p>
    {#if world.playerPage}<p class="link"><code>{site?.address ?? ''}/{g.link}/</code></p>{/if}
    <p class="link">
      {#if live}<button type="button" class="quiet" onclick={() => copy(`${site!.address}/${g.link}/`)}>Copy link</button>{/if}
      {#if world.playerPage}<button type="button" class="quiet" onclick={() => { if (confirm(`Give ${g.name} a new link? Their old one will stop working.`)) run(() => api.newLink(g.id), 'New link made') }}>New link</button>{/if}
      <button type="button" class="quiet" onclick={() => { if (confirm(`Delete ${g.name}, the record of what they have learned, and everything you changed only for them?`)) run(() => api.deleteGroup(g.id), `${g.name} deleted`) }}>Delete</button>
    </p>
  </div>
{:else}{#if players}<p>There are no groups yet. Add the first one here.</p>{/if}{/each}
<form class="new" onsubmit={add}><input id="g-new" aria-label="New group's name" placeholder="New group's name" bind:value={adding} maxlength="60" required /><button class="quiet">Add group</button></form>
<p role="status">{status}</p>
{#if world.playerPage}<p class="help">Anyone with a group's link can read that group's version, so share it only with them.</p>{/if}
