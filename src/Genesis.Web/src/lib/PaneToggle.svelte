<script lang="ts">
  import Icon from './Icon.svelte'
  import { layout, setLayout } from './layout.svelte'
  import { hold } from './place'
  import { tip } from './tip'

  function toggle() {
    const back = hold(true)
    setLayout({ hidden: !layout.hidden })
    back()
  }
</script>

<button class="icon" aria-label="Contents pane" aria-expanded={!layout.hidden} aria-controls="contents" onclick={toggle}
  {@attach tip(layout.hidden ? 'Show the contents pane' : 'Hide the contents pane')}><Icon name="pane" /></button>
