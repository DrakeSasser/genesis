<script lang="ts">
  import { presets, same, type Colors } from './theme'
  let { colors = $bindable() }: { colors: Colors } = $props()
</script>

<fieldset>
  <legend>Colors</legend>
  <div class="presets">
    {#each presets as p (p.name)}
      <button type="button" aria-pressed={same(p, colors)} onclick={() => (colors = { main: p.main, second: p.second })}>
        <span style:background="linear-gradient(110deg, {p.main} 50%, {p.second} 50%)"></span>{p.name}
      </button>
    {/each}
  </div>
  <div class="custom">
    <label>Main<input id="c-main" type="color" bind:value={colors.main} /></label>
    <label>Second<input id="c-second" type="color" bind:value={colors.second} /></label>
  </div>
</fieldset>
