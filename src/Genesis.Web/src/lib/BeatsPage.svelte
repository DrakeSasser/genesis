<script lang="ts">
  import { tick } from 'svelte'
  import { api, type Beat, type BeatProgress, type Mode, type NamedId } from './api'
  import Icon from './Icon.svelte'
  import { tip } from './tip'
  import VersionChip from './VersionChip.svelte'
  import { whose } from './words'

  let { beats, mode, groups, group, version, changes, showVersion, reach, edit, add, go, changed }: {
    beats: Beat[]; /** Build is for planning beats. Play is for reaching them, and shows only the group at the table. */ mode: Mode
    groups: NamedId[]; /** The group at the table. */ group?: NamedId
    /** The group whose version this is, in Build. */ version?: NamedId; /** Shows a beat next to the base's. */ changes: (id: string) => void; showVersion: (group: string) => void
    /** Offer a beat's reveals to that group. */ reach: (b: Beat) => void
    edit: (b: Beat) => void; add: () => void; go: (article: string) => void; changed: () => Promise<void>
  } = $props()

  let error = $state('')
  let said = $state('')
  const day = (when: string) => new Date(when).toLocaleDateString(undefined, { day: 'numeric', month: 'short' })
  const at = (b: Beat) => b.progress.find((p) => p.group === group?.id)
  const reachedBy = (b: Beat) => (version ? [version] : groups).filter((g) => b.progress.some((p) => p.group === g.id && p.when)).map((g) => g.name)
  const done = (b: Beat) => (mode === 'play' ? !!at(b)?.when : groups.length > 0 && b.progress.every((p) => p.when))
  const things = (n: number) => `${n} ${n === 1 ? 'thing' : 'things'}`

  async function run(work: () => Promise<unknown>, message: string) {
    error = ''
    try { await work(); await changed(); said = message } catch (e) { error = (e as Error).message }
  }
  function mark(b: Beat, p: BeatProgress) {
    if (p.left) reach(b)
    else run(() => api.reachBeat(b.id, p.group, []), `${group!.name} reached ${b.name}`)
  }
  async function move(b: Beat, by: number) {
    const to = beats.indexOf(b) + by
    await run(() => api.moveBeat(b.id, to, version?.id), `${b.name} is now number ${to + 1}`)
    await tick()
    // Moving a card drops the keyboard's place, so put it back on the same button, or its neighbour at either end.
    const card = document.getElementById(b.id)
    const button = card?.querySelector<HTMLButtonElement>(by < 0 ? '.up' : '.down')
    ;(button?.disabled ? card?.querySelector<HTMLButtonElement>(by < 0 ? '.down' : '.up') : button)?.focus()
  }
</script>

{#snippet progress(b: Beat, p: BeatProgress)}
  <div class="marks">
    {#if p.when}
      <b>✓ Reached {day(p.when)}</b>{#if p.here}<mark>Here now</mark>{/if}
      {#if p.left}<button type="button" class="quiet" onclick={() => reach(b)} {@attach tip(`Show ${group!.name} what they missed. You see the exact text first`)}>Reveal {p.left} more</button>{/if}
      <button type="button" class="text" aria-label="{group!.name} hasn't reached {b.name} after all" onclick={() => run(() => api.unreachBeat(b.id, p.group), `${group!.name} hasn't reached ${b.name}. What they learned stays learned.`)}
        {@attach tip('Clear this mark. What they learned stays learned.')}>Undo</button>
    {:else}
      <button type="button" class="quiet" aria-label="Mark {b.name} as reached by {group!.name}" onclick={() => mark(b, p)}
        {@attach tip(p.left ? `Choose what ${group!.name} learn. You see the exact text first` : `There's nothing new to reveal, so this only marks it`)}>Mark reached</button>
      {#if !p.left && b.reveals.length}<span class="empty">They already know everything listed here</span>{/if}
    {/if}
  </div>
{/snippet}

<header class="intro-row">
  <h1>Story beats</h1>
  {#if mode === 'build'}<button type="button" class="save" onclick={add} {@attach tip('Plan a moment when the party learns something')}>New beat</button>{/if}
</header>
{#if mode === 'build'}<p class="help">The moments when the party learns something, in the order you expect them. {#if version}These are {whose(version.name)}. What you don't change here follows the base.{:else}Plan them here, then use them in <b>Play</b>.{/if}</p>
{:else if group}<p class="help">How far <b>{group.name}</b> have got. Beats can happen in any order. When they reach one, you choose what to reveal.</p>
{:else}<p class="help">Add a group in <b>Settings</b> to track how far they have got.</p>{/if}
{#if error}<div class="error" role="alert">{error}</div>{/if}
<span class="sr" role="status">{said}</span>

{#if !beats.length}
  <p class="empty">There are no beats yet. {mode === 'build' ? 'Start with the first thing your party will find out.' : 'You can write them in Build.'}</p>
{/if}
<ol class="line">
  {#each beats as b, n (b.id)}
    <li id={b.id} class={{ done: done(b) }}>
      <div class="what">
        <h2>{b.name}</h2>
        {#if mode === 'build'}<div class="acts">
          <button type="button" class="tog up" aria-label="Move {b.name} up" disabled={n === 0} onclick={() => move(b, -1)} {@attach tip('Move up')}><Icon name="up" /></button>
          <button type="button" class="tog down" aria-label="Move {b.name} down" disabled={n === beats.length - 1} onclick={() => move(b, 1)} {@attach tip('Move down')}><Icon name="down" /></button>
          <button type="button" class="quiet" aria-label="Edit {b.name}" onclick={() => edit(b)}>Edit</button>
        </div>{/if}
      </div>
      {#if b.version || b.versionsOf?.length}<div class="beats-here"><VersionChip of={b} changes={() => changes('beat/' + b.id)} version={mode === 'build' ? showVersion : undefined} /></div>{/if}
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
      {#if mode === 'build'}{#if reachedBy(b).length}<p class="help">Reached by {reachedBy(b).join(', ')}.</p>{/if}
      {:else if group && at(b)}
        {@render progress(b, at(b)!)}
      {/if}
    </li>
  {/each}
</ol>
