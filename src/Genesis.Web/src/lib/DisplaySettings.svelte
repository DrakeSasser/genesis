<script lang="ts">
  import ColorPicker from './ColorPicker.svelte'
  import { layout, narrowest, paneStep, sameLayout, setLayout, standardLayout, widest, type Layout } from './layout.svelte'
  import { hold } from './place'
  import { applyText, fonts, largest, loadFont, loadText, sameText, saveText, smallest, standardText, step, type TextStyle } from './text'
  import { apply, same, save, standard, type Colors } from './theme'

  let { colors = $bindable() }: { colors: Colors } = $props()
  let text = $state(loadText())
  let open = $state(false)
  let top = $state(0)
  let root: HTMLElement

  $effect(() => { const c = $state.snapshot(colors); apply(c); save(c) })

  /** Changes the text without losing the reader's place in the book. */
  async function set(change: Partial<TextStyle>) {
    if (change.font) await loadFont(change.font)
    const back = hold(true)
    text = { ...text, ...change }
    applyText(text)
    saveText(text)
    await back()
  }

  async function arrange(change: Partial<Layout>) {
    const back = hold(true)
    setLayout(change)
    await back()
  }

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
    <div class="palette" role="group" aria-label="Display" style:top="{top}px" style:max-height="calc(100dvh - {top + 12}px)">
      <fieldset>
        <legend>Text size</legend>
        <div class="size">
          <button type="button" aria-label="Smaller text" disabled={text.size <= smallest} onclick={() => set({ size: text.size - step })}><small>A</small></button>
          <output aria-live="polite">{text.size}%</output>
          <button type="button" aria-label="Larger text" disabled={text.size >= largest} onclick={() => set({ size: text.size + step })}>A</button>
        </div>
      </fieldset>
      <fieldset>
        <legend>Font</legend>
        <div class="fonts">
          {#each fonts as f (f.id)}
            <button type="button" aria-pressed={f.id === text.font} style:font-family={f.text} onclick={() => set({ font: f.id })}><b>{f.name}</b><span>{f.note}</span></button>
          {/each}
        </div>
      </fieldset>
      <fieldset class="layout">
        <legend>Line length</legend>
        <div class="two">
          <button type="button" aria-pressed={layout.lines === 'full'} onclick={() => arrange({ lines: 'full' })}>Fill the screen</button>
          <button type="button" aria-pressed={layout.lines === 'short'} onclick={() => arrange({ lines: 'short' })}>Shorter lines</button>
        </div>
      </fieldset>
      <fieldset class="layout">
        <legend>Contents width</legend>
        <div class="size">
          <button type="button" aria-label="Narrower contents" disabled={layout.hidden || layout.pane <= narrowest} onclick={() => arrange({ pane: Math.min(layout.pane, widest()) - paneStep })}>−</button>
          <output aria-live="polite">{layout.hidden ? 'Hidden' : `${layout.pane}%`}</output>
          <button type="button" aria-label="Wider contents" disabled={layout.hidden || layout.pane >= widest()} onclick={() => arrange({ pane: layout.pane + paneStep })}>+</button>
        </div>
      </fieldset>
      <ColorPicker bind:colors />
      <button type="button" class="reset" disabled={same(colors, standard) && sameText(text, standardText) && sameLayout(layout, standardLayout)} onclick={() => { colors = { ...standard }; setLayout({ ...standardLayout }); set(standardText) }}>Reset everything</button>
      <p>Only changes what you see, in this browser.</p>
    </div>
  {/if}
</div>
