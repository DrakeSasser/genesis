<script lang="ts">
  import { onMount } from 'svelte'
  import type { Book } from './api'
  import { show, type Comments, type Thread } from './comments.svelte'

  let { comments, book, close, turnOn }: { comments: Comments; book: Book; close: () => void; /** For the DM: lets players comment. */ turnOn?: () => Promise<void> } = $props()
  const dm = $derived(comments.source.dm)

  let text = $state('')
  // svelte-ignore state_referenced_locally
  let audience = $state<'everyone' | 'dm'>(comments.source.dm ? 'dm' : 'everyone')
  let name = $state('')
  let replies = $state<Record<string, string>>({})
  let resolvedToo = $state(false)
  let error = $state('')
  let busy = $state(false)
  let said = $state('')
  let list: HTMLElement

  const names = $derived(new Map(book.chapters.flatMap((c) => c.items).map((i) => [i.anchor, i.name])))
  const order = $derived(new Map(book.chapters.flatMap((c) => c.items).map((i, n) => [i.anchor, n])))
  const place = (t: Thread) => order.get(t.article) ?? 1e6
  const within = (a: Thread, b: Thread) => {
    const [x, y] = [comments.found.get(a.id), comments.found.get(b.id)]
    return x && y ? x.compareBoundaryPoints(Range.START_TO_START, y) : x ? -1 : y ? 1 : a.notes[0]?.when - b.notes[0]?.when
  }
  const shown = $derived(comments.threads.filter((t) => t.notes.length && (resolvedToo || !t.resolved || t.id === comments.active)).toSorted((a, b) => place(a) - place(b) || within(a, b)))
  const done = $derived(comments.threads.filter((t) => t.resolved).length)
  const gone = (t: Thread) => t.changed || (!!t.quote && !t.resolved && !comments.found.has(t.id))
  const day = (when: number) => new Date(when).toLocaleString(undefined, { day: 'numeric', month: 'short', hour: 'numeric', minute: '2-digit' })

  onMount(() => { comments.refresh().then(() => comments.markSeen()) })
  $effect(() => { void comments.threads; comments.markSeen() })
  $effect(() => { if (comments.active) list?.querySelector(`[data-thread="${comments.active}"]`)?.scrollIntoView({ block: 'nearest' }) })
  $effect(() => { if (comments.target?.secret) audience = 'dm' })

  async function run(work: () => Promise<unknown>, message: string) {
    if (busy) return false
    busy = true; error = ''
    try { await work(); await comments.refresh(); said = message; return true }
    catch (e) { error = (e as Error).message; return false }
    finally { busy = false }
  }
  /** Players sign with a name. It is only a label, so nothing depends on it being true. */
  function signed() {
    if (dm || comments.name) return true
    if (!name.trim()) { error = 'Add your name first, so people know who wrote it.'; return false }
    comments.setName(name)
    return true
  }
  async function add(e: SubmitEvent) {
    e.preventDefault()
    const t = comments.target
    if (!t || !text.trim() || !signed()) return
    if (await run(() => comments.source.add({ ...t, text, audience }, comments.name ?? ''), 'Comment added')) { text = ''; comments.target = undefined }
  }
  async function reply(e: SubmitEvent, t: Thread) {
    e.preventDefault()
    if (!replies[t.id]?.trim() || !signed()) return
    if (await run(() => comments.source.reply(t.id, replies[t.id], comments.name ?? ''), 'Reply added')) replies[t.id] = ''
  }
  function goTo(t: Thread) {
    if (!matchMedia('(min-width: 961px)').matches) close() // the panel covers the book on a phone
    show(comments, t)
  }
  const focus = (e: HTMLElement) => e.focus({ preventScroll: true })
</script>

<section class="editor comments" aria-label="Comments">
  <header><h1>Comments</h1><button type="button" class="quiet" onclick={close}>Close</button></header>
  {#if error}<div class="error" role="alert">{error}</div>{/if}
  <span class="sr" role="status">{said}</span>
  <div class="scroll" bind:this={list}>
    {#if dm && comments.state === 'ready'}
      <div class="group"><b>Players can't comment yet.</b> Turning this on adds a small database to your Cloudflare account, which the free plan covers. Your own DM-only comments never leave this computer.
        <p><button type="button" class="save" disabled={busy} onclick={() => run(turnOn!, 'Turned on')}>{busy ? 'Turning on, this can take a minute' : 'Let players comment'}</button></p></div>
    {:else if dm && comments.state === 'off'}<p class="help">Until the player site is connected, only you can write comments here, and only you can see them.</p>
    {:else if comments.state === 'offline'}<p class="help">{comments.message || "Couldn't reach the comments."} Showing the last ones that arrived.</p>{/if}

    {#if comments.target}
      <form class="group fresh" onsubmit={add}>
        <b>{comments.target.quote ? 'New comment' : `About ${names.get(comments.target.article) ?? 'this article'}`}</b>
        {#if comments.target.quote}<blockquote>{comments.target.quote}</blockquote>{/if}
        {#if !dm && !comments.name}<label>Your name<input bind:value={name} maxlength="40" autocomplete="nickname" /></label>{/if}
        <label>Comment<textarea bind:value={text} rows="4" maxlength="2000" {@attach focus}></textarea></label>
        <fieldset>
          <legend>Who can see it</legend>
          {#if dm}
            <label><input type="radio" bind:group={audience} value="dm" />Only you</label>
            <label><input type="radio" bind:group={audience} value="everyone" disabled={comments.target.secret || comments.state !== 'on'} />Every group that can see this text</label>
          {:else}
            <label><input type="radio" bind:group={audience} value="everyone" />Your group and the DM</label>
            <label><input type="radio" bind:group={audience} value="dm" />Only the DM</label>
          {/if}
        </fieldset>
        {#if dm && comments.target.secret}<p class="help">This is DM-only text, so the comment is too.</p>{/if}
        <div class="row-end"><button type="button" class="quiet" onclick={() => { comments.target = undefined; text = '' }}>Cancel</button><button class="save" disabled={busy || !text.trim()}>Comment</button></div>
      </form>
    {/if}

    {#each shown as t (t.id)}
      <article class={{ group: true, now: t.id === comments.active, resolved: t.resolved }} data-thread={t.id}>
        <div class="head"><button type="button" class="text" onclick={() => goTo(t)}>{names.get(t.article) ?? t.name}</button>
          <small>{t.audience === 'dm' ? (dm ? (t.group ? 'Only you and them' : 'Only you') : 'Only you and the DM') : 'Everyone'}</small></div>
        {#if gone(t)}<p class="help">The text this was on has changed since.</p>{/if}
        {#if t.quote}<blockquote>{t.quote}</blockquote>{/if}
        {#if t.seenBy}<p class="help">{t.seenBy.length ? `Seen by ${t.seenBy.join(', ')}.` : 'No group can see this text now, so they can’t see this comment either.'}</p>{/if}
        {#each t.notes as n (n.id)}
          <div class="note">
            <div class="by"><b>{n.name}</b>{#if dm && n.group}<span>{n.group}</span>{/if}<time datetime={new Date(n.when).toISOString()}>{day(n.when)}</time>
              {#if n.text && (n.mine || dm)}<button type="button" class="text" aria-label="Delete this comment by {n.name}" onclick={() => { if (confirm('Delete this comment?')) run(() => comments.source.remove(t.id, n.id), 'Deleted') }}>Delete</button>{/if}</div>
            {#if n.text}<p>{n.text}</p>{:else}<p class="help">Deleted.</p>{/if}
          </div>
        {/each}
        <form class="answer" onsubmit={(e) => reply(e, t)}>
          <textarea rows="1" maxlength="2000" aria-label="Reply" placeholder="Reply" bind:value={replies[t.id]}></textarea>
          {#if !dm && !comments.name && replies[t.id]}<input bind:value={name} maxlength="40" aria-label="Your name" placeholder="Your name" autocomplete="nickname" />{/if}
          <div class="row-end">
            {#if t.canResolve}<button type="button" class="quiet" disabled={busy} onclick={() => run(() => comments.source.resolve(t.id, !t.resolved), t.resolved ? 'Reopened' : 'Resolved')}>{t.resolved ? 'Reopen' : 'Resolve'}</button>{/if}
            {#if replies[t.id]?.trim()}<button class="save" disabled={busy}>Reply</button>{/if}
          </div>
        </form>
      </article>
    {:else}{#if !comments.target}<p>No comments yet. Select some text in the book, then choose <b>Comment</b>. To comment on a whole article, use the speech bubble beside its name.</p>{/if}{/each}
  </div>
  <footer>
    {#if done}<label class="toggle"><input type="checkbox" bind:checked={resolvedToo} />Show resolved ({done})</label>{/if}
    {#if !dm}<span class="who">{comments.name ? `You are ${comments.name}.` : ''} {#if comments.name}<button type="button" class="text" onclick={() => { comments.setName(''); name = '' }}>Change name</button>{/if}</span>{/if}
  </footer>
</section>
