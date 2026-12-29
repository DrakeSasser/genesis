// Runs last in "npm run build". Notes which source the pages were built from, so Genesis can tell
// when a git pull has brought newer source. FrontEnd.cs works out the same value: keep the two alike.
import { createHash } from 'node:crypto'
import { readdirSync, readFileSync, writeFileSync } from 'node:fs'

const files = []
function walk(folder) {
  for (const e of readdirSync(folder || '.', { withFileTypes: true })) {
    if (e.name === 'node_modules' || e.name.startsWith('.')) continue
    if (e.isDirectory()) walk(`${folder}${e.name}/`)
    else files.push(folder + e.name)
  }
}
walk('')
const hash = createHash('sha256')
for (const f of files.sort()) {
  hash.update(f + '\n')
  hash.update(readFileSync(f).filter((b) => b !== 13)) // git may change line endings
}
writeFileSync('../Genesis.Api/wwwroot/built.txt', hash.digest('hex'))
