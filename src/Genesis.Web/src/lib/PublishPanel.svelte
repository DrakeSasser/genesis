<script lang="ts">
  import { api, type Players, type SiteStatus } from './api'
  import { drawShared } from './bookfile'
  import { tip } from './tip'
  import Window from './Window.svelte'

  let { players, site, changed, sent, settings, close }: {
    players?: Players; site?: SiteStatus; changed: () => Promise<void>; /** The site is on its way. */ sent: () => void
    /** Opens the group settings. */ settings: () => void; close: () => void
  } = $props()
  let error = $state('')
  let done = $state(false)
  let busy = $state(false)
  const groups = $derived(players?.groups ?? [])
  const live = $derived(!!site && site.state !== 'off')

  async function publish() {
    if (busy) return
    busy = true; error = ''
    try {
      await drawShared()
      await api.publish()
      await changed()
      sent()
      if (live) return close() // the message at the bottom of the page takes over
      done = true
    } catch (e) { error = (e as Error).message }
    busy = false
  }
</script>

<Window title="Publish" kind="publish" light {close}>
  {#if error}<div class="error" role="alert">{error}</div>{/if}
  {#if done}
    <div class="group" role="status"><b>Done. Now upload this folder:</b> <code>{players?.folder}</code></div>
  {:else}
    <p>Sends every edit you've made to the groups below. Players aren't told, their pages just update.</p>
  {/if}
  {#each groups as g (g.id)}
    <div class="group">
      <h2>{g.name}</h2>
      {#if g.blocked.length}
        <div class="error"><b>Can't publish yet</b><ul>{#each g.blocked as b (b)}<li>{b}</li>{/each}</ul></div>
      {:else}
        {#if g.published && !(g.added.length + g.changed.length + g.removed.length)}<p>Up to date.</p>{/if}
        {#if g.added.length}<p><b>Will newly see:</b> {g.added.join(', ')}</p>{/if}
        {#if g.changed.length}<p><b>Edited since you published:</b> {g.changed.join(', ')}</p>{/if}
        {#if g.fromBase.some((n) => [...g.added, ...g.changed].includes(n))}<p class="help">From the base, not from their own version: {g.fromBase.filter((n) => [...g.added, ...g.changed].includes(n)).join(', ')}</p>{/if}
        {#if g.conflicts}<p>{g.conflicts} {g.conflicts === 1 ? 'place needs' : 'places need'} a decision between their version and the base. They keep theirs until then.</p>{/if}
        {#if g.removed.length}<p><b>Will disappear:</b> {g.removed.join(', ')}</p>{/if}
        {#if g.sources.length}<p><b>Will newly see these sources:</b> {g.sources.join('; ')}</p>{/if}
        {#if g.opens.length}<p><b>Will be able to open, from your books:</b> {g.opens.join('; ')}</p>{/if}
        {#if g.gaps.length}<p><b>To-dos will be cut out of:</b> {g.gaps.join(', ')}. Check those sentences still read well.</p>{/if}
      {/if}
    </div>
  {:else}{#if players}<p>There are no groups to publish to yet.</p>{/if}{/each}
  {#snippet footer()}
    {#if players && !groups.length}<button type="button" class="save" onclick={settings}>Add a group</button>
    {:else}
      <button type="button" class="save" disabled={busy || !players || groups.some((g) => g.blocked.length)} onclick={publish}>{busy ? 'Publishing' : 'Publish'}</button>
      <button type="button" class="quiet" onclick={settings} {@attach tip('Opens Settings, where you can add groups and copy their links')}>Groups and links</button>
    {/if}
  {/snippet}
</Window>
