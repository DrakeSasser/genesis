<script lang="ts">
  import { onMount } from 'svelte'
  import { api, ApiError, type Article, type Book, type ChapterText, type NamedId, type OutlineText, type Panel, type Replaced } from './api'
  import Access from './Access.svelte'
  import TextBox from './TextBox.svelte'

  let { panel, book, dirty = $bindable(), saved, open, close }: {
    panel: Panel; book: Book; dirty: boolean
    saved: (anchor?: string, filled?: Replaced[], name?: string) => Promise<void>; open: (p: Panel) => void; close: () => void
  } = $props()

  let names = $state<NamedId[]>([])
  let types = $state<string[]>([])
  let article = $state<Article>()
  let chapter = $state<ChapterText>()
  let outline = $state<OutlineText>()
  let fresh = $state({ name: '', type: 'person', chapter: '', knownToAll: false, groups: [] as string[] })
  let had = $state<string[]>([])
  const groups = $derived(book.readers.filter((r) => r.id !== 'dm'))
  let status = $state('')
  let error = $state('')
  let conflict = $state(false)
  let busy = $state(false)
  let clean = $state('')
  let box = $state<TextBox>()

  const now = $derived(JSON.stringify(article ?? chapter ?? outline ?? fresh))
  const which = $derived(panel.kind === 'chapter' ? panel.which : 'intro')
  $effect(() => { dirty = clean !== '' && now !== clean; if (dirty) status = '' })

  async function load() {
    error = ''; conflict = false; clean = ''
    try {
      if (panel.kind === 'article') { article = await api.article(panel.id); had = article.groups }
      else if (panel.kind === 'chapter') chapter = await api.chapter(panel.slug)
      else if (panel.kind === 'outline') outline = await api.outline()
      else if (panel.kind === 'new') fresh = { ...fresh, name: panel.name, chapter: panel.chapter ?? book.chapters[0]?.title ?? '' }
      ;[names, types] = await Promise.all([api.names(), api.types()])
      clean = now
    } catch (e) { error = (e as Error).message }
  }
  onMount(load)

  async function save() {
    if (busy) return
    busy = true; error = ''
    try {
      if (panel.kind === 'new') {
        const a = await api.createArticle({ name: fresh.name, type: fresh.type, after: panel.after?.name, chapter: fresh.chapter, knownToAll: fresh.knownToAll, groups: $state.snapshot(fresh.groups) })
        clean = now; dirty = false
        await saved(a.id.replaceAll('/', '-'))
        open({ kind: 'article', id: a.id })
        return
      }
      const sent = now
      let anchor: string | undefined
      let filled: Replaced[] = []
      const name = title
      if (article) {
        const { article: r, ...rest } = await api.saveArticle($state.snapshot(article), $state.snapshot(had))
        had = r.groups
        filled = rest.filled
        anchor = r.id.replaceAll('/', '-')
        // Keep anything typed while the save was on its way.
        article = now === sent ? r : { ...article, version: r.version }
        clean = JSON.stringify(r)
      } else if (chapter && panel.kind === 'chapter') {
        const { chapter: r, ...rest } = await api.saveChapter(panel.slug, $state.snapshot(chapter))
        filled = rest.filled
        anchor = `${which}-${panel.slug}`
        chapter = now === sent ? r : { ...chapter, version: r.version }
        clean = JSON.stringify(r)
      } else if (outline) {
        const r = await api.saveOutline($state.snapshot(outline))
        outline = now === sent ? r : { ...outline, version: r.version }
        clean = JSON.stringify(r)
      }
      dirty = now !== clean
      await saved(anchor, filled, name)
      names = await api.names()
      status = 'Saved'
    } catch (e) {
      error = (e as Error).message
      conflict = e instanceof ApiError && e.status === 409
    } finally { busy = false }
  }

  function keys(e: KeyboardEvent) {
    if ((e.ctrlKey || e.metaKey) && e.key.toLowerCase() === 's') { e.preventDefault(); save() }
  }

  const title = $derived(
    panel.kind === 'article' ? (article?.name ?? '') : panel.kind === 'chapter' ? `${panel.title}: ${panel.which}` : panel.kind === 'outline' ? 'Outline' : 'New article',
  )
</script>

<svelte:window onkeydown={keys} />

<form class="editor" aria-label={title} onsubmit={(e) => { e.preventDefault(); save() }}>
  <header>
    <h1>{title}</h1>
    <button type="button" class="quiet" onclick={close}>Close</button>
  </header>

  {#if error}
    <div class="error" role="alert">
      {error}
      {#if conflict}<p>Copy anything you want to keep, then load the newer version.</p><button type="button" onclick={load}>Load newer version</button>{/if}
    </div>
  {/if}

  {#snippet tools()}
    <div class="tools" role="toolbar" aria-label="Formatting">
      <button type="button" onclick={() => box?.block('dm')}>DM only</button>
      <button type="button" onclick={() => box?.block('hook')}>Possible plot</button>
      <button type="button" onclick={() => box?.block('read-aloud')}>Read aloud</button>
      <button type="button" onclick={() => { if (!box?.unblock()) status = 'Put the cursor inside a block first' }}>Remove block</button>
      <button type="button" onclick={() => box?.mark('[[', ']]')}>Link</button>
      <button type="button" onclick={() => box?.mark('{todo: ', '}')}>To-do</button>
    </div>
  {/snippet}

  {#if article}
    <div class="fields">
      <label class="wide">Name<input id="f-name" bind:value={article.name} maxlength="120" required /></label>
      <label>Type<select id="f-type" bind:value={article.type}>{#each types as t (t)}<option>{t}</option>{/each}</select></label>
      <Access bind:all={article.knownToAll} bind:groups={article.groups} choices={groups} {had} />
    </div>
    {@render tools()}
    <TextBox bind:this={box} bind:value={article.body} names={names.map((n) => n.name)} label="Article text" />
  {:else if chapter}
    <div class="fields">
      <label>Players<select id="f-known" bind:value={chapter.knownToAll}><option value={false}>Intro and outro hidden</option><option value={true}>Shown to anyone who can see this chapter</option></select></label>
    </div>
    {@render tools()}
    <TextBox bind:this={box} bind:value={chapter[which]} names={names.map((n) => n.name)} label="Chapter {which}" />
  {:else if outline}
    <p class="help"><b># Title</b> starts a chapter. <b>= Title</b> is a heading inside it. Every other line is an article's name. Indent two spaces to nest. Move lines to reorder the book.</p>
    <TextBox bind:value={outline.text} names={[]} label="Outline" />
  {:else if panel.kind === 'new'}
    <div class="fields">
      <label class="wide">Name<input id="f-name" bind:value={fresh.name} maxlength="120" required {@attach (e) => e.focus({ preventScroll: true })} /></label>
      <label>Type<select id="f-type" bind:value={fresh.type}>{#each types as t (t)}<option>{t}</option>{/each}</select></label>
      {#if panel.after}<p class="help">Goes after {panel.after.name}.</p>
      {:else}<label>Chapter<select id="f-chapter" bind:value={fresh.chapter}>{#each book.chapters as c (c.slug)}<option>{c.title}</option>{/each}</select></label>{/if}
      <Access bind:all={fresh.knownToAll} bind:groups={fresh.groups} choices={groups} />
    </div>
  {/if}

  <footer>
    <button class="save" disabled={busy || !(dirty || panel.kind === 'new')}>{panel.kind === 'new' ? 'Create and write' : 'Save'}</button>
    <span role="status">{status || (dirty && panel.kind !== 'new' ? 'Unsaved changes' : '')}</span>
    {#if article}<button type="button" class="quiet" onclick={() => open({ kind: 'new', name: '', after: { id: article!.id, name: article!.name } })}>New article after this</button>{/if}
  </footer>
</form>
