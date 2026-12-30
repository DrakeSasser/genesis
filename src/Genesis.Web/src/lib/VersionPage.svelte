<script lang="ts">
  import { untrack } from 'svelte'
  import { api, type ChangedPart, type NamedId, type Paragraph, type VersionChange } from './api'
  import { tip } from './tip'
  import { compareWords, whose } from './words'
  import { world } from './world.svelte'

  // Everything that is different for one group, next to the base. Nothing here reaches players until a publish.
  let { group, first, edit, go, changed }: {
    group: NamedId; /** An article to start at. */ first?: string
    edit: (c: VersionChange) => void; /** To where it is. */ go: (c: VersionChange) => void; changed: () => Promise<void>
  } = $props()

  let list = $state.raw<VersionChange[]>()
  let error = $state('')
  let said = $state('')
  let busy = $state(false)
  // svelte-ignore state_referenced_locally
  let open = $state<Record<string, boolean>>(first ? { [first]: true } : {})
  const kinds = { changed: 'Changed', own: 'Only theirs', dropped: 'Left out', orphan: 'No longer in the base' }
  /** What it is, when it isn't an article. */
  const about = (c: VersionChange) => ({ beat: 'Story beat', map: 'Map', pin: `Pin on ${c.where}`, chapter: 'Chapter intro and outro' })[c.type]
  const moved = (c: VersionChange) => c.type === 'order'
  const waiting = $derived((list ?? []).filter((c) => c.conflicts || c.kind === 'orphan').length)

  export async function load() {
    try { list = await api.changes(group.id); error = '' } catch (e) { error = (e as Error).message }
  }
  const id = $derived(group.id)
  $effect(() => { void [id, first]; untrack(async () => { list = undefined; await load(); if (first) open[first] = true; if (first) requestAnimationFrame(() => document.getElementById('v-' + first)?.scrollIntoView({ block: 'center' })) }) })

  async function run(work: () => Promise<unknown>, message: string) {
    if (busy) return
    busy = true; error = ''
    try { await work(); said = message; await Promise.all([load(), changed()]) } catch (e) { error = (e as Error).message; await load() }
    busy = false
  }
  const step = (c: VersionChange, rest: { part?: string; useBase?: boolean } = {}) => ({ article: c.id, version: c.version, part: rest.part, useBase: rest.useBase ?? false })
  function back(c: VersionChange) {
    if (confirm(`${moved(c) ? `Put ${c.name.toLowerCase()} back the way the base has it? What only ${group.name} have stays.` : `Drop ${whose(group.name)} changes to ${c.name}, and follow the base again?`}`)) run(() => api.backToBase(group.id, step(c)), `${c.name} follows the base again`)
  }
  function toBase(c: VersionChange) {
    if (confirm(moved(c) ? `Use ${whose(group.name)} order in the base? Every group that hasn't moved the same things gets it.` : c.kind === 'own' ? `Add ${c.name} to the base? Other groups won't see it until you show it to them.` : `Make this the base version of ${c.name}? Every group that hasn't changed the same parts gets it${world.playerPage ? ' when you next publish' : ''}.`))
      run(() => api.moveToBase(group.id, step(c)), `${c.name} is in the base now`)
  }
  function remove(c: VersionChange) {
    if (confirm(`Delete ${c.name}? Only ${group.name} have it, so it will be gone.`)) run(() => api.leaveOut(group.id, step(c)), `${c.name} deleted`)
  }
  const text = (p: Paragraph[]) => p.map((x) => x.text).join('\n\n')
</script>

{#snippet side(paragraphs: Paragraph[], pieces: ReturnType<typeof compareWords>[0], gone: string)}
  {#if !paragraphs.length}<p class="empty">{gone}</p>
  {:else}
    {#if paragraphs.every((p) => p.kind === 'dm' || p.kind === 'hook')}<b class="kind">{paragraphs[0].kind === 'dm' ? 'DM only' : 'Possible plot'}</b>
    {:else if paragraphs.some((p) => p.kind === 'dm' || p.kind === 'hook')}<b class="kind">Partly DM only</b>
    {:else if paragraphs.every((p) => p.kind === 'read-aloud')}<b class="kind">Read aloud</b>{/if}
    <p class="words">{#each pieces as w, i (i)}{#if w.changed}<mark>{w.text}</mark>{:else}{w.text}{/if}{/each}</p>
  {/if}
{/snippet}

{#snippet part(c: VersionChange, p: ChangedPart, both: ReturnType<typeof compareWords>)}
  <div class={{ pair: true, clash: !!p.id }}>
    {#if p.id}<p class="why"><b>The base changed here too.</b> {p.held ? `The base now hides this, so it's hidden from ${group.name} as well until you decide.` : `${group.name} keep theirs until you decide.`}</p>{/if}
    {#if p.label}<p class="why">{p.label}</p>{/if}
    <div><h4>Base</h4>{@render side(p.base, both[0], 'Not in the base')}</div>
    <div><h4>{group.name}</h4>{@render side(p.theirs, both[1], 'Taken out')}</div>
    {#if p.id}<div class="choose">
      <button type="button" class="quiet" disabled={busy} onclick={() => run(() => api.settle(group.id, step(c, { part: p.id! })), 'Kept theirs')} {@attach tip(p.held ? 'Keeps their words, and shows them to players again' : 'Keeps their words, and stops asking about this')}>Keep theirs</button>
      <button type="button" class="quiet" disabled={busy} onclick={() => run(() => api.settle(group.id, step(c, { part: p.id!, useBase: true })), 'Using the base')} {@attach tip('Replaces their words here with the base’s')}>Use the base</button>
      <button type="button" class="quiet" onclick={() => edit(c)} {@attach tip('Opens their version, so you can write something from both. Choose Keep theirs when it reads well')}>Write a mix</button>
    </div>{/if}
  </div>
{/snippet}

<section class="versions" aria-labelledby="g-diff">
<h2 id="g-diff">What's different for them</h2>
<p class="help">Everything not listed here follows the base. {#if waiting}<b>{waiting} {waiting === 1 ? 'needs' : 'need'} a decision.</b>{#if world.playerPage} You can publish without deciding.{/if}{/if}</p>
{#if error}<div class="error" role="alert">{error}</div>{/if}
<span class="sr" role="status">{said}</span>

{#if list && !list.length}<p class="empty">Nothing yet. Edit an article in Play, or anything in Build while it's set to this group.</p>{/if}
{#each list ?? [] as c (c.id)}
  <section class={{ group: true, clash: !!c.conflicts || c.kind === 'orphan' }} id="v-{c.id}">
    <div class="what">
      <h3>{#if c.kind === 'dropped' || c.type === 'order' || c.type === 'chapter'}{c.name}{:else}<button type="button" class="text" onclick={() => go(c)}>{c.name}</button>{/if}{#if about(c)}<small>{about(c)}</small>{/if}</h3>
      <span class="tags"><b>{moved(c) ? 'Moved' : kinds[c.kind]}</b>{#if c.conflicts}<mark>{c.conflicts} to decide</mark>{/if}{#if c.kind !== 'dropped' && !c.known}<span>Hidden from them</span>{/if}</span>
    </div>
    {#if c.name !== c.baseName}<p class="help">Called {c.baseName} in the base.</p>{/if}
    {#if c.kind === 'orphan'}<p>This was deleted from the base outside Genesis. {group.name} still have their version.</p>{/if}
    {#if c.parts.length}
      <details open={open[c.id] ?? c.conflicts > 0} ontoggle={(e) => (open[c.id] = e.currentTarget.open)}>
        <summary>{moved(c) ? `See what moved (${c.parts.length})` : 'Compare with the base'}</summary>
        {#if open[c.id] ?? c.conflicts > 0}
          {#each [...c.parts.filter((p) => p.id), ...c.parts.filter((p) => !p.id)] as p, i (i)}{@render part(c, p, compareWords(text(p.base), text(p.theirs)))}{/each}
          {#if c.same > 0}<p class="help">{c.same} other {c.same === 1 ? 'paragraph is' : 'paragraphs are'} the same.</p>{/if}
        {/if}
      </details>
    {:else if c.kind === 'changed'}<p class="help">Only who can see it is different.</p>{/if}
    <div class="choose">
      {#if c.kind === 'dropped'}<button type="button" class="quiet" disabled={busy} onclick={() => run(() => api.backToBase(group.id, step(c)), `${c.name} is back in their story`)} {@attach tip('Puts it back in their book, with any changes they had')}>Bring it back</button>
      {:else}
        <button type="button" class="quiet" onclick={() => edit(c)}>{c.type === 'pin' || c.type === 'map' ? 'Show on the map' : 'Edit'}</button>
        {#if c.kind === 'orphan'}<button type="button" class="quiet" disabled={busy} onclick={() => run(() => api.keepOrphan(group.id, step(c)), `${c.name} is theirs now`)} {@attach tip('Keeps it as something only they have')}>Keep as theirs</button>{/if}
        {#if c.kind === 'changed'}<button type="button" class="quiet" disabled={busy} onclick={() => back(c)} {@attach tip('Drops their changes to it')}>Back to base</button>{/if}
        {#if c.kind !== 'orphan'}<button type="button" class="quiet" disabled={busy || !!c.conflicts} onclick={() => toBase(c)} {@attach tip(c.kind === 'own' ? 'Adds it to the base, so other groups can meet it' : 'Uses their version for everyone')}>Move to base</button>{/if}
        {#if c.kind !== 'changed'}<button type="button" class="quiet" disabled={busy} onclick={() => remove(c)}>Delete</button>{/if}
      {/if}
    </div>
  </section>
{/each}
</section>
