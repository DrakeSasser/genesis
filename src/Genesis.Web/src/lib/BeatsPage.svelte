<script lang="ts">
  import { tick } from 'svelte'
  import { api, type Beat, type BeatProgress, type NamedId } from './api'
  import Icon from './Icon.svelte'
  import { tip } from './tip'

  let { beats, groups, reach, edit, add, go, changed }: {
    beats: Beat[]; groups: NamedId[]
    /** Offer a beat's reveals to a group. */ reach: (b: Beat, group: string) => void
    edit: (b: Beat) => void; add: () => void; go: (article: string) => void; changed: () => Promise<void>
  } = $props()

  let error = $state('')
  let said = $state('')
  const day = (when: string) => new Date(when).toLocaleDateString(undefined, { day: 'numeric', month: 'short' })
  const nameOf = (id: string) => groups.find((g) => g.id === id)?.name ?? ''
  const things = (n: number) => `${n} ${n === 1 ? 'thing' : 'things'}`

  async function run(work: () => Promise<unknown>, message: string) {
    error = ''
    try { await work(); await changed(); said = message } catch (e) { error = (e as Error).message }
  }
  function mark(b: Beat, p: BeatProgress) {
    if (p.left) reach(b, p.group)
    else run(() => api.reachBeat(b.id, p.group, []), `${nameOf(p.group)} reached ${b.name}`)
  }
  async function move(b: Beat, by: number) {
    const to = beats.indexOf(b) + by
    await run(() => api.moveBeat(b.id, to), `${b.name} is now number ${to + 1}`)
    await tick()
    // Moving a card drops the keyboard's place, so put it back on the same button, or its neighbour at either end.
    const card = document.getElementById(b.id)
    const button = card?.querySelector<HTMLButtonElement>(by < 0 ? '.up' : '.down')
    ;(button?.disabled ? card?.querySelector<HTMLButtonElement>(by < 0 ? '.down' : '.up') : button)?.focus()
  }
</script>

<header class="intro-row">
  <h1>Story beats</h1>
  <button type="button" class="save" onclick={add}>New beat</button>
</header>
<p class="help">The moments when the party learns something, in the order you expect them. They can happen in any order. When a group reaches one, you choose what to reveal.</p>
{#if error}<div class="error" role="alert">{error}</div>{/if}
<span class="sr" role="status">{said}</span>

{#if !beats.length}
  <p class="empty">There are no beats yet. Start with the first thing your party will find out.</p>
{/if}
<ol class="line">
  {#each beats as b, n (b.id)}
    <li id={b.id} class={{ done: groups.length > 0 && b.progress.every((p) => p.when) }}>
      <div class="what">
        <h2>{b.name}</h2>
        <div class="acts">
          <button type="button" class="tog up" aria-label="Move {b.name} up" disabled={n === 0} onclick={() => move(b, -1)} {@attach tip('Move up')}><Icon name="up" /></button>
          <button type="button" class="tog down" aria-label="Move {b.name} down" disabled={n === beats.length - 1} onclick={() => move(b, 1)} {@attach tip('Move down')}><Icon name="down" /></button>
          <button type="button" class="quiet" aria-label="Edit {b.name}" onclick={() => edit(b)}>Edit</button>
        </div>
      </div>
      {#if b.place}<p>Happens in <button type="button" class="text" onclick={() => go(b.place!.id)}>{b.place.name}</button></p>{/if}
      {#if b.note}<p class="note">{b.note}</p>{/if}
      {#if b.reveals.length}
        <details open={b.reveals.length <= 4}>
          <summary>Reveals {things(b.reveals.length)}</summary>
          <ul>{#each b.reveals as r, i (i)}
            <li>{#if r.missing}<mark>No longer exists</mark> {r.name}{:else}{r.name}{#if r.text}<span class="ctx">DM only: {r.text}</span>{/if}{/if}</li>
          {/each}</ul>
        </details>
      {:else}<p class="empty">Reveals nothing yet.</p>{/if}
      {#if groups.length}
        <h3 id="{b.id}-g">Which player groups have reached this?</h3>
        <ul class="marks" aria-labelledby="{b.id}-g">
          {#each b.progress as p (p.group)}
            <li class={{ reached: p.when }}>
              <b>{nameOf(p.group)}</b>
              {#if p.when}
                <span>✓ Reached {day(p.when)}</span>{#if p.here}<mark>Here now</mark>{/if}
                {#if p.left}<button type="button" class="quiet" onclick={() => reach(b, p.group)}>Reveal {p.left} more</button>{/if}
                <button type="button" class="text" aria-label="{nameOf(p.group)} hasn't reached {b.name} after all" onclick={() => run(() => api.unreachBeat(b.id, p.group), `${nameOf(p.group)} hasn't reached ${b.name}. What they learned stays learned.`)}
                  {@attach tip('Clear this mark. What they learned stays learned.')}>Undo</button>
              {:else}
                <button type="button" class="quiet" aria-label="{nameOf(p.group)} reached {b.name}" onclick={() => mark(b, p)}>Mark reached</button>
                {#if !p.left && b.reveals.length}<span class="empty">This group already knows everything listed here</span>{/if}
              {/if}
            </li>
          {/each}
        </ul>
      {/if}
    </li>
  {/each}
</ol>
{#if beats.length && !groups.length}<p class="help">Add a group in <b>Players</b> to track how far they have got.</p>{/if}
