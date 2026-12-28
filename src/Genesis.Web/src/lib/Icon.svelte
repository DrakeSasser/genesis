<script lang="ts">
  const paths = {
    chevron: 'M9 6l6 6-6 6',
    expand: 'M7 9l5-5 5 5M7 15l5 5 5-5',
    collapse: 'M7 4l5 5 5-5M7 20l5-5 5 5',
    up: 'M12 19V5M6 11l6-6 6 6',
    down: 'M12 5v14M6 13l6 6 6-6',
    comment: 'M4 5h16v11H10l-4 4v-4H4z',
    edges: 'M4 4h16v6H4zM4 14h16v6H4z',
    gear: 'M12 9a3 3 0 1 0 0 6a3 3 0 1 0 0-6M10.3 3h3.4l.5 2.6l1.9 1.1l2.5-.9l1.7 3l-2 1.7v2.9l2 1.7l-1.7 3l-2.5-.9l-1.9 1.1l-.5 2.7h-3.4l-.5-2.7l-1.9-1.1l-2.5.9l-1.7-3l2-1.7v-2.9l-2-1.7l1.7-3l2.5.9l1.9-1.1z',
    pane: 'M4 5h16v14H4zM10 5v14',
  }
  let { name }: { name: keyof typeof paths } = $props()
</script>

<svg viewBox="0 0 24 24" aria-hidden="true"><path d={paths[name]} /></svg>
