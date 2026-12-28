<script lang="ts">
  import { onMount, tick } from 'svelte'
  import { api, type Beat, type Book, type FilledFile, type Filling, type GroupPreview, type Panel, type Replaced, type SiteStatus, type Todo, type TodoPlace } from './lib/api'
  import BeatEditor from './lib/BeatEditor.svelte'
  import BeatsPage from './lib/BeatsPage.svelte'
  import BookView from './lib/BookView.svelte'
  import CommentLayer from './lib/CommentLayer.svelte'
  import CommentsPanel from './lib/CommentsPanel.svelte'
  import { Comments, type Target } from './lib/comments.svelte'
  import Contents from './lib/Contents.svelte'
  import Cover from './lib/Cover.svelte'
  import DisplaySettings from './lib/DisplaySettings.svelte'
  import Editor from './lib/Editor.svelte'
  import HelpDm from './lib/HelpDm.svelte'
  import HelpPage from './lib/HelpPage.svelte'
  import FillTodo from './lib/FillTodo.svelte'
  import PaneToggle from './lib/PaneToggle.svelte'
  import PlayerView from './lib/PlayerView.svelte'
  import PublishPanel from './lib/PublishPanel.svelte'
  import QaPanel from './lib/QaPanel.svelte'
  import RevealPanel from './lib/RevealPanel.svelte'
  import SearchBox from './lib/SearchBox.svelte'
  import TodoPanel from './lib/TodoPanel.svelte'
  import { hold, measureBar, place } from './lib/place'
  import { load } from './lib/theme'
  import { tips } from './lib/tip'

  let book = $state.raw<Book>()
  let error = $state('')
  let seams = $state(false)
  let panel = $state<Panel>()
  let opened = $state(0)
  let dirty = $state(false)
  let colors = $state(load())
  let site = $state.raw<SiteStatus>()
  let toast = $state('')
  let watching = false
  let todos = $state.raw<Todo[]>([])
  let beats = $state.raw<Beat[]>([])
  let page = $state<'book' | 'beats' | 'help'>('book')
  let bookAt = 0 // where the book was scrolled to when the other page opened
  let fillings = $state.raw<Filling[]>([]) // asked one at a time
  let undo = $state.raw<{ message: string; files: FilledFile[] }>()

  let playerView = $state.raw<{ groups: GroupPreview[]; published: boolean }>()

  const idOf = (anchor: string) => book?.chapters.flatMap((c) => c.items).find((i) => i.anchor === anchor)?.id ?? anchor
  const comments = new Comments({
    dm: true, load: api.comments,
    add: async (d) => { await api.comment({ article: idOf(d.article), quote: d.quote, nth: d.nth, text: d.text, audience: d.audience }) },
    reply: async (thread, text) => { await api.commentAction('reply', { thread, text }) },
    resolve: async (thread, resolved) => { await api.commentAction('resolve', { thread, resolved }) },
    remove: async (thread, note) => { await api.commentAction('delete', { thread, note }) },
  })
  function comment(target: Target | undefined, active?: string) {
    comments.target = target
    comments.active = active
    if (page === 'help') show('book')
    if (panel?.kind !== 'comments') open({ kind: 'comments' })
  }
  /** The bubble beside an article: its first comment, or a new one if it has none. */
  function commentOn(anchor: string) {
    const first = comments.threads.find((t) => t.article === anchor && !t.resolved)
    comment(first ? undefined : { article: anchor, quote: '', nth: 0 }, first?.id)
  }
  /** Turning comments on uploads the site again, so wait until the service answers. */
  async function turnOnComments() {
    await api.commentsOn()
    await watchSite()
    for (let n = 0; n < 20; n++) {
      await comments.refresh()
      if (comments.state === 'on') return
      await new Promise((r) => setTimeout(r, 3000))
    }
    throw new Error("It's turned on, but not answering yet. Give it a few minutes, then reopen this.")
  }

  const groups = $derived(book?.readers.filter((r) => r.id !== 'dm') ?? [])

  async function refresh() {
    ;[book, todos, beats] = await Promise.all([api.book(), api.todos(), api.beats()])
    await tick()
  }

  async function show(next: typeof page) {
    if (page === next) return
    if (page === 'book') bookAt = scrollY
    page = next
    await tick()
    scrollTo(0, next === 'book' ? bookAt : Math.min(scrollY, document.querySelector('.cover')?.clientHeight ?? 0))
  }
  /** A link to an article, followed from another page or its search box. */
  async function followed(e: MouseEvent) {
    const to = page !== 'book' && (e.target as Element).closest?.('a[href^="#"]')?.getAttribute('href')
    if (!to || to.startsWith('#help-')) return
    e.preventDefault()
    await show('book')
    document.getElementById(to.slice(1))?.scrollIntoView()
  }
  async function goToArticle(id: string) {
    await show('book')
    const e = document.getElementById(id.replaceAll('/', '-'))
    e?.scrollIntoView()
    e?.classList.add('flash')
    setTimeout(() => e?.classList.remove('flash'), 1600)
  }
  function reach(b: Beat, group?: string) {
    open({ kind: 'reveal', title: b.name, items: b.reveals.filter((x) => !x.missing).map((x) => ({ article: x.article, part: x.part })), beat: b, group })
  }

  const leave = () => !dirty || confirm('Leave without saving your changes?')
  function open(p: Panel) {
    if (!leave()) return
    const clicked = document.activeElement
    const back = hold(clicked?.closest('main') ? clicked : true)
    panel = p; opened++; dirty = false
    back()
  }
  function close() {
    if (!leave()) return
    const back = hold(true)
    panel = undefined; dirty = false
    back()
  }
  /**
   * After a save: refresh the book in place, and bring the edited article into view if it has moved away.
   * If the edit replaced a to-do that is also in other places, ask about those.
   */
  async function saved(anchor?: string, filled: Replaced[] = [], from = '') {
    const y = scrollY
    await refresh()
    scrollTo({ top: y })
    const e = anchor && document.getElementById(anchor)
    if (e) {
      const r = e.getBoundingClientRect()
      if (r.bottom < 80 || r.top > innerHeight - 80) e.scrollIntoView()
      e.classList.add('flash')
      setTimeout(() => e.classList.remove('flash'), 1600)
    }
    if (anchor) undo = undefined // a newer save makes the last one hard to undo safely
    if (filled.length && !dirty) askAboutOthers(filled, from)
  }

  function askAboutOthers(filled: Replaced[], from: string) {
    fillings = filled.flatMap((f) => {
      const places = todos.find((t) => t.text === f.text)?.places
      // Short, clear answers start ticked. Anything longer was probably written for that one article.
      const clear = !!f.with && f.with.length <= 80 && !f.with.includes('\n')
      return places ? [{ text: f.text, value: clear ? f.with! : '', places, ticked: clear, from }] : []
    })
  }

  const readyToFill = () => {
    if (dirty) alert('Save the article you have open first, then fill this in.')
    return !dirty
  }
  function fill(t: Todo, first?: TodoPlace) {
    if (readyToFill()) fillings = [{ text: t.text, value: '', places: first ? [first, ...t.places.filter((p) => p !== first)] : t.places, ticked: true }]
  }
  /** Fill in the to-do that was clicked in the book. */
  function fillMark(mark: Element) {
    const holder = mark.closest('article, .intro, .outro')
    const nth = holder ? [...holder.querySelectorAll('.todo')].indexOf(mark) : -1
    for (const t of todos) {
      const p = t.places.find((x) => x.anchor === holder?.id && x.nth === nth)
      if (p) return fill(t, p)
    }
    open({ kind: 'todos' })
  }

  /** The files changed underneath the open editor, so it needs the new text. */
  async function changed(files: FilledFile[]) {
    if (files.some((f) => (panel?.kind === 'article' && panel.id === f.where) || (panel?.kind === 'chapter' && `chapters/${panel.slug}` === f.where))) opened++
    await saved()
  }
  async function filledIn(files: FilledFile[], message: string) {
    const rest = fillings.slice(1)
    fillings = []
    undo = { message, files }
    await changed(files)
    fillings = rest.flatMap((f) => { const places = todos.find((t) => t.text === f.text)?.places; return places ? [{ ...f, places }] : [] })
  }
  async function undoFill() {
    if (!undo || !readyToFill()) return
    const { files } = undo
    undo = undefined
    try { await api.undoFill(files); await changed(files) } catch (e) { undo = { message: `Couldn't undo. ${(e as Error).message}`, files: [] } }
  }

  async function goTo(p: TodoPlace) {
    if (!matchMedia('(min-width: 961px)').matches) { close(); await tick() } // the panel covers the book on a phone
    await show('book')
    const holder = document.getElementById(p.anchor!)
    const mark = holder?.querySelectorAll<HTMLElement>('.todo')[p.nth] ?? holder
    mark?.scrollIntoView({ block: 'center' })
    mark?.classList.add('flash')
    setTimeout(() => mark?.classList.remove('flash'), 1600)
  }
  function editPlace(p: TodoPlace) {
    const slug = p.where.startsWith('chapters/') ? p.where.slice(9) : ''
    if (slug) open({ kind: 'chapter', slug, title: p.chapter!, which: p.anchor?.startsWith('outro') ? 'outro' : 'intro' })
    else open({ kind: 'article', id: p.where })
    if (p.anchor) goToHolder(p.anchor)
  }
  async function goToHolder(anchor: string) {
    await show('book')
    await tick()
    document.getElementById(anchor)?.scrollIntoView()
  }

  /** Follows an upload until it finishes, and says how it went. */
  async function watchSite() {
    if (watching) return
    watching = true
    try {
      site = await api.site()
      const busy = site.state === 'sending'
      if (busy) undo = undefined
      while (site.state === 'sending') {
        toast = site.message ?? 'Sending to players'
        await new Promise((r) => setTimeout(r, 700))
        site = await api.site()
      }
      toast = site.state === 'failed' ? `Not sent. ${site.message}` : busy ? 'Players have it' : ''
      if (busy && site.state === 'idle') setTimeout(() => { if (toast === 'Players have it') toast = '' }, 4000)
    } catch { /* the next action will try again */ }
    watching = false
  }

  function clicked(e: MouseEvent) {
    const t = e.target as HTMLElement
    const mark = t.closest('.todo')
    if (mark) fillMark(mark)
    if (t.classList.contains('missing')) open({ kind: 'new', name: t.textContent ?? '' })
  }

  function pressed(e: KeyboardEvent) {
    const t = e.target as HTMLElement
    if ((e.key === 'Enter' || e.key === ' ') && t.classList.contains('todo')) { e.preventDefault(); fillMark(t) }
  }

  function newHere() {
    const chapter = place().map((id) => document.getElementById(id)?.closest('section')?.id.slice(3)).find(Boolean)
    open({ kind: 'new', name: '', chapter: book?.chapters.find((c) => c.slug === chapter)?.title })
  }

  onMount(async () => {
    try { await refresh() } catch (e) { error = (e as Error).message; return }
    document.title = book!.title + ' - Genesis'
    watchSite()
    comments.refresh()
    setInterval(() => { if (document.visibilityState === 'visible' && comments.state !== 'off' && comments.state !== 'ready') comments.refresh() }, 20_000)
    if (location.hash) document.getElementById(location.hash.slice(1))?.scrollIntoView()
  })
</script>

<svelte:document onclick={followed} />
<svelte:window onbeforeunload={(e) => { if (dirty) e.preventDefault() }} />

{#if error}<p class="fatal" role="alert">{error}</p>{/if}

{#if book}
  <div class={{ seams, editing: !!panel, paged: page !== 'book' }}>
    <header class="cover">
      <h1>{book.title}</h1>
      {#if book.cover}<Cover src="/api/images/{book.cover}" {colors} />{/if}
    </header>

    <div class="bar" {@attach measureBar}>
      <div>
        <PaneToggle />
        <SearchBox {book} />
        <button aria-pressed={seams} onclick={() => (seams = !seams)}>Show articles</button>
        <button onclick={() => open({ kind: 'outline' })}>Outline</button>
        <button aria-pressed={page === 'beats'} onclick={() => show(page === 'beats' ? 'book' : 'beats')}>Story beats</button>
        <button onclick={() => open({ kind: 'todos' })}>To-dos{#if todos.length} <span class="count">{todos.reduce((n, t) => n + t.places.length, 0)}</span>{/if}</button>
        <button onclick={() => comment(undefined)}>Comments{#if comments.fresh} <span class="count">{comments.fresh}<span class="sr"> new</span></span>{/if}</button>
        <button onclick={() => open({ kind: 'publish' })}>Players</button>
        <button onclick={() => open({ kind: 'qa' })}>QA</button>
        <button class="add" onclick={newHere}>New article</button>
        <button aria-pressed={page === 'help'} onclick={() => { if (page === 'help') show('book'); else if (leave()) { panel = undefined; dirty = false; show('help') } }}>Help</button>
        <DisplaySettings bind:colors />
      </div>
    </div>

    {#if book.problems.length}
      <details class="problems">
        <summary>{book.problems.length} to check</summary>
        <ul>{#each book.problems as p (p)}<li>{p}</li>{/each}</ul>
      </details>
    {/if}

    <div class="view">
      <Contents {book} />
      <!-- svelte-ignore a11y_no_noninteractive_element_interactions -->
      <main hidden={page !== 'book'} onclick={clicked} onkeydown={pressed} {@attach tips}><BookView {book} {seams} {open} beat={(id) => { const b = beats.find((x) => x.id === id); if (b) reach(b) }} comment={commentOn} counts={comments.openIn} /></main>
      {#if page === 'book'}<CommentLayer {comments} {book} start={(t) => comment(t)} openThread={(id) => comment(undefined, id)} />{/if}
      {#if page === 'beats'}<main class="beats"><BeatsPage {beats} {groups} {reach} edit={(beat) => open({ kind: 'beat', beat })} add={() => open({ kind: 'beat' })} go={goToArticle} changed={refresh} /></main>{/if}
      {#if page === 'help'}<main class="guide"><HelpPage back={() => show('book')} intro="The first half is exactly what your players see under Help. Yours follows it.">{#snippet more()}<HelpDm />{/snippet}</HelpPage></main>{/if}
      {#if panel}{#key opened}{#if panel.kind === 'publish'}<PublishPanel {site} changed={() => saved()} sent={watchSite} {close} />{:else if panel.kind === 'reveal'}<RevealPanel title={panel.title} items={panel.items} beat={panel.beat} start={panel.group} {groups} {site} done={async () => { await saved(); watchSite() }} {close} />{:else if panel.kind === 'beat'}<BeatEditor beat={panel.beat} bind:dirty saved={refresh} {close} />{:else if panel.kind === 'comments'}<CommentsPanel {comments} {book} turnOn={turnOnComments} {close} />{:else if panel.kind === 'qa'}<QaPanel view={(groups, published) => (playerView = { groups, published })} {close} />{:else if panel.kind === 'todos'}<TodoPanel {todos} {fill} go={goTo} edit={editPlace} {close} />{:else}<Editor {panel} {book} bind:dirty {saved} {open} {close} />{/if}{/key}{/if}
    </div>
    {#if playerView}<PlayerView {...playerView} close={() => (playerView = undefined)} />{/if}
    {#if fillings.length}{#key fillings[0]}<FillTodo filling={fillings[0]} done={filledIn} close={(f) => (fillings = fillings.filter((x) => x !== f))} />{/key}{/if}
    <div class="toast" role="status">{#if undo}<span>{undo.message}</span>{#if undo.files.length}<button onclick={undoFill}>Undo</button>{/if}<button aria-label="Dismiss" onclick={() => (undo = undefined)}>×</button>{:else if toast}<span>{toast}</span>{#if site?.state === 'failed'}<button onclick={async () => { await api.sendSite(); watchSite() }}>Send again</button>{/if}{/if}</div>
  </div>
{/if}
