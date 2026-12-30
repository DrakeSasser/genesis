<script lang="ts">
  import { onMount } from 'svelte'
  import type { GroupPreview } from './api'
  import { whose } from './words'
  import { world } from './world.svelte'

  let { groups, start, published, close }: { groups: GroupPreview[]; /** The group to open on. */ start?: string; published: boolean; close: () => void } = $props()

  // svelte-ignore state_referenced_locally
  let group = $state(groups.find((g) => g.id === start)?.id ?? groups[0].id)
  // svelte-ignore state_referenced_locally
  let when = $state<'now' | 'next'>(published ? 'now' : 'next')
  let size = $state<'computer' | 'phone'>('computer')
  let dialog: HTMLDialogElement
  onMount(() => dialog.showModal())

  // Another name for this computer. The browser treats it as a separate site, so the page keeps its own display settings,
  // and starts with the standard look like a player's would.
  const site = location.hostname === 'localhost' ? `http://127.0.0.1:${import.meta.env.DEV ? 5210 : location.port}` : location.origin
  const g = $derived(groups.find((x) => x.id === group)!)
</script>

<dialog bind:this={dialog} class="pv" aria-label="Player view" onclose={close}>
  <div class="strip">
    <b>Player view</b>
    {#if groups.length > 1}<label>Group <select bind:value={group}>{#each groups as x (x.id)}<option value={x.id}>{x.name}</option>{/each}</select></label>{:else}<span>{g.name}</span>{/if}
    {#if world.playerPage}<div class="seg" role="group" aria-label="Which version">
      <button type="button" aria-pressed={when === 'now'} disabled={!published} onclick={() => (when = 'now')}>What they have now</button>
      <button type="button" aria-pressed={when === 'next'} onclick={() => (when = 'next')}>After you publish</button>
    </div>{/if}
    <div class="seg sizes" role="group" aria-label="Screen size">
      <button type="button" aria-pressed={size === 'computer'} onclick={() => (size = 'computer')}>Computer</button>
      <button type="button" aria-pressed={size === 'phone'} onclick={() => (size = 'phone')}>Phone</button>
    </div>
    <!-- svelte-ignore a11y_autofocus -->
    <button type="button" class="exit" autofocus onclick={() => dialog.close()}>Exit player view</button>
  </div>
  {#if when === 'next' && g.blocked.length}<p class="say">{world.playerPage ? "This can't be published yet." : 'Something hidden would show here.'} {g.blocked.join('. ')}.</p>
  {:else if !world.playerPage}<p class="say">What {g.name} know so far. It's only on this screen, so you can turn it to them without showing your notes.</p>
  {:else if !published}<p class="say">You haven't published yet, so players have nothing. This is what they would get.</p>{/if}
  <div class={['stage', size]}>
    {#key group + when}<iframe title="{whose(g.name)} page" src="{site}/preview/{encodeURIComponent(group)}/{when}/"></iframe>{/key}
  </div>
</dialog>
