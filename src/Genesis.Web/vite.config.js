import { defineConfig } from 'vite'
import { svelte } from '@sveltejs/vite-plugin-svelte'

// "npm run dev" serves the front end with live reload and passes /api on to the running C# app.
export default defineConfig({
  plugins: [svelte()],
  build: { outDir: '../Genesis.Api/wwwroot', emptyOutDir: true },
  server: { proxy: { '/api': 'http://localhost:5210', '/preview': 'http://localhost:5210' } },
})
