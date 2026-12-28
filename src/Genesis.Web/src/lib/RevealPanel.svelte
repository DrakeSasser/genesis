<script lang="ts">
  import { onMount } from 'svelte'
  import { api, type Beat, type NamedId, type RevealItem, type RevealPreview, type SiteStatus } from './api'
  import Blocks from './Blocks.svelte'

  let { title, items, beat, start, groups, site, done, close }: {
    title: string; items: RevealItem[]; /** The story beat being reached. Its reveals can be left out one by one. */ beat?: Beat; /** The group to start with. */ start?: string
    groups: NamedId[]; site?: SiteStatus; done: () => Promise<void>; close: () => void
  } = $props()

  const KEY = 'genesis-group'
  // svelte-ignore state_referenced_locally
  let group = $state(read())
  // svelte-ignore state_referenced_locally
  let picked = $state(items.map(() => true))
  let extra = $state<{ article: string; name: string }[]>([])
  let preview = $state.raw<RevealPreview>()
  let error = $state('')
  let status = $state('')
  let busy = $state(false)
  let revealed = $state.raw<RevealItem[]>()
  let asked = 0

  const chosen = $derived([...items.filter((_, i) => picked[i]), ...extra.map((e) => ({ article: e.article }))])
  const groupName = $derived(groups.find((g) => g.id === group)?.name ?? '')
  const same = (a: RevealItem, b: RevealItem) => a.article === b.article && (a.part ?? null) === (b.part ?? null)
  const allKnown = $derived(!!preview && preview.items.length > 0 && preview.items.every((i) => preview!.known.some((k) => same(i, k))))

  function read() {
    if (start && groups.some((g) => g.id === start)) return start
    let last: string | null = null
    try { last = localStorage.getItem(KEY) } catch { /* first group then */ }
    return groups.find((g) => g.id === last)?.id ?? groups[0]?.id ?? ''
  }

  async function look() {
    const mine = ++asked
    error = ''
    if (!group || !chosen.length) { preview = undefined; return }
    try {
      const p = await api.revealPreview(group, $state.snapshot(chosen))
      if (mine === asked) preview = p
    } catch (e) { if (mine === asked) { error = (e as Error).message; preview = undefined } }
  }
  onMount(look)

  function pick(id: string) {
    group = id; revealed = undefined; status = ''; extra = []
    try { localStorage.setItem(KEY, id) } catch { /* fine without */ }
    look()
  }

  async function run(work: () => Promise<{ published: boolean }>, after: RevealItem[] | undefined) {
    if (busy) return
    busy = true; error = ''
    try {
      const { published } = await work()
      revealed = after
      status = after ? `Revealed to ${groupName}.` : `Taken back from ${groupName}.`
      if (!published) status += ' They get it when you first publish.'
      else if (site?.state === 'off') status += ' Upload the site folder to send it.'
      await done()
      if (!after) await look()
    } catch (e) { error = (e as Error).message }
    busy = false
  }
  const reveal = () => run(() => (beat ? api.reachBeat(beat.id, group, preview!.items) : api.reveal(group, preview!.items)), preview!.undo)
  const takeBack = (what: RevealItem[]) => run(async () => {
    if (beat && revealed && !reachedBefore) await api.unreachBeat(beat.id, group)
    return api.takeBack(group, what)
  }, undefined)
  /** Nothing new to send, so only the mark on the beat changes. */
  async function onlyMark() {
    busy = true; error = ''
    try { await api.reachBeat(beat!.id, group, []); await done(); close() } catch (e) { error = (e as Error).message }
    busy = false
  }
  // svelte-ignore state_referenced_locally
  const before = beat?.progress.filter((p) => p.when).map((p) => p.group) ?? []
  const reachedBefore = $derived(before.includes(group))
</script>

<section class="editor reveal" aria-label={beat ? 'Reach a story beat' : 'Reveal'}>
  <header><h1>{beat ? 'Story beat' : 'Reveal'}</h1><button type="button" class="quiet" onclick={close}>Close</button></header>
  {#if !groups.length}
    <p>There are no groups yet. Add one under Players.</p>
  {:else}
    <div class="pick" role="group" aria-label="Which group">
      {#each groups as g (g.id)}<button type="button" class="quiet" aria-pressed={g.id === group} disabled={busy} onclick={() => pick(g.id)}>{g.name}</button>{/each}
    </div>
    {#if error}<div class="error" role="alert">{error}</div>{/if}
    <div class="scroll">
      {#if beat}<h2>{beat.name}</h2>{#if beat.note}<p class="note">{beat.note}</p>{/if}{:else}<p class="help">{title}</p>{/if}
      {#if revealed}
        <p>Their page now shows this under Recently learned.</p>
      {:else}
        {#if beat && items.length}
          <div class="checks">
            <b>What they learn. Untick anything they missed.</b>
            {#each beat.reveals.filter((r) => !r.missing) as r, n (n)}<label><input type="checkbox" bind:checked={picked[n]} onchange={look} /><span>{r.name}{#if r.text}<span class="ctx">DM only: {r.text}</span>{/if}</span></label>{/each}
          </div>
        {/if}
        {#if preview}
          {#each preview.blocked as b (b)}<div class="error" role="alert">{b.replace('This group can see', 'This would give away')}. Tick it below to reveal it as well, or edit the text.</div>{/each}
          {#if preview.mentions.length || extra.length}
            <div class="checks">
              <b>This names things they haven't learned. Reveal them too?</b>
              {#each extra as e (e.article)}<label><input type="checkbox" checked onchange={() => { extra = extra.filter((x) => x.article !== e.article); look() }} />{e.name}</label>{/each}
              {#each preview.mentions as m (m.id)}<label><input type="checkbox" onchange={() => { extra = [...extra, { article: m.id, name: m.name }]; look() }} />{m.name}{#if m.secret}<mark>secret name</mark>{/if}</label>{/each}
            </div>
          {/if}
          {#each preview.notes as n (n)}<p class="note">{n}</p>{/each}
          {#each preview.others as o (o.group)}<p class="note"><b>{o.group}</b> will also see your latest edits to {o.articles.join(', ')}.</p>{/each}
          {#if allKnown}
            <p>{groupName} already knows this.</p>
          {:else if preview.shown.length}
            <h2>{groupName} will newly see</h2>
            {#each preview.shown as s (s.name)}
              <div class="group"><h3>{s.name}</h3>
                {#if s.facts.length}<Blocks blocks={[{ kind: 'stats', text: '', rows: s.facts }]} />{/if}
                {#if s.blocks.length}<Blocks blocks={s.blocks} />{:else}<p class="empty">Only the name. There's no text players can see yet.</p>{/if}
              </div>
            {/each}
          {:else if !preview.blocked.length}<p>There's nothing new for them to see here.</p>{/if}
        {:else if !chosen.length}<p>{beat ? 'Nothing will be revealed. You can still mark it as reached.' : 'Tick at least one thing to reveal.'}</p>{/if}
      {/if}
    </div>
    <footer>
      {#if revealed}
        <button type="button" class="quiet undo" disabled={busy || !revealed.length} onclick={() => takeBack(revealed!)}>Take it back</button>
      {:else if beat && !reachedBefore && (allKnown || !chosen.length)}
        <button type="button" class="save" disabled={busy} onclick={onlyMark}>Mark reached by {groupName}</button>
      {:else if allKnown}
        <button type="button" class="quiet undo" disabled={busy} onclick={() => takeBack(preview!.items)}>Take it back from {groupName}</button>
      {:else}
        <button type="button" class="save" disabled={busy || !preview || !!preview.blocked.length} onclick={reveal}>{beat && !reachedBefore ? `Reveal and mark reached` : `Reveal to ${groupName}`}</button>
      {/if}
      <span role="status">{status}</span>
    </footer>
  {/if}
</section>
