<script lang="ts">
  import { onMount, untrack } from 'svelte'
  import { api, type FilledFile, type Filling } from './api'
  import TextBox from './TextBox.svelte'

  let { filling, done, close }: { filling: Filling; done: (files: FilledFile[], message: string) => void; close: (f: Filling) => void } = $props()

  // Each to-do gets a dialog of its own, so these only need their starting values.
  const mine = untrack(() => filling)
  let value = $state(untrack(() => filling.value))
  let ticked = $state(untrack(() => filling.places.map(() => filling.ticked)))
  let names = $state<string[]>([])
  let error = $state('')
  let busy = $state(false)
  let dialog: HTMLDialogElement
  let finished = false
  const before = document.activeElement
  const caret = before instanceof HTMLTextAreaElement ? ([before.selectionStart, before.selectionEnd] as const) : undefined

  /** The browser returns focus by itself, but a text box comes back without its cursor and ignores typing. */
  function putBack() {
    if (!caret || !before?.isConnected) return
    const box = before as HTMLTextAreaElement
    box.blur()
    box.focus({ preventScroll: true })
    box.setSelectionRange(...caret)
  }
  const id = $props.id()

  const chosen = $derived(filling.places.filter((_, i) => ticked[i]))
  const many = $derived(filling.places.length > 1 || !!filling.from)
  const empty = $derived(!value.trim())
  const count = (n: number) => `${n} ${n === 1 ? 'place' : 'places'}`
  const kinds = { text: '', readaloud: '', dm: 'DM only', hook: 'Possible plot' }

  onMount(() => {
    dialog.showModal()
    api.names().then((n) => (names = n.map((x) => x.name)), () => {}) // only for link suggestions
  })

  async function send(value: string) {
    if (busy || !chosen.length) return
    busy = true; error = ''
    try {
      const files = await api.fillTodos(filling.text, value, $state.snapshot(chosen))
      finished = true
      dialog.close()
      putBack()
      done(files, `${value.trim() ? 'Filled in' : 'Removed from'} ${chosen.length === 1 ? chosen[0].name : count(chosen.length)}`)
    } catch (x) { error = (x as Error).message }
    busy = false
  }
</script>

<dialog bind:this={dialog} class="fill editor" aria-labelledby="{id}-t" onclose={() => { if (!finished) { putBack(); close(mine) } }}>
  <form onsubmit={(e) => { e.preventDefault(); if (!empty) send(value) }}>
    <h1 id="{id}-t">{filling.from ? 'Update the matching to-dos?' : 'Fill in a to-do'}</h1>
    <p><mark>{filling.text}</mark></p>
    {#if filling.from}<p>You just replaced this in {filling.from}. {filling.places.length === 1 ? 'One other place has' : `${filling.places.length} other places have`} exactly the same to-do.</p>{/if}
    {#if error}<div class="error" role="alert">{error}</div>{/if}
    <div>
      <div class="cap" aria-hidden="true">Replace it with</div>
      <TextBox bind:value {names} label="Replace it with" rows={2} />
    </div>
    <fieldset>
      <legend>{many ? 'Where' : 'How it will read'}</legend>
      {#if filling.places.length > 1}
        <label class="every"><input type="checkbox" checked={chosen.length === filling.places.length} indeterminate={chosen.length > 0 && chosen.length < filling.places.length}
          onchange={(e) => { const on = e.currentTarget.checked; ticked = ticked.map(() => on) }} /><b>All {count(filling.places.length)}</b></label>
      {/if}
      {#each filling.places as p, i (p.where + p.index)}
        {#snippet line()}
          <span><b>{p.name}</b>{#if kinds[p.kind]}<small>{kinds[p.kind]}</small>{/if}<span class="ctx">{p.before}{#if ticked[i] && !empty}<ins>{value.trim()}</ins>{:else}<mark>{filling.text}</mark>{/if}{p.after}</span></span>
        {/snippet}
        {#if many}<label><input type="checkbox" bind:checked={ticked[i]} />{@render line()}</label>{:else}<div class="only">{@render line()}</div>{/if}
      {/each}
    </fieldset>
    <footer>
      <button class="save" disabled={busy || empty || !chosen.length}>{filling.from ? 'Update' : 'Fill in'}{many ? ` ${count(chosen.length)}` : ''}</button>
      {#if empty}<button type="button" class="text" disabled={busy || !chosen.length} onclick={() => send('')}>Remove the to-do instead</button>{/if}
      <button type="button" class="quiet" onclick={() => dialog.close()}>{filling.from ? 'Leave them' : 'Cancel'}</button>
    </footer>
  </form>
</dialog>
