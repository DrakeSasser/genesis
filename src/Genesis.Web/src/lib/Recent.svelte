<script lang="ts">
  import type { RecentItem } from './api'
  import Blocks from './Blocks.svelte'

  let { items }: { items: RecentItem[] } = $props()

  /** Things revealed together. A big batch, such as arriving somewhere new, is listed by name. */
  const reveals = $derived.by(() => {
    const groups = new Map<string, RecentItem[]>()
    for (const i of items) groups.set(i.when, [...(groups.get(i.when) ?? []), i])
    return [...groups].map(([when, list]) => ({ when, list }))
  })

  function day(when: string) {
    const then = new Date(when), days = Math.round((new Date().setHours(0, 0, 0, 0) - new Date(when).setHours(0, 0, 0, 0)) / 86400000)
    return days <= 0 ? 'Today' : days === 1 ? 'Yesterday' : then.toLocaleDateString(undefined, { month: 'long', day: 'numeric' })
  }
</script>

<section class="recent" id="recent" aria-label="Recently learned">
  <h2>Recently learned</h2>
  {#each reveals as r (r.when)}
    <div class="learned">
      <small>{day(r.when)}</small>
      {#if r.list.length > 3}
        <p>{#each r.list as i, n (n)}<a href="#{i.anchor}">{i.name}</a>{n < r.list.length - 1 ? ', ' : ''}{/each}</p>
      {:else}
        {#each r.list as i, n (n)}
          <h3><a href="#{i.anchor}">{i.name}</a></h3>
          <Blocks blocks={i.blocks} />
        {/each}
      {/if}
    </div>
  {/each}
</section>
