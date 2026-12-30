<script lang="ts">
  import { api, type SiteStatus } from './api'
  import { rules } from './rules.svelte'
  import type { CommentsState } from './comments.svelte'
  import { setWorlds, world } from './world.svelte'

  let { site, comments, changed, sent, turnComments }: {
    site?: SiteStatus; comments: CommentsState; changed: () => Promise<void>; sent: () => void; turnComments: (on: boolean) => Promise<void>
  } = $props()
  let busy = $state(false)
  let error = $state('')
  let status = $state('')
  const time = (when: string) => new Date(when).toLocaleString(undefined, { day: 'numeric', month: 'short', hour: 'numeric', minute: '2-digit' })

  async function turn(on: boolean) {
    if (busy) return
    if (!on && !confirm("Turn off comments? Players won't be able to read or write them. They come back if you turn them on again.")) return
    busy = true; error = ''; status = ''
    try { await turnComments(on); status = on ? 'Players can comment now' : 'Comments are off' } catch (e) { error = (e as Error).message }
    busy = false
  }
  async function share(which: 'monsters' | 'items', on: boolean) {
    error = ''
    const next = { ...rules.sharing, [which]: on }
    try {
      const r = await api.shareRules(next)
      rules.sharing = next
      status = on ? 'Players can look them up now' : "Players can't look them up any more"
      await changed()
      if (r.published) sent()
    } catch (e) { rules.sharing = { ...rules.sharing }; error = (e as Error).message }
  }
  async function page(on: boolean) {
    busy = true; error = ''; status = ''
    try { setWorlds(await api.usePlayerPage(on)); await changed(); status = on ? 'Added. Connect it next' : 'This world has no player page now' } catch (e) { error = (e as Error).message }
    busy = false
  }
  async function again() {
    error = ''
    try { await api.sendSite() } catch (e) { error = (e as Error).message }
    sent()
  }
</script>

{#if error}<div class="error" role="alert">{error}</div>{/if}
{#if !world.playerPage}
<div class="group">
  <h2>No player page</h2>
  <p>This world is only on your screen. Groups, story beats, reveals and maps all work. They keep track of what each group knows, and nothing is sent anywhere.</p>
  <p>A player page lets everyone read what they've learned on their own phone. It's worth it for a long campaign. Each world with one needs its own site on Cloudflare, which is free, and you publish your changes to it.</p>
  <button type="button" class="quiet" disabled={busy} onclick={() => page(true)}>Add a player page</button>
</div>
{:else}
<div class="group">
  <h2>Live updates</h2>
  {#if !site || site.state === 'off'}
    <p><b>Off.</b> To let Genesis send changes to your players by itself, run <code>connect-cloudflare.cmd</code> once, then reload this page. Until then, upload the site folder yourself.</p>
  {:else}
    <p><b>{site.state === 'failed' ? 'Not sent.' : site.state === 'sending' ? 'Sending now.' : 'On.'}</b> {site.message ?? ''}</p>
    <p class="link"><code>{site.address}</code></p>
    {#if site.sent}<p>Last sent {time(site.sent)}.</p>{/if}
    {#if site.state === 'failed'}<button type="button" class="quiet" onclick={again}>Send again</button>{/if}
  {/if}
</div>
<div class="group">
  <h2>Player comments</h2>
  {#if comments === 'off'}<p>Connect live updates first. Until then, only you can write comments.</p>
  {:else if comments === 'loading'}<p>Checking.</p>
  {:else if comments === 'ready'}
    <p><b>Players can't comment yet.</b> Turning this on uses a small database in your Cloudflare account, which the free plan covers. Your own "Only you" comments never leave this computer.</p>
    <button type="button" class="save" disabled={busy} onclick={() => turn(true)}>{busy ? 'Turning on, this can take a minute' : 'Let players comment'}</button>
  {:else}
    <p><b>Players can comment.</b> {comments === 'offline' ? "Genesis can't reach the comments right now." : ''}</p>
    <button type="button" class="quiet" disabled={busy} onclick={() => turn(false)}>{busy ? 'Turning off' : 'Turn off comments'}</button>
  {/if}
</div>
{#if rules.ready}<div class="group">
  <h2>Rules for players</h2>
  <p>Players can look up the free D&D rules: conditions, spells, classes, equipment and the rest. These two are up to you.</p>
  <label class="tick"><input type="checkbox" checked={rules.sharing.items} onchange={(e) => share('items', e.currentTarget.checked)} /><span>Magic items</span></label>
  <label class="tick"><input type="checkbox" checked={rules.sharing.monsters} onchange={(e) => share('monsters', e.currentTarget.checked)} /><span>Creatures, with their stat blocks</span></label>
  <p class="help">Changes here reach players at once. While one is off, you can still let players open a single creature or item, by ticking its link under the text box when you edit an article.</p>
</div>{/if}
{#if world.all.length && !world.all.find((w) => w.id === world.id)?.site}<div class="group">
  <h2>Do without it</h2>
  <p>Nothing has been published from this world yet. If you run it from your own screen, you can put the player page away.</p>
  <button type="button" class="quiet" disabled={busy} onclick={() => page(false)}>Remove the player page</button>
</div>{/if}
{/if}
<p role="status">{status}</p>
