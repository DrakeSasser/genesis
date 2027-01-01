<script lang="ts">
  import { onMount, tick } from 'svelte'
  import { api, ApiError, type Article, type Book, type ChapterText, type NamedId, type OutlineText, type Panel, type Replaced } from './api'
  import Access from './Access.svelte'
  import BookLinks from './BookLinks.svelte'
  import FormatBar from './FormatBar.svelte'
  import PickRef from './PickRef.svelte'
  import { refs } from './refs.svelte'
  import { rules } from './rules.svelte'
  import TextBox from './TextBox.svelte'
  import { tip } from './tip'
  import { whose } from './words'

  let { panel, book, version, canSend = false, dirty = $bindable(), saved, sent, add, remove, close }: {
    panel: Panel; book: Book; dirty: boolean
    /** The group whose version this is. Without one, it's the base. */ version?: NamedId; /** Their page is online, so a change can go straight to it. */ canSend?: boolean
    /** Something is on its way to players. */ sent: () => void; /** Delete it, or take it out of this group's story. */ remove: (a: NamedId) => void
    saved: (anchor?: string, filled?: Replaced[], name?: string) => Promise<void>; /** Starts a new article after this one. */ add: (after: NamedId) => void; close: () => void
  } = $props()

  let names = $state<NamedId[]>([])
  let types = $state<string[]>([])
  let article = $state<Article>()
  let chapter = $state<ChapterText>()
  let outline = $state<OutlineText>()
  let had = $state<string[]>([])
  const groups = $derived(book.readers.filter((r) => r.id !== 'dm'))
  let status = $state('')
  let error = $state('')
  let conflict = $state(false)
  let busy = $state(false)
  let clean = $state('')
  let box = $state<TextBox>()
  let bar = $state<FormatBar>()
  let form: HTMLFormElement

  const now = $derived(JSON.stringify(article ?? chapter ?? outline ?? null))
  const which = $derived(panel.kind === 'chapter' ? panel.which : 'intro')
  $effect(() => { dirty = clean !== '' && now !== clean; if (dirty) status = '' })

  async function load() {
    error = ''; conflict = false; clean = ''
    try {
      if (panel.kind === 'article') { article = await api.article(panel.id, version?.id); had = article.groups }
      else if (panel.kind === 'chapter') chapter = await api.chapter(panel.slug, version?.id)
      else if (panel.kind === 'outline') outline = await api.outline(version?.id)
      ;[names, types] = await Promise.all([api.names(version?.id), api.types().then((all) => all.map((t) => t.name))])
      clean = now
      if (panel.kind === 'article' && panel.fresh) { await tick(); form.querySelector('textarea')?.focus({ preventScroll: true }) }
    } catch (e) { error = (e as Error).message }
  }
  onMount(load)

  async function save(send = false) {
    if (busy) return
    busy = true; error = ''
    try {
      const was = now
      let anchor: string | undefined
      let went = false
      let filled: Replaced[] = []
      const name = title
      if (article) {
        const { article: r, ...rest } = await (version ? api.saveTheirs(version.id, $state.snapshot(article), send) : api.saveArticle($state.snapshot(article), $state.snapshot(had)))
        had = r.groups
        filled = rest.filled
        if (rest.published) sent()
        went = rest.published
        anchor = r.id.replaceAll('/', '-')
        // Keep anything typed while the save was on its way.
        article = now === was ? r : { ...article, version: r.version }
        clean = JSON.stringify(r)
      } else if (chapter && panel.kind === 'chapter') {
        const { chapter: r, ...rest } = await api.saveChapter(panel.slug, $state.snapshot(chapter), version?.id)
        filled = rest.filled
        anchor = `${which}-${panel.slug}`
        chapter = now === was ? r : { ...chapter, version: r.version }
        clean = JSON.stringify(r)
      } else if (outline) {
        const r = await api.saveOutline($state.snapshot(outline), version?.id)
        outline = now === was ? r : { ...outline, version: r.version }
        clean = JSON.stringify(r)
      }
      dirty = now !== clean
      await saved(anchor, filled, name)
      names = await api.names(version?.id)
      status = went ? 'Saved, and on its way to players' : 'Saved'
    } catch (e) {
      error = (e as Error).message
      conflict = e instanceof ApiError && e.status === 409
    } finally { busy = false }
  }

  function keys(e: KeyboardEvent) {
    if ((e.ctrlKey || e.metaKey) && e.key.toLowerCase() === 's') { e.preventDefault(); save() }
  }

  const title = $derived(
    panel.kind === 'article' ? (article?.name ?? '') : panel.kind === 'chapter' ? `${panel.title}: ${panel.which}` : 'Outline',
  )
</script>

<svelte:window onkeydown={keys} />

<form bind:this={form} class="editor" aria-label={title} onsubmit={(e) => { e.preventDefault(); save() }}>
  <header>
    <h1>{title}{#if version}<small>For {version.name} only</small>{/if}</h1>
    <button type="button" class="quiet" onclick={close}>Close</button>
  </header>

  {#if error}
    <div class="error" role="alert">
      {error}
      {#if conflict}<p>Copy anything you want to keep, then load the newer version.</p><button type="button" onclick={load}>Load newer version</button>{/if}
    </div>
  {/if}

  {#snippet tools()}
    <FormatBar bind:this={bar} {box} />
    <div class="tools" role="toolbar" aria-label="Blocks and links">
      <button type="button" onclick={() => box?.block('dm')}>DM only</button>
      <button type="button" onclick={() => box?.block('hook')}>Possible plot</button>
      <button type="button" onclick={() => box?.block('read-aloud')}>Read aloud</button>
      <button type="button" onclick={() => { if (!box?.unblock()) status = 'Put the cursor inside a block first' }}>Remove block</button>
      <button type="button" onclick={() => box?.mark('[[', ']]')} {@attach tip('Link to another article')}>Article link</button>
      {#if refs.books.length}<button type="button" onclick={() => box?.mark('[[ref:', ']]')} {@attach tip('Link to an entry in your books')}>Book link</button>{/if}
      {#if rules.ready}<button type="button" onclick={() => box?.mark('[[rule:', ']]')} {@attach tip('Link to a condition, spell, creature or anything else in the free rules')}>Rules link</button>{/if}
      <button type="button" onclick={() => box?.mark('{todo: ', '}')}>To-do</button>
    </div>
  {/snippet}

  {#if article}
    <div class="fields">
      <label class="wide">Name<input id="f-name" bind:value={article.name} maxlength="120" required /></label>
      <label>Type<select id="f-type" bind:value={article.type}>{#each types as t (t)}<option>{t}</option>{/each}</select></label>
      {#if refs.books.length || article.reference}<PickRef bind:value={() => article?.reference ?? '', (v) => { if (article) { article.reference = v || null; if (!v) article.showReference = false } }} bind:show={article.showReference} name={article.name} />{/if}
      <Access bind:all={article.knownToAll} bind:groups={article.groups} choices={groups} {had} only={version} />
    </div>
    {@render tools()}
    <TextBox bind:this={box} bind:value={article.body} names={names.map((n) => n.name)} refs={refs.names} label="Article text" onlink={() => bar?.startLink()} />
    <BookLinks bind:text={article.body} />
  {:else if chapter}
    <div class="fields">
      <label>Players<select id="f-known" bind:value={chapter.knownToAll}><option value={false}>Intro and outro hidden</option><option value={true}>Shown to anyone who can see this chapter</option></select></label>
    </div>
    {@render tools()}
    <TextBox bind:this={box} bind:value={chapter[which]} names={names.map((n) => n.name)} refs={refs.names} label="Chapter {which}" onlink={() => bar?.startLink()} />
    <BookLinks bind:text={chapter[which]} />
  {:else if outline}
    {#if version}<p class="help">This is the order of {whose(version.name)} book. Whatever you don't move here keeps following the base.</p>{/if}
    <p class="help"><b># Title</b> starts a chapter. <b>= Title</b> is a heading inside it. Every other line is an article's name. Indent two spaces to nest. Move lines to reorder the book.</p>
    <TextBox bind:value={outline.text} names={[]} label="Outline" plain />
  {/if}

  <footer>
    <button class="save" disabled={busy || !dirty}>Save</button>
    <span role="status">{status || (dirty ? 'Unsaved changes' : '')}</span>
    {#if article}
      {#if version && canSend && article.knownToAll}<button type="button" class="quiet" disabled={busy} onclick={() => save(true)} {@attach tip(`Saves, and sends only this article to ${version.name} right away`)}>Save and send now</button>{/if}
      <button type="button" class="quiet" onclick={() => add({ id: article!.id, name: article!.name })}>New article after this</button>
      <button type="button" class="quiet" onclick={() => remove({ id: article!.id, name: article!.name })} {@attach tip(version ? `Takes it out of ${whose(version.name)} story. Other groups keep it` : 'Deletes it from the base. You see who it affects first')}>{version ? 'Leave out' : 'Delete'}</button>
    {/if}
  </footer>
</form>
