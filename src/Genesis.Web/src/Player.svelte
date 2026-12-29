<script lang="ts">
  import { onMount, tick } from 'svelte'
  import type { Book, SharedEntry } from './lib/api'
  import BookView from './lib/BookView.svelte'
  import CommentLayer from './lib/CommentLayer.svelte'
  import CommentsPanel from './lib/CommentsPanel.svelte'
  import { Comments, playerSource, type Target } from './lib/comments.svelte'
  import NamePrompt from './lib/NamePrompt.svelte'
  import Contents from './lib/Contents.svelte'
  import Cover from './lib/Cover.svelte'
  import HelpPage from './lib/HelpPage.svelte'
  import MapPage, { type MapPlace } from './lib/MapPage.svelte'
  import { mapLink, pinsByArticle } from './lib/pins'
  import Dice from './lib/Dice.svelte'
  import DisplaySettings from './lib/DisplaySettings.svelte'
  import PaneToggle from './lib/PaneToggle.svelte'
  import { hold, measureBar } from './lib/place'
  import Recent from './lib/Recent.svelte'
  import RuleCard from './lib/RuleCard.svelte'
  import { rules, type Rule } from './lib/rules.svelte'
  import RulesList from './lib/RulesList.svelte'
  import SharedCard from './lib/SharedCard.svelte'
  import SearchBox from './lib/SearchBox.svelte'
  import { load } from './lib/theme'

  // book.json was filtered for this group before it was uploaded, so there is nothing here to hide.
  let book = $state.raw<Book>()
  let failed = $state('')
  let news = $state('')
  let colors = $state(load())
  let last = ''

  // The last part of the address is this group's link. The DM's preview of this page has no comments.
  const here = location.pathname.split('/').filter(Boolean)
  const comments = here[0] === 'preview' ? undefined : new Comments(playerSource(here[here.length - 1] ?? ''))
  let panel = $state(false)
  let page = $state<'book' | 'maps' | 'rules' | 'help'>('book')
  let mapAt = $state.raw<MapPlace>({})
  let bookAt = 0
  let opened = $state.raw<SharedEntry>()
  let ruling = $state.raw<{ start: Rule; others: Rule[] }>()
  const openRule = (start?: Rule) => { if (start) ruling = { start, others: rules.find(`rule:${start.name}`, start.edition) } }
  const maps = $derived(book?.maps ?? [])
  const pinsOn = $derived(pinsByArticle(maps))
  async function show(next: typeof page) {
    if (page === next) return
    if (page === 'book') bookAt = scrollY
    if (next !== 'book') panel = false
    page = next
    await tick()
    scrollTo(0, next === 'book' ? bookAt : next === 'maps' ? 0 : Math.min(scrollY, document.querySelector('.cover')?.clientHeight ?? 0))
  }
  function showMap(at: MapPlace) { mapAt = at; show('maps') }
  async function goToArticle(anchor: string) {
    await show('book')
    document.getElementById(anchor)?.scrollIntoView()
  }
  /** A link into the book, followed from the help page, its search box or the message about something new. */
  async function followed(e: MouseEvent) {
    const key = (e.target as Element).closest?.<HTMLElement>('[data-shared]')?.dataset.shared
    if (key) { opened = book?.shared?.find((s) => s.key === key); return }
    const rule = (e.target as Element).closest?.<HTMLElement>('[data-rule]')
    if (rule) { if (!e.composedPath().some((x) => (x as Element).classList?.contains('rulecard'))) openRule(rules.at(...(rule.dataset.rule!.split('/') as [string, string]))); return }
    const link = (e.target as Element).closest?.('a[href^="#"]')?.getAttribute('href')
    const place = mapLink(link, maps)
    if (place) { e.preventDefault(); showMap(place); return }
    const to = page !== 'book' && link
    if (!to || to.startsWith('#help-')) return
    e.preventDefault()
    await goToArticle(to.slice(1))
  }
  const talking = $derived(!!comments && comments.state !== 'loading') // stays off if the DM hasn't turned comments on
  function setPanel(open: boolean) {
    if (panel === open) return
    const back = hold(true)
    panel = open
    back()
  }
  async function comment(target: Target | undefined, active?: string) {
    if (!comments) return
    await show('book')
    comments.target = target
    comments.active = active
    setPanel(true)
  }
  function commentOn(anchor: string) {
    const first = comments?.threads.find((t) => t.article === anchor && !t.resolved)
    comment(first ? undefined : { article: anchor, quote: '', nth: 0 }, first?.id)
  }

  const EVERY = 20_000 // how often an open page looks for something new

  async function refresh() {
    try {
      const r = await fetch('./book.json', { cache: 'no-cache' })
      if (r.status === 404) { failed = 'This link no longer works. Ask your DM for a new one.'; return }
      if (!r.ok) throw new Error()
      const text = await r.text()
      failed = ''
      if (text === last) return
      const next: Book = JSON.parse(text)
      const seen = new Set(book?.recent.map((i) => i.when + i.anchor))
      const learned = book ? next.recent.filter((i) => !seen.has(i.when + i.anchor)) : []
      const back = hold()
      book = next; last = text
      rules.from(next)
      if (learned.length) news = learned.length > 3 ? `${learned.length} new things` : learned.map((i) => i.name).join(', ')
      await back()
    } catch { if (!book) failed = "The book didn't load. Check your connection and reload the page." } // otherwise keep showing what is already here
  }

  onMount(() => {
    refresh().then(() => {
      if (book) document.title = book.title
      if (location.hash) document.getElementById(location.hash.slice(1))?.scrollIntoView()
    })
    comments?.refresh()
    rules.load('../rules/').catch(() => {}) // the book works without them
    const timer = setInterval(() => { if (document.visibilityState === 'visible') { refresh(); comments?.refresh() } }, EVERY)
    return () => clearInterval(timer)
  })
</script>

<svelte:document onclick={followed} onvisibilitychange={() => { if (document.visibilityState === 'visible') { refresh(); comments?.refresh() } }} />

{#if failed}<p class="fatal" role="alert">{failed}</p>{/if}

{#if book}
  <div class={{ editing: panel, paged: page !== 'book', mapping: page === 'maps' }}>
    <header class="cover"><h1>{book.title}</h1>{#if book.cover}<Cover src="./{book.cover}" {colors} />{/if}</header>
    <div class="bar" {@attach measureBar}><div><PaneToggle /><SearchBox {book} {openRule} allRules={() => show('rules')} />
      {#if talking}<button onclick={() => comment(undefined)}>Comments{#if comments?.fresh} <span class="count">{comments.fresh}<span class="sr"> new</span></span>{/if}</button>{/if}
      {#if maps.length}<button aria-pressed={page === 'maps'} onclick={() => (page === 'maps' ? show('book') : showMap(mapAt))}>Maps</button>{/if}
      {#if rules.ready}<button aria-pressed={page === 'rules'} onclick={() => show(page === 'rules' ? 'book' : 'rules')}>Rules</button>{/if}
      <button aria-pressed={page === 'help'} onclick={() => show(page === 'help' ? 'book' : 'help')}>Help</button>
      <DisplaySettings bind:colors /></div></div>
    <div class="view player">
      <Contents {book} />
      <main hidden={page !== 'book'}>
        {#if book.recent?.length}<Recent items={book.recent} />{/if}
        {#if book.chapters.length}<BookView {book} seams={false} open={() => {}} comment={talking ? commentOn : undefined} counts={comments?.openIn} pins={pinsOn} showPin={(map, pin) => showMap({ map, pin })} />
        {:else}<p class="empty">Nothing here yet. It fills in as you play. <b>Help</b>, at the top, explains how it works.</p>{/if}
      </main>
      {#if page === 'maps'}<main class="maps"><MapPage {maps} src={(f) => './' + f} bind:at={mapAt} article={goToArticle}>{#snippet empty()}<p>There's no map right now. It will come back if your DM shows it again.</p>{/snippet}</MapPage></main>{/if}
      {#if page === 'rules'}<main class="beats refs"><header class="intro-row"><h1>Rules</h1></header><RulesList open={openRule} player /></main>{/if}
      {#if page === 'help'}<main class="guide"><HelpPage comments={talking} back={() => show('book')} /></main>{/if}
      {#if panel && comments}<CommentsPanel {comments} {book} close={() => setPanel(false)} />{/if}
    </div>
    {#if talking && comments}
      {#if page === 'book'}<CommentLayer {comments} {book} start={(t) => comment(t)} openThread={(id) => comment(undefined, id)} />{/if}
      {#if comments.name === null}<NamePrompt {comments} />{/if}
    {/if}
  </div>
  {#if ruling}{#key ruling}<RuleCard start={ruling.start} others={ruling.others} close={() => (ruling = undefined)} />{/key}{/if}
  {#if opened}<SharedCard entry={opened} close={() => (opened = undefined)} />{/if}
  <Dice away={panel} />
  <div class="toast" role="status">
    {#if news}<a href="#recent" onclick={() => (news = '')}><b>You learned something new:</b> {news}</a><button aria-label="Dismiss" onclick={() => (news = '')}>×</button>{/if}
  </div>
{/if}
