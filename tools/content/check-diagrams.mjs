// Parses every mermaid diagram in an items.json with the frontend's mermaid version.
//   node tools/content/check-diagrams.mjs <items.json>
import fs from 'node:fs'
import path from 'node:path'
import { fileURLToPath, pathToFileURL } from 'node:url'
import { createRequire } from 'node:module'

const front = path.resolve(path.dirname(fileURLToPath(import.meta.url)), '../../../LearningApp-frontend')
const require = createRequire(path.join(front, 'package.json'))
// Without a browser DOMPurify has no addHook/sanitize, and flowchart parsing calls them: stub them
// (only parsing is checked here, nothing is rendered).
const mermaidPath = require.resolve('mermaid')
// mermaid imports DOMPurify's ESM build, so patch that same module instance
const purifyPath = path.join(path.dirname(createRequire(mermaidPath).resolve('dompurify')), 'purify.es.mjs')
const purify = (await import(pathToFileURL(purifyPath).href)).default
purify.addHook ??= () => {}
purify.removeHook ??= () => {}
purify.removeAllHooks ??= () => {}
purify.sanitize = s => s
const mermaid = (await import(pathToFileURL(mermaidPath).href)).default

const items = JSON.parse(fs.readFileSync(process.argv[2], 'utf8'))
let bad = 0, total = 0
const walk = async (n, pos) => {
  if (n.type === 'diagram') {
    total++
    try { await mermaid.parse(n.attrs.source) }
    catch (e) { bad++; console.log(`#${pos}: ${String(e?.message ?? e).split('\n').slice(0, 4).join(' | ')}`) }
  }
  for (const c of n.content || []) await walk(c, pos)
}
for (const it of items) await walk(it.Content, it.Position)
console.log(bad ? `${bad} of ${total} diagrams have errors` : `all ${total} diagrams parse`)
process.exit(bad ? 1 : 0)
