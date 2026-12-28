<script lang="ts">
  import { onMount } from 'svelte'
  import type { Comments } from './comments.svelte'

  let { comments }: { comments: Comments } = $props()
  let name = $state('')
  let dialog: HTMLDialogElement
  const id = $props.id()
  onMount(() => dialog.showModal())
</script>

<dialog bind:this={dialog} class="fill editor" aria-labelledby="{id}-t" onclose={() => comments.setName(name)}>
  <form onsubmit={(e) => { e.preventDefault(); dialog.close() }}>
    <h1 id="{id}-t">What's your name?</h1>
    <p>It's shown on any comments you write. There's no password, and you can change it later.</p>
    <label class="own">Your name<input bind:value={name} maxlength="40" autocomplete="nickname" required /></label>
    <footer><button class="save">Continue</button><button type="button" class="quiet" onclick={() => { name = ''; dialog.close() }}>Not now</button></footer>
  </form>
</dialog>
