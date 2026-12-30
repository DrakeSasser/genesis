<script lang="ts">
  import type { Players, SiteStatus } from './api'
  import type { CommentsState } from './comments.svelte'
  import DisplayOptions from './DisplayOptions.svelte'
  import GroupSettings from './GroupSettings.svelte'
  import SiteSettings from './SiteSettings.svelte'
  import type { Colors } from './theme'
  import { tip } from './tip'
  import TypeSettings from './TypeSettings.svelte'
  import Window from './Window.svelte'

  let { start = 'display', colors = $bindable(), players, site, comments, changed, sent, turnComments, help, close }: {
    /** Which part to open on. */ start?: Part; colors: Colors; players?: Players; site?: SiteStatus; comments: CommentsState
    /** Groups were added, renamed or removed. */ changed: () => Promise<void>; /** Something may be on its way to the site. */ sent: () => void
    turnComments: (on: boolean) => Promise<void>; help: () => void; close: () => void
  } = $props()

  type Part = 'display' | 'groups' | 'types' | 'site'
  // svelte-ignore state_referenced_locally
  let part = $state<Part>(start)
  const parts: { id: Part; name: string; about: string }[] = [
    { id: 'display', name: 'Display', about: 'Text size, font and colors' },
    { id: 'groups', name: 'Groups', about: 'Add or rename player groups, and get their links' },
    { id: 'types', name: 'Article types', about: 'See the built-in types, and add your own' },
    { id: 'site', name: 'Player site', about: 'The connection to Cloudflare, comments, and which rules players can look up' },
  ]
</script>

<Window title="Settings" kind="settings" light {close}>
  <div class="halves">
    <div class="parts" role="group" aria-label="Settings">
      {#each parts as p (p.id)}<button type="button" aria-pressed={part === p.id} onclick={() => (part = p.id)} {@attach tip(p.about)}>{p.name}</button>{/each}
      <button type="button" class="help-link" onclick={help} {@attach tip('How to use Genesis. Opens as a page')}>Help</button>
    </div>
    <div class="part">
      {#if part === 'display'}<div class="palette"><DisplayOptions bind:colors /></div>
      {:else if part === 'groups'}<GroupSettings {players} {site} {changed} {sent} />
      {:else if part === 'types'}<TypeSettings {changed} />
      {:else}<SiteSettings {site} {comments} {changed} {sent} {turnComments} />{/if}
    </div>
  </div>
</Window>
