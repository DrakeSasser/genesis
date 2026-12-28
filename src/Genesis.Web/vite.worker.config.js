import { defineConfig } from 'vite'

// The comment service, as one small file. Genesis fills in __GENESIS_SITE__ and uploads it with the player pages.
export default defineConfig({
  build: { outDir: '../Genesis.Api/worker', emptyOutDir: true, minify: false, target: 'es2022', lib: { entry: 'worker/index.ts', formats: ['es'], fileName: () => 'worker.js' } },
})
