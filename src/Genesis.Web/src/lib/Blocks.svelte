<script lang="ts">
  import type { Block } from './api'
  import { render, renderInline, renderRunIn } from './markdown'
  import { tip } from './tip'

  let { blocks, runIn = '', reveal, to = '' }: { blocks: Block[]; runIn?: string; /** For the DM: reveal one DM-only block. */ reveal?: (index: number) => void; /** The group it would go to. */ to?: string } = $props()
  const labels = { dm: 'DM only', hook: 'Possible plot' } as const
</script>

{#each blocks as b, i (i)}
  {#if b.kind === 'stats'}
    <dl>
      {#each b.rows ?? [] as r (r.label)}<div><dt>{r.label}</dt><dd>{@html renderInline(r.value)}</dd></div>{/each}
    </dl>
  {:else if b.kind === 'dm' || b.kind === 'hook'}
    <aside class={b.kind}>
      <div class="lab"><b>{labels[b.kind]}</b>{#if b.knownBy?.length}<span>Known by {b.knownBy.join(', ')}</span>{/if}
        {#if reveal && b.index != null}<button type="button" onclick={() => reveal(b.index!)} {@attach tip(b.knownBy?.includes(to) ? `${to} already know this. Look at it, or take it back` : `Show this part to ${to || 'a group'}. You see the exact text first`)}>{b.knownBy?.includes(to) ? '✓ Known' : 'Reveal'}</button>{/if}</div>
      {@html render(b.text)}
    </aside>
  {:else if b.kind === 'read-aloud'}
    <blockquote>{@html render(b.text)}</blockquote>
  {:else if b.kind === 'source'}
    <p class="src from">{@html renderInline(b.text)}</p>
  {:else}
    {@html i === 0 && runIn ? renderRunIn(b.text, runIn) : render(b.text)}
  {/if}
{/each}
