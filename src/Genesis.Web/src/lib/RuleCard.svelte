<script lang="ts">
  import { rules, ruleKind, type Rule } from './rules.svelte'
  import { renderRule } from './ruletext'
  import Icon from './Icon.svelte'
  import { tip } from './tip'
  import Window from './Window.svelte'

  // One entry of the free rules, for the DM and for players. Links in it open in the same window.
  let { start, others = [], link, close }: { start: Rule; /** Other things with this name. */ others?: Rule[]; /** For the DM: copies a link to it. */ link?: (r: Rule) => string; close: () => void } = $props()

  // svelte-ignore state_referenced_locally
  let trail = $state.raw<Rule[]>([start])
  let both = $state(false)
  let said = $state('')
  let body: HTMLElement
  const rule = $derived(trail[trail.length - 1])
  const twin = $derived(rules.twin(rule))
  const shown = $derived(both && twin ? [rule, twin].toSorted((a, b) => b.edition.localeCompare(a.edition)) : [rule])
  const same = $derived(trail.length === 1 ? others.filter((o) => o.edition === rule.edition) : [])
  const key = (r: Rule) => `${r.edition}/${r.id}`

  function go(next: Rule[]) { trail = next; said = ''; body?.closest('.scroll')?.scrollTo(0, 0) }
  function edition(e: string) { if (rule.edition !== e && twin) go([...trail.slice(0, -1), twin]); both = false }
  function clicked(e: MouseEvent) {
    const to = (e.target as Element).closest<HTMLElement>('[data-rule]')?.dataset.rule?.split('/')
    const r = to && rules.at(to[0], to[1])
    if (r) go([...trail, r])
  }
  async function copy() {
    const l = `[[${link!(rule)}]]`
    try { await navigator.clipboard.writeText(l); said = 'Copied. Paste it into any article' } catch { said = `Type ${l} in an article` }
  }
</script>

<Window title={both && twin && twin.name !== rule.name ? `${shown[0].name} and ${shown[1].name}` : rule.name} kind="refcard rulecard{both && twin ? ' both' : ''}" light {close}>
  <p class="help">{ruleKind[rule.kind]}{['rule', 'feature', 'class', 'gear', 'species'].includes(rule.kind) && rule.about !== ruleKind[rule.kind] ? `, ${rule.about}` : ''}{twin ? '' : rules.has(rule.kind) ? `. Only in the ${rule.edition} rules` : `, ${rule.edition} rules`}</p>
  <div class="seg refbar">
    {#if trail.length > 1}<button type="button" class="quiet back" onclick={() => go(trail.slice(0, -1))} {@attach tip(`Back to ${trail[trail.length - 2].name}`)}><Icon name="left" /> Back</button>{/if}
    {#if twin}<div class="seg" role="group" aria-label="Edition">
      <button type="button" class="quiet" aria-pressed={!both && rule.edition === '2024'} onclick={() => edition('2024')} {@attach tip('The 2024 rules')}>2024</button>
      <button type="button" class="quiet" aria-pressed={!both && rule.edition === '2014'} onclick={() => edition('2014')} {@attach tip('The 2014 rules')}>2014</button>
      <button type="button" class="quiet" aria-pressed={both} onclick={() => (both = true)} {@attach tip('Both, next to each other')}>Compare</button></div>{/if}
    {#if same.length > 1}<select aria-label="Other entries with this name" value={key(rule)} onchange={(e) => { const r = same.find((s) => key(s) === e.currentTarget.value); if (r) go([r]) }}>{#each same as s (key(s))}<option value={key(s)}>{ruleKind[s.kind]}{s.about && s.about !== ruleKind[s.kind] ? `, ${s.about.replace(/ \(.*/, '')}` : ''}</option>{/each}</select>{/if}
  </div>
  <!-- svelte-ignore a11y_click_events_have_key_events, a11y_no_static_element_interactions -->
  <div class="rule-text" bind:this={body} onclick={clicked}>
    {#each shown as r (key(r))}
      <section class={r.kind} aria-label="{r.name}, {r.edition} rules">
        {#if shown.length > 1}<p class="edition">{r.name}, {r.edition}</p>{/if}
        {#await rules.text(r)}<p class="help">Opening it.</p>{:then t}{@html renderRule(r, t)}{:catch e}<div class="error" role="alert">{(e as Error).message}</div>{/await}
      </section>
    {/each}
  </div>
  {#snippet footer()}
    {#if link}<button type="button" class="quiet" onclick={copy} {@attach tip('Copies a link you can paste into any article')}>Copy link</button>{/if}
    <span role="status">{said || (shown.length > 1 ? 'From SRD 5.2.1 and 5.1, CC-BY-4.0' : `From SRD ${rule.edition === '2024' ? '5.2.1' : '5.1'}, CC-BY-4.0`)}</span>
  {/snippet}
</Window>
