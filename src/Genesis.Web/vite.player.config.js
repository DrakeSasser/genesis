import { defineConfig } from 'vite'
import { svelte } from '@sveltejs/vite-plugin-svelte'

// The page players get. Built apart from the DM's app so none of the editing code can end up in it.
export default defineConfig({
  plugins: [svelte()],
  base: './',
  build: { outDir: '../Genesis.Api/player', emptyOutDir: true, modulePreload: false, rollupOptions: { input: 'player.html' } },
})
