<script lang="ts">
  import { onMount } from 'svelte'
  import { api, type GroupPreview } from './api'

  let { view, close }: { view: (groups: GroupPreview[], published: boolean) => void; close: () => void } = $props()

  let groups = $state.raw<GroupPreview[]>()
  let published = $state(false)
  let error = $state('')

  onMount(async () => {
    try { ({ groups, published } = await api.publishPreview()) } catch (e) { error = (e as Error).message }
  })
</script>

<section class="editor qa" aria-label="QA">
  <header><h1>QA</h1><button type="button" class="quiet" onclick={close}>Close</button></header>
  {#if error}<div class="error" role="alert">{error}</div>{/if}
  <div class="scroll">
    <div class="group">
      <h2>Player view</h2>
      <p>Opens the real page your players get, so you can read through it as they would. Nothing you do there changes your world.</p>
      {#if groups?.length === 0}<p>There are no groups yet. Add one in <b>Players</b> first.</p>{/if}
      {#each groups ?? [] as g (g.id)}
        {#if g.blocked.length}<div class="error"><b>{g.name} can't be published yet</b><ul>{#each g.blocked as b (b)}<li>{b}</li>{/each}</ul></div>{/if}
      {/each}
      <button type="button" class="save" disabled={!groups?.length} onclick={() => view(groups!, published)}>Enable player view</button>
    </div>
  </div>
</section>
