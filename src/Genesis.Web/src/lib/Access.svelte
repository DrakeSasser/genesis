<script lang="ts">
  import type { NamedId } from './api'
  import { world } from './world.svelte'

  let { all = $bindable(), groups = $bindable(), choices, had = [], what = 'article', some = false, only }: {
    /** Every group knows it from the start. */ all: boolean
    /** Ids of the groups that can see it. */ groups: string[]
    choices: NamedId[]; /** Who could see it when this was opened. */ had?: string[]
    what?: 'article' | 'map' | 'pin'; /** Leave out "All players", for something that belongs to one group. */ some?: boolean
    /** In one group's version: the only group there is to choose. `all` is whether they can see it. */ only?: NamedId
  } = $props()

  const reach = $derived(!world.playerPage ? '' : only ? 'Changes reach them when you next publish.' : 'Changes here reach players when you next publish.')
  const taken = $derived(choices.filter((c) => had.includes(c.id) && !groups.includes(c.id)))
</script>

<fieldset class="access">
  <legend>Who can see it</legend>
  <label><input type="checkbox" checked disabled />DM, always</label>
  {#if only}<label><input type="checkbox" bind:checked={all} />{only.name}</label>
  {:else}
  {#if !some}<label><input type="checkbox" bind:checked={all} />All players</label>{/if}
  {#each choices as c (c.id)}
    <label><input type="checkbox" checked={all || groups.includes(c.id)} disabled={all}
      onchange={(e) => (groups = e.currentTarget.checked ? [...groups, c.id] : groups.filter((g) => g !== c.id))} />{c.name}</label>
  {/each}
  {/if}
  <p class="help" role="status">
    {#if only}{all ? `${reach}${what === 'map' ? ' Pins stay hidden until you show them.' : ' DM-only parts stay hidden.'}` : `Hidden from ${only.name}.`}
    {:else if taken.length && !all && what === 'article'}{taken.map((t) => t.name).join(' and ')} will also lose any DM-only parts of it they have learned.
    {:else if all || groups.length}{reach} {what === 'map' ? 'Pins stay hidden until you show them.' : 'DM-only parts stay hidden.'}
    {:else}Only you can see it until you reveal it.{/if}
  </p>
</fieldset>
