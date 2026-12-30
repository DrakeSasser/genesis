<script lang="ts">
  import { onMount } from 'svelte'
  import { api, type DeleteEffect, type NamedId } from './api'
  import Window from './Window.svelte'
  import { world } from './world.svelte'

  // Deleting from the base. Groups that made it their own keep it, unless the DM says otherwise.
  let { article, deleted, close }: { /** Its id says what it is: an article, or a "map/…", "pin/…" or "beat/…". */ article: NamedId; deleted: () => Promise<void>; close: () => void } = $props()
  let effects = $state.raw<DeleteEffect[]>()
  let version = ''
  const what = $derived(article.id.startsWith('map/') ? 'map' : article.id.startsWith('pin/') ? 'pin' : article.id.startsWith('beat/') ? 'story beat' : 'article')
  let keep = $state<string[]>([])
  let error = $state('')
  let busy = $state(false)
  const own = $derived((effects ?? []).filter((e) => e.has === 'changed'))
  const learned = $derived((effects ?? []).filter((e) => e.has !== 'changed'))

  onMount(async () => { try { ({ groups: effects, version } = await api.deleteEffects(article.id)); keep = own.map((e) => e.id) } catch (e) { error = (e as Error).message } })
  async function go() {
    busy = true; error = ''
    try { await api.deleteArticle(article.id, $state.snapshot(keep), version); await deleted() } catch (e) { error = (e as Error).message; busy = false }
  }
</script>

{#snippet choice(e: DeleteEffect, about: string)}
  <label class="tick"><input type="checkbox" checked={keep.includes(e.id)} onchange={(x) => (keep = x.currentTarget.checked ? [...keep, e.id] : keep.filter((k) => k !== e.id))} /><span>{e.name} <span class="help">{about}</span></span></label>
{/snippet}

<Window title="Delete {article.name}?" kind="deleting" {close}>
  {#if error}<div class="error" role="alert">{error}</div>{/if}
  <p>{what === 'map' ? 'The map and its pins' : 'It'} will be gone from the base, and from every group except the ones you tick here.{what === 'story beat' ? ' What groups learned from it stays learned.' : ''}</p>
  {#if own.length + learned.length}
    <fieldset class="keepers"><legend>Who keeps it</legend>
      {#each own as e (e.id)}{@render choice(e, 'They have their own version')}{/each}
      {#each learned as e (e.id)}{@render choice(e, e.has === 'reached' ? 'They have reached it' : `They ${what === 'article' ? 'know' : 'can see'} this ${what}`)}{/each}
    </fieldset>
    <p class="help">Whoever keeps it has it as their own from now on, in the same place.{what === 'story beat' || !world.playerPage ? '' : ' Players see the change when you next publish.'}</p>
  {:else if effects}<p class="help">No group {what === 'story beat' ? 'has reached it' : what === 'article' ? 'knows it' : 'can see it'}.</p>{/if}
  {#snippet footer()}<button type="button" class="save" disabled={busy || !effects} onclick={go}>Delete</button><button type="button" class="quiet" onclick={close}>Cancel</button>{/snippet}
</Window>
