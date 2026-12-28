<script lang="ts">
  import { onMount, type Snippet } from 'svelte'
  import HelpPlayer from './HelpPlayer.svelte'

  let { comments = true, back, intro, more }: {
    comments?: boolean; back: () => void; /** What the DM's page says first. */ intro?: string; /** The DM's half. Not in the player's page at all. */ more?: Snippet
  } = $props()
  let root: HTMLElement
  let list = $state<{ id: string; name: string }[]>([])
  onMount(() => { list = [...root.querySelectorAll('section[id^="help-"]')].map((s) => ({ id: s.id, name: s.querySelector('h2')!.textContent! })) })
</script>

<div bind:this={root}>
  <header class="intro-row"><h1>How to use this</h1><button type="button" class="quiet" onclick={back}>Back to the book</button></header>
  {#if intro}<p class="help">{intro}</p>{/if}
  <nav class="jump" aria-label="On this page"><ul>{#each list as s (s.id)}<li><a href="#{s.id}">{s.name}</a></li>{/each}</ul></nav>
  <HelpPlayer {comments} />
  {@render more?.()}
  <p class="help credit">Examples are set in Barovia, from <i>Curse of Strahd</i> by Wizards of the Coast. The text here is our own.</p>
</div>
