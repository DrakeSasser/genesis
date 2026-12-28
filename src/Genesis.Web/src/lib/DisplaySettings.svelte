<script lang="ts">
  import DisplayOptions from './DisplayOptions.svelte'
  import type { Colors } from './theme'

  // The player page's Display button. The DM has the same options under Settings.
  let { colors = $bindable() }: { colors: Colors } = $props()
  let open = $state(false)
  let top = $state(0)
  let root: HTMLElement

  /** The panel stays where it opened, so the size buttons don't move while the text around them grows. */
  function toggle() {
    top = root.closest('.bar')?.getBoundingClientRect().bottom ?? 0
    open = !open
  }
</script>

<svelte:window onclick={(e) => { if (!root.contains(e.target as Node)) open = false }} onkeydown={(e) => { if (e.key === 'Escape') open = false }} />

<div class="display" bind:this={root}>
  <button aria-expanded={open} onclick={toggle}>Display</button>
  {#if open}
    <div class="palette drop" role="group" aria-label="Display" style:top="{top}px" style:max-height="calc(100dvh - {top + 12}px)"><DisplayOptions bind:colors /></div>
  {/if}
</div>
