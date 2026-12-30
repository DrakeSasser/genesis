<script lang="ts">
  import { onMount, tick } from 'svelte'
  import { api, type ArticleType } from './api'
  import { tip } from './tip'

  let { changed }: { changed: () => Promise<void> } = $props()
  let types = $state<ArticleType[]>()
  /** The type being renamed or removed, below its row. */
  let at = $state<{ name: string; doing: 'rename' | 'remove' }>()
  let text = $state('')
  let instead = $state('')
  let adding = $state('')
  let busy = $state(false)
  let error = $state('')
  let status = $state('')
  let list = $state<HTMLElement>()
  const mine = $derived(types?.filter((t) => !t.builtIn) ?? [])
  const builtIn = $derived(types?.filter((t) => t.builtIn) ?? [])
  const articles = (n: number) => `${n} ${n === 1 ? 'article' : 'articles'}`

  onMount(async () => { try { types = await api.types() } catch (e) { error = (e as Error).message } })

  async function start(t: ArticleType, doing: 'rename' | 'remove') {
    at = { name: t.name, doing }; error = ''; status = ''; text = t.name; instead = ''
    await tick()
    list?.querySelector<HTMLElement>('form input, form select, form .save')?.focus()
  }
  async function stop(back?: string) {
    const from = at
    at = undefined; error = ''
    await tick()
    const row = [...(list?.querySelectorAll<HTMLElement>('li') ?? [])].find((r) => r.dataset.type === (back ?? from?.name))
    ;(row?.querySelector<HTMLElement>(`button.${from?.doing}`) ?? document.getElementById('t-new'))?.focus()
  }
  // Leaves the row, and not the whole window.
  const escapes = (form: HTMLElement) => form.addEventListener('keydown', (e) => { if (e.key === 'Escape') { e.preventDefault(); e.stopPropagation(); void stop() } })
  /** `then` closes the row at once, so it can't close another one that is opened while the book reloads. */
  async function run(work: () => Promise<ArticleType[]>, done: string, moved: boolean, then: () => unknown) {
    if (busy) return false
    busy = true; error = ''; status = ''
    try { types = await work(); status = done } catch (e) { error = (e as Error).message }
    busy = false
    if (error) return
    then()
    if (moved) await changed()
  }
  async function rename(e: SubmitEvent, t: ArticleType) {
    e.preventDefault()
    const to = text.trim()
    if (to === t.name) return stop()
    await run(() => api.renameType(t.name, to), `Renamed to ${to}`, t.used > 0, () => stop(to))
  }
  async function remove(e: SubmitEvent, t: ArticleType) {
    e.preventDefault()
    await run(() => api.removeType(t.name, t.used ? instead : undefined), t.used ? `${t.name} removed. ${articles(t.used)} changed to ${instead}` : `${t.name} removed`, t.used > 0, () => stop())
  }
  async function add(e: SubmitEvent) {
    e.preventDefault()
    const name = adding.trim()
    at = undefined
    await run(() => api.addType(name), `${name} added`, false, () => (adding = ''))
  }
</script>

{#snippet wrong()}{#if error}<div class="error" role="alert">{error}</div>{/if}{/snippet}
{#if !at}{@render wrong()}{/if}
<p>Types are for sorting your own notes. Players never see them.</p>
<h2>Your types</h2>
<form class="new" onsubmit={add}><input id="t-new" aria-label="New type's name" placeholder="New type's name" bind:value={adding} maxlength="40" autocomplete="off" required /><button class="quiet" disabled={busy}>Add type</button></form>
<p role="status">{status}</p>
<ul class="types" bind:this={list}>
  {#each mine as t (t.name)}
    <li data-type={t.name}>
      <span><b>{t.name}</b> <span class="help">{t.used ? articles(t.used) : 'Not used'}</span></span>
      <span class="do">
        <button type="button" class="quiet rename" aria-label="Rename {t.name}" aria-expanded={at?.name === t.name && at.doing === 'rename'} onclick={() => start(t, 'rename')} {@attach tip('Change its name on every article that has it')}>Rename</button>
        <button type="button" class="quiet remove" aria-label="Remove {t.name}" aria-expanded={at?.name === t.name && at.doing === 'remove'} onclick={() => start(t, 'remove')} {@attach tip(t.used ? 'Take it off the list, and choose what its articles become' : 'Take it off the list')}>Remove</button>
      </span>
      {#if at?.name === t.name && at.doing === 'rename'}
        <form onsubmit={(e) => rename(e, t)} {@attach escapes}>
          {@render wrong()}
          <label>New name<input bind:value={text} maxlength="40" autocomplete="off" required /></label>
          <button class="save" disabled={busy}>Save</button><button type="button" class="quiet" onclick={() => stop()}>Cancel</button>
        </form>
      {:else if at?.name === t.name}
        <form onsubmit={(e) => remove(e, t)} {@attach escapes}>
          {@render wrong()}
          {#if t.used}<label>Change {t.used === 1 ? 'its article' : `its ${articles(t.used)}`} to<select bind:value={instead} required><option value="" disabled>Choose a type</option>{#each types?.filter((o) => o.name !== t.name) ?? [] as o (o.name)}<option>{o.name}</option>{/each}</select></label>
          {:else}<p>No article uses it.</p>{/if}
          <button class="save" disabled={busy}>Remove</button><button type="button" class="quiet" onclick={() => stop()}>Cancel</button>
        </form>
      {/if}
    </li>
  {:else}{#if types}<li><span class="help">None yet. Add one if nothing built in fits.</span></li>{/if}{/each}
</ul>
<h2>Built in</h2>
<ul class="types built-in">
  {#each builtIn as t (t.name)}<li><b>{t.name}</b> <span class="help">{t.used ? articles(t.used) : 'Not used'}</span></li>{/each}
</ul>
<p class="help">These are always here, and keep their names.</p>
