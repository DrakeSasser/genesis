<script lang="ts">
  import { api } from './api'
  import { readBook, type ReadBook } from './bookfile'
  import { kindName, refs } from './refs.svelte'
  import Window from './Window.svelte'

  let { saved, close }: { saved: () => Promise<void>; close: () => void } = $props()
  let file = $state.raw<File>()
  let read = $state.raw<ReadBook>()
  let name = $state('')
  let doing = $state('')
  let error = $state('')
  let over = $state(false)
  let box: HTMLInputElement

  async function choose(f: File | undefined) {
    if (!f || doing) return
    error = ''; read = undefined; doing = 'Opening it'
    try {
      read = await readBook(f, (n, of) => { doing = `Reading page ${n} of ${of}` })
      file = f
      name = read.title
    } catch (e) { error = (e as Error).message }
    doing = ''
    box.value = ''
  }
  async function save(e: SubmitEvent) {
    e.preventDefault()
    if (doing || !file || !read) return
    doing = 'Copying it in'; error = ''
    try {
      const id = await api.referenceFile(file)
      const had = refs.books.find((b) => b.id === id)
      if (had && !confirm(`${had.name} is already here. Replace its entries with these? Anything you corrected in it will be lost.`)) { doing = ''; return }
      await api.saveReference(id, { name, pages: read.pages, entries: read.entries })
      await saved()
    } catch (x) { error = (x as Error).message; doing = '' }
  }
  const counts = $derived(!read ? [] : (['monster', 'item', 'spell', 'table', 'section'] as const).map((k) => [k, read!.entries.filter((e) => e.kind === k).length] as const).filter(([, n]) => n))
  const id = $props.id()
</script>

<Window title="Add a book" kind="mapform" {close}>
  {#if error}<div class="error" role="alert">{error}</div>{/if}
  <form id="{id}-f" onsubmit={save}>
    <label class={{ drop: true, over }} ondragover={(e) => { e.preventDefault(); over = true }} ondragleave={() => (over = false)} ondrop={(e) => { e.preventDefault(); over = false; choose(e.dataTransfer?.files[0]) }}>
      <input bind:this={box} type="file" data-first accept="application/pdf,.pdf" onchange={(e) => choose(e.currentTarget.files?.[0])} />
      <b role="status">{doing || (read ? 'Choose a different PDF' : 'Choose a PDF, or drop it here')}</b>
      {#if !read && !doing}<span class="help">Books you've bought, homebrew, or the free rules. It needs text you can select.</span>{/if}
    </label>
    {#if read}
      {#if read.scanned}<p class="note"><b>This book has no text in it,</b> only pictures of pages. You can still open it and mark out entries by hand, but Genesis can't find them for you.</p>
      {:else}<p class="note">Found <b>{read.entries.length.toLocaleString()} entries</b> in {read.pages} pages: {counts.map(([k, n]) => `${n.toLocaleString()} ${kindName[k].toLowerCase()}${n === 1 ? '' : 's'}`).join(', ')}. Some will be a little off. You can fix any of them later.</p>{/if}
      <div class="fields"><label class="wide">Name<input bind:value={name} maxlength="160" autocomplete="off" required /></label></div>
    {/if}
    <p class="help">The book stays on this computer, and out of source control. Players only see its name and a page number, where you link to it.</p>
  </form>
  {#snippet footer()}<button class="save" form="{id}-f" disabled={!!doing || !read}>{doing.startsWith('Copying') ? doing : 'Add book'}</button>{/snippet}
</Window>
