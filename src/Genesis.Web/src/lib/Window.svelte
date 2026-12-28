<script lang="ts">
  import { onMount, type Snippet } from 'svelte'

  let { title, kind = '', light = false, close, children, footer }: {
    title: string; /** A class for styling this one. */ kind?: string; /** Clicking outside closes it. Leave off if something typed could be lost. */ light?: boolean
    close: () => void; children: Snippet; footer?: Snippet
  } = $props()
  let dialog: HTMLDialogElement
  const id = $props.id()

  onMount(() => {
    const before = document.activeElement as HTMLElement | null
    dialog.showModal()
    dialog.querySelector<HTMLElement>('[data-first]')?.focus({ preventScroll: true })
    // The browser gives focus back when a dialog closes, but not when the page takes it away.
    return () => queueMicrotask(() => { if (document.activeElement === document.body && before?.isConnected) before.focus({ preventScroll: true }) })
  })
</script>

<!-- Escape and the Close button do the same as clicking outside. -->
<!-- svelte-ignore a11y_no_noninteractive_element_interactions -->
<dialog bind:this={dialog} class={['win', kind]} aria-labelledby="{id}-t" onclose={close} onpointerdown={(e) => { if (light && e.target === dialog) dialog.close() }}>
  <div class="frame">
    <header><h1 id="{id}-t">{title}</h1><button type="button" class="quiet" onclick={() => dialog.close()}>Close</button></header>
    <div class="scroll">{@render children()}</div>
    {#if footer}<footer>{@render footer()}</footer>{/if}
  </div>
</dialog>
