<script lang="ts">
  import { onMount } from 'svelte'
  import { api, type GroupPreview, type SiteStatus } from './api'

  let { site, changed, sent, close }: {
    site?: SiteStatus; /** Groups were added, renamed or removed. */ changed: () => Promise<void>
    /** Something may be on its way to the site. */ sent: () => void; close: () => void
  } = $props()
  let groups = $state<GroupPreview[]>([])
  let folder = $state('')
  let error = $state('')
  let status = $state('')
  let loaded = $state(false)
  let adding = $state('')
  const blocked = $derived(groups.some((g) => g.blocked.length))
  const live = $derived(!!site && site.state !== 'off')
  const news = (g: GroupPreview) => g.added.length + g.changed.length + g.removed.length

  async function load() {
    try { ({ folder, groups } = await api.publishPreview()) } catch (e) { error = (e as Error).message }
    loaded = true
  }
  onMount(load)

  async function run(work: () => Promise<unknown>, done = '', groupsChanged = false) {
    error = ''; status = ''
    try { await work(); status = done } catch (e) { error = (e as Error).message }
    await load()
    if (groupsChanged) await changed()
    sent()
  }

  async function copy(link: string) {
    try { await navigator.clipboard.writeText(link); status = 'Link copied' } catch { status = 'Select the link and copy it' }
  }
  function rename(g: GroupPreview, input: HTMLInputElement) {
    if (input.value.trim() === g.name) return
    run(() => api.renameGroup(g.id, input.value), 'Renamed', true)
  }
  function add(e: SubmitEvent) {
    e.preventDefault()
    const name = adding
    run(async () => { await api.addGroup(name); adding = '' }, `${name} added. They know nothing yet.`, true)
  }
</script>

<section class="editor publish" aria-label="Players">
  <header><h1>Players</h1><button type="button" class="quiet" onclick={close}>Close</button></header>
  {#if error}<div class="error" role="alert">{error}</div>{/if}
  <div class="scroll">
    {#if site?.state === 'off'}
      <div class="group"><b>Live updates are off.</b> To let Genesis send changes to your players by itself, run <code>connect-cloudflare.cmd</code> once, then reopen this. Until then, upload the site folder yourself.</div>
    {/if}
    {#each groups as g (g.id)}
      <div class="group">
        <input class="name" aria-label="Group name" value={g.name} maxlength="60" onchange={(e) => rename(g, e.currentTarget)} />
        {#if g.blocked.length}
          <div class="error"><b>Can't publish yet</b><ul>{#each g.blocked as b (b)}<li>{b}</li>{/each}</ul></div>
        {:else}
          <p>Knows {g.articles} {g.articles === 1 ? 'article' : 'articles'}.{g.published && !news(g) ? ' Up to date.' : ''}</p>
          {#if g.added.length}<p><b>Will newly see:</b> {g.added.join(', ')}</p>{/if}
          {#if g.changed.length}<p><b>Edited since you published:</b> {g.changed.join(', ')}</p>{/if}
          {#if g.removed.length}<p><b>Will disappear:</b> {g.removed.join(', ')}</p>{/if}
          {#if g.gaps.length}<p><b>To-dos will be cut out of:</b> {g.gaps.join(', ')}. Check those sentences still read well.</p>{/if}
        {/if}
        <p class="link"><code>{site?.address ?? ''}/{g.link}/</code></p>
        <p class="link">
          {#if live}<button type="button" class="quiet" onclick={() => copy(`${site!.address}/${g.link}/`)}>Copy link</button>{/if}
          <button type="button" class="quiet" onclick={() => { if (confirm(`Give ${g.name} a new link? Their old one will stop working.`)) run(() => api.newLink(g.id), 'New link made') }}>New link</button>
          <button type="button" class="quiet" onclick={() => { if (confirm(`Delete ${g.name}, and the record of what they have learned?`)) run(() => api.deleteGroup(g.id), `${g.name} deleted`, true) }}>Delete</button>
        </p>
      </div>
    {:else}{#if loaded && !error}<p>There are no groups yet.</p>{/if}{/each}
    <form class="new" onsubmit={add}><input id="g-new" aria-label="New group's name" placeholder="New group's name" bind:value={adding} maxlength="60" required /><button class="quiet">Add group</button></form>
    <p class="help">Anyone with a group's link can read that group's version, so share it only with them. Reveals are sent on their own. Publish sends your other edits.</p>
  </div>
  <footer>
    <button class="save" type="button" disabled={!groups.length || blocked} onclick={() => run(api.publish, live ? 'Published' : 'Done. Now upload the folder.')}>Publish</button>
    {#if site?.state === 'failed'}<button type="button" class="quiet" onclick={() => run(api.sendSite)}>Send again</button>{/if}
    <span role="status">{site?.state === 'failed' ? site.message : status}</span>
    {#if status.startsWith('Done')}<code class="path">{folder}</code>{/if}
  </footer>
</section>
