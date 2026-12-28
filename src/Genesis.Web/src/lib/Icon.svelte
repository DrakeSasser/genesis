<script lang="ts">
  const paths = {
    chevron: 'M9 6l6 6-6 6',
    expand: 'M7 9l5-5 5 5M7 15l5 5 5-5',
    collapse: 'M7 4l5 5 5-5M7 20l5-5 5 5',
    up: 'M12 19V5M6 11l6-6 6 6',
    down: 'M12 5v14M6 13l6 6 6-6',
    comment: 'M4 5h16v11H10l-4 4v-4H4z',
    pane: 'M4 5h16v14H4zM10 5v14',
  }
  let { name }: { name: keyof typeof paths } = $props()
</script>

<svg viewBox="0 0 24 24" aria-hidden="true"><path d={paths[name]} /></svg>
