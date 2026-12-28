import { readdirSync, readFileSync } from 'node:fs'
import { defineConfig } from 'vite'
import { svelte } from '@sveltejs/vite-plugin-svelte'

/** Fonts, picture decoders and colors that the PDF reader fetches when a book needs them. Only the DM's page has it. */
const pdfFiles = {
  name: 'pdf-files',
  generateBundle() {
    for (const [folder, wanted] of [['standard_fonts', /./], ['iccs', /./], ['wasm', /^(LICENSE|(jbig2|openjpeg|qcms_bg)\.wasm$)/]])
      for (const f of readdirSync(`node_modules/pdfjs-dist/${folder}`).filter((f) => wanted.test(f) && !/QUICKJS/.test(f)))
        this.emitFile({ type: 'asset', fileName: `pdf/${folder}/${f}`, source: readFileSync(`node_modules/pdfjs-dist/${folder}/${f}`) })
  },
}

// "npm run dev" serves the front end with live reload and passes /api on to the running C# app.
export default defineConfig({
  plugins: [svelte(), pdfFiles],
  build: { outDir: '../Genesis.Api/wwwroot', emptyOutDir: true, chunkSizeWarningLimit: 700 },
  server: { proxy: { '/api': 'http://localhost:5210', '/preview': 'http://localhost:5210' } },
})
