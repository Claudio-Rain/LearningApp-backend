// Checks what could render as an error in the app, before it's pushed:
//  - every mermaid diagram parses (with the frontend's mermaid version),
//  - every formula renders with KaTeX + mhchem (\ce, \pu), like the app does.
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

const katexDir = path.dirname(require.resolve('katex/package.json'))
const katex = (await import(pathToFileURL(path.join(katexDir, 'dist/katex.mjs')).href)).default
await import(pathToFileURL(path.join(katexDir, 'dist/contrib/mhchem.mjs')).href)

const items = JSON.parse(fs.readFileSync(process.argv[2], 'utf8'))
let bad = 0, diagrams = 0, formulas = 0
const fail = (pos, what, e) => { bad++; console.log(`#${pos} ${what}: ${String(e?.message ?? e).split('\n').slice(0, 4).join(' | ')}`) }
const math = (pos, latex, display) => {
  formulas++
  try { katex.renderToString(latex, { displayMode: display, throwOnError: true, strict: 'ignore' }) }
  catch (e) { fail(pos, `formula "${latex.slice(0, 60)}"`, e) }
}
const walk = async (n, pos) => {
  if (n.type === 'diagram') {
    diagrams++
    try { await mermaid.parse(n.attrs.source) } catch (e) { fail(pos, 'diagram', e) }
  }
  if (n.type === 'mathInline' || n.type === 'mathBlock') math(pos, n.attrs.latex, n.type === 'mathBlock')
  if (n.type === 'callout' && n.attrs?.title) for (const m of n.attrs.title.matchAll(/\$([^$]+)\$/g)) math(pos, m[1], false)
  for (const c of n.content || []) await walk(c, pos)
}
for (const it of items) await walk(it.Content, it.Position)
console.log(bad ? `${bad} problem(s)` : `all ${diagrams} diagrams and ${formulas} formulas render`)
process.exit(bad ? 1 : 0)
