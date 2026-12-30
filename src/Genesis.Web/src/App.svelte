<script lang="ts">
  import { onMount, tick } from 'svelte'
  import { api, type Article, type Beat, type Book, type BookPin, type FilledFile, type Filling, type Mode, type NamedId, type NewHere, type Panel, type Players, type Replaced, type SiteStatus, type Todo, type TodoPlace, type VersionChange, type VersionCount } from './lib/api'
  import BeatEditor from './lib/BeatEditor.svelte'
  import Dice from './lib/Dice.svelte'
  import DeleteArticle from './lib/DeleteArticle.svelte'
  import GroupPage from './lib/GroupPage.svelte'
  import BeatsPage from './lib/BeatsPage.svelte'
  import BookView from './lib/BookView.svelte'
  import CommentLayer from './lib/CommentLayer.svelte'
  import CommentsPanel from './lib/CommentsPanel.svelte'
  import { Comments, type Target } from './lib/comments.svelte'
  import Contents from './lib/Contents.svelte'
  import Cover from './lib/Cover.svelte'
  import Editor from './lib/Editor.svelte'
  import HelpDm from './lib/HelpDm.svelte'
  import HelpPage from './lib/HelpPage.svelte'
  import FillTodo from './lib/FillTodo.svelte'
  import Icon from './lib/Icon.svelte'
  import MapsDm from './lib/MapsDm.svelte'
  import type { MapPlace } from './lib/MapPage.svelte'
  import { mapLink, pinsByArticle } from './lib/pins'
  import NewArticle from './lib/NewArticle.svelte'
  import PaneToggle from './lib/PaneToggle.svelte'
  import PlayerView from './lib/PlayerView.svelte'
  import PublishPanel from './lib/PublishPanel.svelte'
  import { drawShared } from './lib/bookfile'
  import RefCard from './lib/RefCard.svelte'
  import RefEntryForm from './lib/RefEntryForm.svelte'
  import RefNote from './lib/RefNote.svelte'
  import RefsPage from './lib/RefsPage.svelte'
  import { about, refs, type RefAt } from './lib/refs.svelte'
  import RuleCard from './lib/RuleCard.svelte'
  import { rules, type Rule } from './lib/rules.svelte'
  import RevealPanel from './lib/RevealPanel.svelte'
  import SearchBox from './lib/SearchBox.svelte'
  import SettingsWindow from './lib/SettingsWindow.svelte'
  import TodoPanel from './lib/TodoPanel.svelte'
  import { hold, measureBar, place } from './lib/place'
  import { load } from './lib/theme'
  import { tip, tips } from './lib/tip'
  import { whose } from './lib/words'
  import { inWorld, world } from './lib/world.svelte'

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
  let page = $state<'book' | 'beats' | 'maps' | 'refs' | 'group' | 'help'>('book')
  let versions = $state.raw<VersionCount[]>([])
  let changeAt = $state<string>()
  let deleting = $state.raw<NamedId>()
  let noting = $state(false) // notes about the group that aren't saved
  let bookAt = 0 // where the book was scrolled to when the other page opened
  let fillings = $state.raw<Filling[]>([]) // asked one at a time
  let undo = $state.raw<{ message: string; files: FilledFile[] }>()

  const remembered = {
    get: (key: string) => { try { return localStorage.getItem(key) } catch { return null } },
    set: (key: string, value: string | null) => { try { if (value) localStorage.setItem(key, value); else localStorage.removeItem(key) } catch { /* lasts until the page closes */ } },
  }
  let mapAt = $state.raw<MapPlace>({})
  let mode = $state<Mode>(remembered.get('genesis-mode') === 'play' ? 'play' : 'build')
  let chosen = $state(remembered.get(inWorld('genesis-group')))
  let players = $state.raw<Players>()
  let playerView = $state(false)
  // Windows over the page, for short jobs. Longer ones sit beside the book, in `panel`.
  let making = $state.raw<NewHere>()
  let publishing = $state(false)
  let looking = $state.raw<{ name: string; at?: RefAt }>()
  let fixing = $state.raw<RefAt>()
  let ruling = $state.raw<{ start: Rule; others: Rule[] }>()
  const openRule = (start?: Rule) => { if (start) ruling = { start, others: rules.find(`rule:${start.name}`, start.edition) } }
  const look = (name: string, at?: RefAt) => (looking = { name, at })
  let settings = $state<'display' | 'worlds' | 'groups' | 'types' | 'site'>()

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
  /** Either way the site is uploaded again. After turning them on, wait until the service answers. */
  async function turnComments(on: boolean) {
    await (on ? api.commentsOn() : api.commentsOff())
    await watchSite()
    if (!on) return comments.refresh()
    for (let n = 0; n < 20; n++) {
      await comments.refresh()
      if (comments.state === 'on') return
      await new Promise((r) => setTimeout(r, 3000))
    }
    throw new Error("It's turned on, but not answering yet. Give it a few minutes, then look here again.")
  }

  const groups = $derived(book?.readers.filter((r) => r.id !== 'dm') ?? [])
  /** The group being played with. Reveals and the player view start with it. */
  const group = $derived(groups.find((g) => g.id === chosen) ?? groups[0])
  /** Whose version Build is showing. Empty for the base, which it always starts with, so a change is never meant for the wrong one by accident. */
  let writing = $state('')
  /** The group whose version is on screen. In Play that is always the group at the table. */
  const version = $derived(mode === 'play' ? group : groups.find((g) => g.id === writing))
  const tally = $derived(versions.find((v) => v.id === version?.id))
  /** In a group's version, only that group's marker. */
  const maps = $derived((book?.maps ?? []).map((m) => (version ? { ...m, markers: m.markers.filter((k) => k.group === version.id) } : m)))
  const pinsOn = $derived(pinsByArticle(maps))
  /** A pin that players can't see: in a group's version that group, in the base any of them. */
  const hidden = (p: BookPin) => (version ? !p.knownBy?.includes(version.id) || !!p.waiting?.includes(version.id) : !p.edit?.knownToAll && !p.knownBy?.length)
  function showMap(at: MapPlace) {
    if (!leave()) return
    panel = undefined; dirty = false
    mapAt = at
    show('maps')
  }
  const edits = $derived(new Set(players?.groups.flatMap((g) => [...g.added, ...g.changed, ...g.removed])).size)
  const jobs = $derived(todos.reduce((n, t) => n + t.places.length, 0))

  async function pickGroup(id: string, select: HTMLSelectElement) {
    if (!leaveNotes()) { select.value = group?.id ?? ''; return }
    if (panel && panel.kind !== 'comments' && panel.kind !== 'reveal') { if (!leave()) { select.value = group?.id ?? ''; return } panel = undefined; dirty = false }
    chosen = id
    remembered.set(inWorld('genesis-group'), id)
    await turn()
  }
  /** In Build: goes to the base, or to one group's version. */
  async function write(id: string, select?: HTMLSelectElement) {
    if (!leaveNotes()) { if (select) select.value = writing; return }
    if (panel && panel.kind !== 'comments') { if (!leave()) { if (select) select.value = writing; return } panel = undefined; dirty = false }
    writing = id
    if (page === 'group' && !id) await show('book')
    await turn()
  }
  let asked = 0
  /** The base, if that group has just been deleted. */
  const theirs = (whose?: string): Promise<[Book, Beat[]]> => Promise.all([api.book(whose), api.beats(whose)]).catch((e) => { if (!whose) throw e; return theirs() })
  /** Fetches the book for whoever's version is on screen now, and keeps the place in it. */
  async function turn() {
    const [mine, back] = [++asked, page === 'book' ? hold(true) : undefined]
    const [next, moments] = await theirs(version?.id)
    if (mine !== asked) return
    ;[book, beats] = [next, moments]
    await back?.()
  }
  /** Switches the buttons, and closes anything that belongs to the other half. The book stays where it is. */
  async function setMode(next: Mode) {
    const closing = panel && panel.kind !== 'comments'
    if (mode === next || (closing && !leave()) || !leaveNotes()) return
    noting = false
    // On the beats page, keep whichever beat is at the top of the screen.
    const beat = page === 'beats' && scrollY > 200 ? [...document.querySelectorAll('.line > li')].find((e) => e.getBoundingClientRect().bottom > 160) : undefined
    const back = page === 'help' || page === 'maps' || page === 'refs' || page === 'group' ? undefined : hold(beat ?? true)
    if (closing) { panel = undefined; dirty = false }
    mode = next
    remembered.set('genesis-mode', next === 'play' ? next : null)
    if (page === 'group' && !version) await show('book')
    if (back) await back()
    else if (page === 'help') await show('book')
    await turn()
  }

  async function refresh() {
    const [mine, whose] = [++asked, version?.id]
    const [next, ...rest] = await Promise.all([theirs(whose), api.todos(), api.publishPreview(), api.versions()])
    ;[todos, players, versions] = rest
    if (mine === asked) [book, beats] = next
    if (mine === asked && version?.id !== whose) [book, beats] = await theirs(version?.id) // which groups there are is only known now
    if (page === 'group' && !version) await show('book')
    await tick()
    drawShared().then(async (made) => { if (made) players = await api.publishPreview() }).catch(() => {}) // in the background, so a reveal at the table doesn't wait
  }

  async function show(next: typeof page) {
    if (page === next) return
    if (page === 'group' && noting && !confirm('Leave without saving your notes?')) return
    noting = false
    if (page === 'book') bookAt = scrollY
    page = next
    await tick()
    scrollTo(0, next === 'book' ? bookAt : next === 'maps' ? 0 : Math.min(scrollY, document.querySelector('.cover')?.clientHeight ?? 0))
  }
  function showHelp() {
    settings = undefined
    if (!leave()) return
    panel = undefined; dirty = false
    show('help')
  }
  /** A link to an article, followed from another page or its search box. */
  async function followed(e: MouseEvent) {
    const ref = (e.target as Element).closest?.<HTMLElement>('[data-ref]')
    if (ref) { look(ref.dataset.ref!); return }
    const rule = (e.target as Element).closest?.<HTMLElement>('[data-rule]')
    if (rule) { if (!e.composedPath().some((x) => (x as Element).classList?.contains('rulecard'))) openRule(rules.at(...(rule.dataset.rule!.split('/') as [string, string]))); return }
    if ((e.target as Element).closest?.('[data-shared]')) return // in a preview, where it only shows what players get
    const place = mapLink((e.target as Element).closest?.('a[href^="#"]')?.getAttribute('href'), maps)
    if (place) { e.preventDefault(); showMap(place); return }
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
  function reach(b: Beat) {
    open({ kind: 'reveal', title: b.name, items: b.reveals.filter((x) => !x.missing).map((x) => ({ article: x.article, part: x.part })), beat: b })
  }

  const leave = () => !dirty || confirm('Leave without saving your changes?')
  const leaveNotes = () => !noting || confirm('Leave without saving your notes?')
  /** Beside the page that's open. The outline and the to-dos are about the book, and a map leaves no room beside it, so those go to the book first. */
  async function open(p: Panel) {
    if (!leave()) return
    if (page === 'maps' || (page !== 'book' && (p.kind === 'outline' || p.kind === 'todos'))) {
      if (!leaveNotes()) return
      noting = false
      await show('book')
    }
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

  function showChanges(id?: string) {
    if (!leave()) return
    if (panel?.kind !== 'comments') { panel = undefined; dirty = false }
    changeAt = id
    show('group')
  }
  async function editFrom(c: VersionChange) {
    if (c.type === 'pin') { const map = maps.find((m) => m.pins.some((p) => 'pin/' + p.id === c.id)); if (map) showMap({ map: map.id, pin: c.id.slice(4) }) }
    else if (c.type === 'map') showMap({ map: c.id.slice(4) })
    else if (c.id === 'order') open({ kind: 'outline' })
    else if (c.id === 'beat-order') show('beats')
    else if (c.type === 'beat') open({ kind: 'beat', beat: beats.find((b) => 'beat/' + b.id === c.id) })
    else if (c.type === 'chapter') { await goToHolder('ch-' + c.id.slice(9)); open({ kind: 'chapter', slug: c.id.slice(9), title: c.name, which: 'intro' }) }
    else { await goToArticle(c.id); open({ kind: 'article', id: c.id }) }
  }
  /** From the base to one group's version of something, without leaving the page. */
  async function toVersion(name: string, id?: string) {
    const g = groups.find((x) => x.name === name)
    if (!g) return
    await write(g.id)
    if (id && !id.startsWith('chapters/')) goToArticle(id)
  }
  /** Deletes from the base, after asking who keeps it. From a group's version, it only leaves their story. */
  async function takeOut(a: NamedId) {
    if (!leave()) return
    if (!version) { deleting = a; return }
    let own: boolean, stamp: string
    try { ({ own, version: stamp } = await api.deleteEffects(a.id, version.id)) } catch (e) { alert((e as Error).message); return }
    if (!confirm(own ? `Delete ${a.name}? Only ${version.name} have it, so it will be gone.` : `Leave ${a.name} out of ${whose(version.name)} story? ${a.id.startsWith('beat/') || !world.playerPage ? '' : 'Players lose it when you next publish. '}You can bring it back on the group page.`)) return
    try { await api.leaveOut(version.id, { article: a.id, version: stamp }); if (panel?.kind !== 'comments') panel = undefined; dirty = false; await saved() } catch (e) { alert((e as Error).message) }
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
    const inside = version && mark.closest('article')?.id
    if (inside) return open({ kind: 'article', id: idOf(inside) }) // to-dos are filled in everywhere at once, and this is one group's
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
    if (t.classList.contains('missing')) making = { name: t.textContent ?? '' }
  }

  function pressed(e: KeyboardEvent) {
    const t = e.target as HTMLElement
    if ((e.key === 'Enter' || e.key === ' ') && t.classList.contains('todo')) { e.preventDefault(); fillMark(t) }
  }

  function newHere() {
    const chapter = place().map((id) => document.getElementById(id)?.closest('section')?.id.slice(3)).find(Boolean)
    making = { name: '', chapter: book?.chapters.find((c) => c.slug === chapter)?.title }
  }
  async function made(a: Article) {
    making = undefined
    await refresh()
    await goToArticle(a.id)
    open({ kind: 'article', id: a.id, fresh: true })
  }

  onMount(async () => {
    try { await refresh() } catch (e) { error = (e as Error).message; return }
    document.title = book!.title + ' - Genesis'
    watchSite()
    comments.refresh()
    refs.refresh().catch(() => {}) // the rest works without them
    rules.load('/api/rules/').then(async () => (rules.sharing = await api.ruleSharing())).catch(() => {})
    setInterval(() => { if (document.visibilityState === 'visible' && comments.state !== 'off' && comments.state !== 'ready') comments.refresh() }, 20_000)
    if (location.hash) document.getElementById(location.hash.slice(1))?.scrollIntoView()
  })
</script>

<svelte:document onclick={followed} />
<svelte:window onbeforeunload={(e) => { if (dirty || noting) e.preventDefault() }} />

{#if world.moved}<div class="whose moved" role="alert"><span>{world.moved}</span><button type="button" onclick={() => location.reload()}>Reload</button></div>{/if}
{#if error}<div class="fatal" role="alert"><p>{error}</p>
  {#each world.all.filter((w) => w.id !== world.id) as w (w.id)}<button type="button" class="quiet" onclick={async () => { await api.openWorld(w.id); await api.worldReady(w.id); location.reload() }}>Open {w.title} instead</button>{/each}</div>{/if}

{#if book}
  <div class={{ seams, editing: !!panel, paged: page !== 'book', mapping: page === 'maps' }}>
    <header class="cover">
      <h1>{book.title}</h1>
      {#if book.cover}<Cover src="/api/images/{book.cover}" {colors} />{/if}
    </header>

    <div class="bar" {@attach measureBar}>
      <div>
        <PaneToggle />
        <div class="mode" role="group" aria-label="What you're doing">
          <button aria-pressed={mode === 'build'} onclick={() => setMode('build')} {@attach tip('Write and arrange your world')}>Build</button>
          <button aria-pressed={mode === 'play'} onclick={() => setMode('play')} {@attach tip('Run a session, and look after your groups')}>Play{#if mode === 'build' && comments.fresh} <span class="count">{comments.fresh}<span class="sr"> new comments</span></span>{/if}</button>
        </div>
        <SearchBox book={{ ...book, maps }} {openRule} allRules={() => show('refs')}
          more={(q) => refs.search(q, 5).map((at) => ({ name: at.entry.name, about: about(at), open: () => look(at.entry.name, at) }))} />
        {#snippet mapsButton(about: string)}<button aria-pressed={page === 'maps'} onclick={() => (page === 'maps' ? show('book') : showMap(mapAt))} {@attach tip(about)}>Maps</button>{/snippet}
        {#snippet refsButton()}<button aria-pressed={page === 'refs'} onclick={() => show(page === 'refs' ? 'book' : 'refs')} {@attach tip('Look things up in the rules and in your own books')}>References</button>{/snippet}
        {#snippet beatsButton(about: string)}<button aria-pressed={page === 'beats'} onclick={() => show(page === 'beats' ? 'book' : 'beats')} {@attach tip(about)}>Story beats</button>{/snippet}
        {#snippet groupButton()}<button aria-pressed={page === 'group'} onclick={() => (page === 'group' ? show('book') : showChanges())} {@attach tip(`Where ${version?.name} are, your notes, what they've done, and what's different for them`)}>Group page{#if tally?.conflicts} <span class="count">{tally.conflicts}<span class="sr"> to decide</span></span>{/if}</button>{/snippet}
        {#if mode === 'build'}
          {#if groups.length}<select aria-label="Whose version you're writing" value={version?.id ?? ''} onchange={(e) => write(e.currentTarget.value, e.currentTarget)} {@attach tip('The base is what every group starts from. Or change something for one group only')}><option value="">Base</option>{#each groups as g (g.id)}<option value={g.id}>{g.name}</option>{/each}</select>{/if}
          <button class="sq" aria-label="Show articles" aria-pressed={seams} onclick={() => { const back = hold(true); seams = !seams; back() }} {@attach tip('Show where each article begins, who knows it, and where intros can go')}><Icon name="edges" /></button>
          {#if version}{@render groupButton()}{/if}
          <button onclick={() => open({ kind: 'outline' })} {@attach tip('Change the order of the book and its chapters')}>Outline</button>
          {@render mapsButton('Add maps, and pin notes and articles to them')}
          {@render beatsButton('Plan the moments when the party learns something')}
          {@render refsButton()}
          {#if !version}<button onclick={() => open({ kind: 'todos' })} {@attach tip('Every gap you still have to fill in')}>To-dos{#if jobs} <span class="count">{jobs}</span>{/if}</button>{/if}
          <button class="add" onclick={newHere} {@attach tip(version ? `Write something only ${version.name} have. It starts hidden from them` : 'Write something new. It starts hidden from players')}>New article</button>
        {:else}
          {#if group}<select aria-label="Group at the table" value={group.id} onchange={(e) => pickGroup(e.currentTarget.value, e.currentTarget)} {@attach tip('Who you are playing with. Reveals go to this group')}>{#each groups as g (g.id)}<option value={g.id}>{g.name}</option>{/each}</select>
          {:else}<button onclick={() => (settings = 'groups')} {@attach tip('Add the first group of players')}>Add a group</button>{/if}
          {#if group}{@render groupButton()}{/if}
          {@render mapsButton('Where this group is, and what to show them')}
          {@render beatsButton('How far this group has got, and what to reveal next')}
          {@render refsButton()}
          {#if world.playerPage}<button onclick={() => comment(undefined)} {@attach tip("Your comments and your players'")}>Comments{#if comments.fresh} <span class="count">{comments.fresh}<span class="sr"> new</span></span>{/if}</button>{/if}
          {#if group}<button onclick={() => (playerView = true)} {@attach tip(`See exactly what ${group.name} see`)}>Player view</button>{/if}
          {#if group}<button class="sq" aria-label="New article for {group.name}" onclick={newHere} {@attach tip(`Write something new that only ${group.name} have`)}><Icon name="plus" /></button>{/if}
          {#if world.playerPage}<button class="add" onclick={() => { publishing = true; refresh() }} {@attach tip('Send your edits to players. You see what will change first')}>Publish{#if edits} <span class="count">{edits}<span class="sr"> {edits === 1 ? 'change' : 'changes'}</span></span>{/if}</button>{/if}
        {/if}
        <button class="sq gear" aria-label="Settings" onclick={() => (settings = 'display')} {@attach tip('Settings: display, worlds, groups, article types, player site and help')}><Icon name="gear" /></button>
      </div>
    </div>

    {#if version && mode === 'build'}<div class="whose" role="status"><span>You're changing <b>{whose(version.name)} version</b>. The base and other groups stay as they are.</span><button type="button" onclick={() => write('')}>Back to the base</button></div>{/if}
    {#if book.problems.length && mode === 'build'}
      <details class="problems">
        <summary>{book.problems.length} to check</summary>
        <ul>{#each book.problems as p (p)}<li>{p}</li>{/each}</ul>
      </details>
    {/if}

    <div class="view">
      <Contents {book} />
      <!-- svelte-ignore a11y_no_noninteractive_element_interactions -->
      <main hidden={page !== 'book'} onclick={clicked} onkeydown={pressed} {@attach tips}><BookView {book} {seams} {mode} group={group?.name} {open} beat={(id) => { const b = beats.find((x) => x.id === id); if (b && mode === 'play') reach(b); else if (b) open({ kind: 'beat', beat: b }) }} comment={world.playerPage ? commentOn : undefined} counts={comments.openIn} pins={pinsOn} showPin={(map, pin) => showMap({ map, pin })} quiet={hidden} version={version?.name} {showChanges} showVersion={toVersion}>{#snippet after(i)}{#if i.reference}<RefNote name={i.reference} shown={!!i.showReference} open={look} />{/if}{/snippet}</BookView></main>
      {#if page === 'book' && world.playerPage}<CommentLayer {comments} {book} start={(t) => comment(t)} openThread={(id) => comment(undefined, id)} />{/if}
      {#if page === 'beats'}<main class="beats"><BeatsPage {beats} {mode} {groups} {group} version={mode === 'build' ? version : undefined} changes={showChanges} showVersion={toVersion} {reach} edit={(beat) => open({ kind: 'beat', beat })} add={() => open({ kind: 'beat' })} go={goToArticle} changed={refresh} /></main>{/if}
      {#if page === 'refs'}<main class="beats refs"><RefsPage {mode} changed={refresh} sent={watchSite} open={(at) => look(at.entry.name, at)} {openRule} /></main>{/if}
      {#if page === 'maps'}<main class="maps"><MapsDm {maps} {mode} {groups} {group} {version} remove={takeOut} changes={showChanges} showVersion={toVersion} bind:at={mapAt} article={(a) => goToArticle(a)} quiet={hidden} changed={refresh} sent={watchSite} /></main>{/if}
      {#if page === 'group' && version}<main class="beats gpage"><GroupPage group={version} {maps} first={changeAt} bind:dirty={noting} edit={editFrom} go={goToArticle} showMap={(map, pin) => showMap({ map, pin })} showBeats={() => show('beats')} changed={refresh} /></main>{/if}
      {#if page === 'help'}<main class="guide"><HelpPage back={() => show('book')} intro="The first half is exactly what your players see under Help. Yours follows it.">{#snippet more()}<HelpDm />{/snippet}</HelpPage></main>{/if}
      {#if panel}{#key `${opened} ${panel.kind === 'reveal' ? group?.id : ''}`}
        {#if panel.kind === 'reveal'}<RevealPanel title={panel.title} items={panel.items} beat={panel.beat} group={group?.id ?? ''} {groups} {site} done={async () => { await saved(); watchSite() }} {close} />
        {:else if panel.kind === 'beat'}<BeatEditor beat={panel.beat} {version} bind:dirty saved={refresh} remove={() => { const b = panel?.kind === 'beat' && panel.beat; if (b) takeOut({ id: 'beat/' + b.id, name: b.name }) }} {close} />
        {:else if panel.kind === 'comments'}<CommentsPanel {comments} {book} settings={() => (settings = 'site')} {close} />
        {:else if panel.kind === 'todos'}<TodoPanel {todos} {fill} go={goTo} edit={editPlace} {close} />
        {:else}<Editor {panel} {book} {version} canSend={!!players?.published} bind:dirty {saved} sent={watchSite} remove={takeOut} add={(after) => (making = { name: '', after })} {close} />{/if}
      {/key}{/if}
    </div>
    {#if playerView && players?.groups.length}<PlayerView groups={players.groups} published={players.published} start={group?.id} close={() => (playerView = false)} />{/if}
    {#if deleting}<DeleteArticle article={deleting} deleted={async () => { deleting = undefined; panel = undefined; dirty = false; await saved() }} close={() => (deleting = undefined)} />{/if}
    {#if making}<NewArticle from={making} {book} {version} created={made} close={() => (making = undefined)} />{/if}
    {#if publishing}<PublishPanel {players} {site} changed={() => saved()} sent={watchSite} settings={() => { publishing = false; settings = 'groups' }} close={() => (publishing = false)} />{/if}
    {#if looking}{#key looking}<RefCard name={looking.name} first={looking.at} library={() => { looking = undefined; show('refs') }} edit={mode === 'build' ? (at) => { looking = undefined; fixing = at } : undefined} close={() => (looking = undefined)} />{/key}{/if}
    {#if ruling}{#key ruling}<RuleCard start={ruling.start} others={ruling.others} link={(r) => rules.link(r)} close={() => (ruling = undefined)} />{/key}{/if}
    {#if fixing}<RefEntryForm book={fixing.book} at={fixing} close={() => (fixing = undefined)} saved={async () => { await refs.refresh(); fixing = undefined; refresh() }} />{/if}
    {#if settings}<SettingsWindow start={settings} bind:colors {players} {site} comments={comments.state} changed={() => saved()} sent={watchSite} {turnComments} help={showHelp} leaving={() => { if (!leave() || !leaveNotes()) return false; panel = undefined; dirty = false; noting = false; return true }} close={() => (settings = undefined)} />{/if}
    {#if fillings.length}{#key fillings[0]}<FillTodo filling={fillings[0]} done={filledIn} close={(f) => (fillings = fillings.filter((x) => x !== f))} />{/key}{/if}
    {#if mode === 'play'}<Dice away={!!panel} />{/if}
    <div class="toast" role="status">{#if undo}<span>{undo.message}</span>{#if undo.files.length}<button onclick={undoFill}>Undo</button>{/if}<button aria-label="Dismiss" onclick={() => (undo = undefined)}>×</button>{:else if toast}<span>{toast}</span>{#if site?.state === 'failed'}<button onclick={async () => { await api.sendSite(); watchSite() }}>Send again</button>{/if}{/if}</div>
  </div>
{/if}
