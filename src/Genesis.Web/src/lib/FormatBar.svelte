<script lang="ts">
  import { tick } from 'svelte'
  import { address, type Style, type WebLink } from './format'
  import type { Size } from './marks'
  import type TextBox from './TextBox.svelte'
  import { tip } from './tip'

  let { box }: { box?: TextBox } = $props()
  let link = $state<WebLink>()
  let error = $state('')
  let row = $state<HTMLElement>()
  const styles: { kind: Style; face: string; name: string; keys?: string }[] = [
    { kind: 'bold', face: 'B', name: 'Bold', keys: 'Ctrl+B' },
    { kind: 'italic', face: 'I', name: 'Italics', keys: 'Ctrl+I' },
    { kind: 'underline', face: 'U', name: 'Underline', keys: 'Ctrl+U' },
    { kind: 'strike', face: 'S', name: 'Strikethrough' },
  ]
  const sizes: { to?: Size; face: string; name: string }[] = [
    { to: 'S', face: 'S', name: 'Small text' },
    { face: 'M', name: 'Normal text' },
    { to: 'L', face: 'L', name: 'Large text' },
    { to: 'XL', face: 'XL', name: 'Extra large text' },
  ]

  /** Opens the row for an address, filled in if the cursor is in a link already. */
  export async function startLink() {
    link = box?.webLinkHere(); error = ''
    await tick()
    row?.querySelector<HTMLInputElement>(link?.words || !link?.address ? '.web-to' : '.web-words')?.focus()
  }
  function add() {
    if (!link) return
    const to = address(link.address)
    if (!to) { error = "That isn't a web address. Try copying it from your browser."; row?.querySelector<HTMLInputElement>('.web-to')?.focus(); return }
    box?.putWebLink($state.snapshot(link), link.words, to)
    link = undefined
  }
  function keys(e: KeyboardEvent) {
    // Enter would save the article, and Escape would close it.
    if (e.key === 'Enter' && e.target instanceof HTMLInputElement) { e.preventDefault(); add() }
    if (e.key === 'Escape') { e.preventDefault(); e.stopPropagation(); link = undefined; box?.focus() }
  }
</script>

<div class="tools format" role="toolbar" aria-label="Text">
  <div>{#each styles as s (s.kind)}<button type="button" class={s.kind} aria-label={s.name} onclick={() => box?.dress(s.kind)} {@attach tip(`${s.name}${s.keys ? ` (${s.keys})` : ''}`)}>{s.face}</button>{/each}</div>
  <div role="group" aria-label="Text size"><span aria-hidden="true">Size</span>{#each sizes as s (s.face)}<button type="button" aria-label={s.name} onclick={() => box?.size(s.to)} {@attach tip(s.to ? `${s.name}. It still follows each reader's own text size` : 'Back to the usual size')}>{s.face}</button>{/each}</div>
  <div>
    <button type="button" onclick={() => box?.list('heading')} aria-label="Heading" {@attach tip('Makes this line a small heading, or ordinary text again')}>H</button>
    <button type="button" aria-label="Bullets" onclick={() => box?.list('bullets')} {@attach tip('Makes the selected lines a bulleted list, or ordinary text again')}><svg viewBox="0 0 24 24" aria-hidden="true"><path d="M9 6h11M9 12h11M9 18h11M4 6h.01M4 12h.01M4 18h.01" /></svg></button>
    <button type="button" aria-label="Numbers" onclick={() => box?.list('numbers')} {@attach tip('Makes the selected lines a numbered list, or ordinary text again')}>1.</button>
    <button type="button" aria-expanded={!!link} onclick={startLink} {@attach tip('Link to a website (Ctrl+K)')}>Web link</button>
  </div>
</div>
{#if link}
  <!-- svelte-ignore a11y_no_static_element_interactions -->
  <div class="weblink" bind:this={row} onkeydown={keys}>
    {#if error}<div class="error" role="alert">{error}</div>{/if}
    <label>Web address<input class="web-to" bind:value={link.address} inputmode="url" autocomplete="off" spellcheck="false" placeholder="www.example.com" /></label>
    <label>Words to show<input class="web-words" bind:value={link.words} autocomplete="off" placeholder="The address, if left empty" /></label>
    <button type="button" class="save" onclick={add}>Add link</button>
    <button type="button" class="quiet" onclick={() => { link = undefined; box?.focus() }}>Cancel</button>
  </div>
{/if}
