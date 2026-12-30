<script lang="ts">
  import type { Versioned } from './api'
  import { tip } from './tip'
  import { whose } from './words'

  // Says that something is a group's own version, or that groups have changed it, and goes there.
  let { of, changes, version }: { of: Versioned; /** Shows it next to the base. */ changes?: () => void; /** Opens a group's version, by its name. */ version?: (group: string) => void } = $props()
</script>

{#if of.version && changes}<button type="button" class={{ quiet: true, chip: true, clash: !!of.conflicts }} onclick={changes} {@attach tip(of.version === 'own' ? 'Only this group has this' : 'Compare it with the base')}>{of.version === 'own' ? 'Only theirs' : 'Changed for them'}{#if of.conflicts}: {of.conflicts} to decide{/if}</button>{/if}
{#if version}{#each of.versionsOf ?? [] as g (g)}<button type="button" class="quiet chip" onclick={() => version(g)} {@attach tip(`${g} have their own version. Your edits here still reach the parts they haven't changed`)}>{whose(g)} version</button>{/each}{/if}
