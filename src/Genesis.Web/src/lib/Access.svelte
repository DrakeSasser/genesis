<script lang="ts">
  import type { NamedId } from './api'

  let { all = $bindable(), groups = $bindable(), choices, had = [], what = 'article', some = false }: {
    /** Every group knows it from the start. */ all: boolean
    /** Ids of the groups that can see it. */ groups: string[]
    choices: NamedId[]; /** Who could see it when this was opened. */ had?: string[]
    what?: 'article' | 'map' | 'pin'; /** Leave out "All players", for something that belongs to one group. */ some?: boolean
  } = $props()

  const taken = $derived(choices.filter((c) => had.includes(c.id) && !groups.includes(c.id)))
</script>

<fieldset class="access">
  <legend>Who can see it</legend>
  <label><input type="checkbox" checked disabled />DM, always</label>
  {#if !some}<label><input type="checkbox" bind:checked={all} />All players</label>{/if}
  {#each choices as c (c.id)}
    <label><input type="checkbox" checked={all || groups.includes(c.id)} disabled={all}
      onchange={(e) => (groups = e.currentTarget.checked ? [...groups, c.id] : groups.filter((g) => g !== c.id))} />{c.name}</label>
  {/each}
  <p class="help" role="status">
    {#if taken.length && !all && what === 'article'}{taken.map((t) => t.name).join(' and ')} will also lose any DM-only parts of it they have learned.
    {:else if all || groups.length}Changes here reach players when you next publish. {what === 'map' ? 'Pins stay hidden until you show them.' : 'DM-only parts stay hidden.'}
    {:else}Only you can see it until you reveal it.{/if}
  </p>
</fieldset>
