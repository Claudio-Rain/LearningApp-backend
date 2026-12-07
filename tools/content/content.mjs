#!/usr/bin/env node
// Pull a collection from the production DB, edit it offline, push it back.
//
//   node content.mjs pull "<title substring>"        -> content-work/<slug>/{items.json, all.txt}
//   node content.mjs build <dir> [--lang fa] [--order 1,2,11,...]
//                                                     -> <dir>/update.sql + prints the new titles
//   node content.mjs add <dir> <items.md>             -> new items from markdown ("=== <title>" per item)
//   node content.mjs split <dir> <position> <cards.md> -> one card becomes several, right where it was
//   node content.mjs summaries <dir>                -> <dir>/summaries.txt -> update.sql (share-picture answers)
//   node content.mjs push <dir>                     -> backup-server.sh, then applies update.sql
//
// all.txt holds every item's translatable text as segments:
//   "=== <position>" starts an item, segments are separated by a line "§".
//   ⟦n⟧ = inline formula n of that paragraph (keep every one),
//   «k|text» = text with mark set k (bold, colour...; keep every k),
//   #TITLE / #CALLOUT / #DIAGRAM / #PLOT.<field> = non-paragraph strings.
// For a translation, write <dir>/<lang>.txt (or <lang>-1.txt, <lang>-2.txt... concatenated
// in name order) with the same items and the same number of segments, in the same order.
// build then makes each answer "<LANG heading> + translated blocks + English heading + original",
// and each title "<translated> / <original>". Without --lang it only applies --order.
// --raw instead pushes items.json as edited by hand (any change: titles, content, difficulty).
import fs from 'node:fs'
import path from 'node:path'
import { execFileSync } from 'node:child_process'
import { fileURLToPath } from 'node:url'
import crypto from 'node:crypto'

const HERE = path.dirname(fileURLToPath(import.meta.url))
const BACKEND = path.resolve(HERE, '../..')
const WORK = path.resolve(BACKEND, '../content-work')
const ACCOUNT = 'learningapp'
const SSH = `${ACCOUNT}@ssh-${ACCOUNT}.alwaysdata.net`
const PSQL = `psql -v ON_ERROR_STOP=1 -h postgresql-${ACCOUNT}.alwaysdata.net -U ${ACCOUNT} ${ACCOUNT}_db`
const LANGS = { fa: 'فارسی', es: 'Español', de: 'Deutsch', fr: 'Français', it: 'Italiano', pt: 'Português' }
const LATEX_WORDS = { fa: { Area: 'مساحت', but: 'اما', 'such that': 'به طوری که' } }

// The rich title the app shows (math rendered), rebuilt from the plain Title every time it is
// written: "fa / en" becomes one paragraph per language, "$...$" becomes inline math.
// Without it the app shows the raw LaTeX, and a stale one shows an old title.
const titleDoc = title => ({
  type: 'doc',
  content: title.split(' / ').map(part => ({
    type: 'paragraph',
    content: part.split(/(\$[^$]+\$)/).filter(Boolean).map(s => s.startsWith('$') && s.endsWith('$') && s.length > 2
      ? { type: 'mathInline', attrs: { latex: s.slice(1, -1) } }
      : { type: 'text', text: s }),
  })),
})
const titleSql = title => `"TitleContent"=${lit(JSON.stringify(titleDoc(title)))}::jsonb`

// Does the item's rich title still say what its plain Title says? (Then it was not edited.)
// The front often holds more than the Title (answer options, the exercise's data), so it is
// kept as long as every " / " part of the Title still appears in it.
const keepsFront = it => {
  if (!it.TitleContent?.content) return false
  const text = n => n.type === 'text' ? n.text : n.attrs?.latex != null ? `$${n.attrs.latex}$` : (n.content || []).map(text).join(' ')
  const norm = s => s.replace(/\s+/g, ' ').trim()
  const front = norm(text(it.TitleContent))
  return it.Title.split(' / ').every(part => front.includes(norm(part)))
}
// The SET part for the front: kept as it is when untouched (or when the item never had a
// rich title: the app then shows the plain one), rebuilt from the Title when it was edited.
const frontSql = it =>
  !it.TitleContent ? null : keepsFront(it) ? `"TitleContent"=${lit(JSON.stringify(it.TitleContent))}::jsonb` : titleSql(it.Title)

const sql = (query, extraArgs = '-At') =>
  execFileSync('ssh', ['-o', 'BatchMode=yes', SSH, `${PSQL} ${extraArgs}`], { input: query, encoding: 'utf8', maxBuffer: 1 << 28 })
const lit = s => { if (s.includes('$Q$')) throw new Error('$Q$ in text'); return '$Q$' + s + '$Q$' }

// ---------- segments ----------
function encodeBlock(node) {
  const maths = [], marks = []
  let s = ''
  for (const c of node.content || []) {
    if (c.type === 'text') {
      if (c.marks?.length) {
        const key = JSON.stringify(c.marks)
        let k = marks.indexOf(key); if (k < 0) k = marks.push(key) - 1
        s += `«${k}|${c.text}»`
      } else s += c.text
    } else if (c.type === 'mathInline') s += `⟦${maths.push(c) - 1}⟧`
    else if (c.type === 'hardBreak') s += '⏎'
    else throw new Error('unsupported inline node ' + c.type)
  }
  return s
}
function segmentsOf(item) {
  const out = ['#TITLE ' + item.Title]
  const walk = n => {
    if (n.type === 'paragraph') { if (n.content?.length) out.push(encodeBlock(n)); return }
    if (n.type === 'callout' && n.attrs?.title) out.push('#CALLOUT ' + n.attrs.title)
    if (n.type === 'diagram') out.push('#DIAGRAM ' + n.attrs.source)
    if (n.type === 'functionPlot') {
      const a = n.attrs
      if (a.title) out.push('#PLOT.title ' + a.title)
      for (const l of a.labels || []) out.push('#PLOT.label ' + l)
      for (const k of ['vectors', 'points', 'lines']) for (const v of a[k] || []) if (v.label) out.push(`#PLOT.${k} ${v.label}`)
    }
    for (const c of n.content || []) walk(c)
  }
  walk(item.Content)
  return out
}
function readSegmentFile(dir, lang) {
  const files = fs.readdirSync(dir).filter(f => f === `${lang}.txt` || (f.startsWith(`${lang}-`) && f.endsWith('.txt'))).sort()
  if (!files.length) throw new Error(`no ${lang}.txt in ${dir}`)
  const text = files.map(f => fs.readFileSync(path.join(dir, f), 'utf8')).join('\n').replace(/\r/g, '')
  const byPos = {}
  for (const chunk of text.split(/^=== /m).slice(1)) {
    const nl = chunk.indexOf('\n')
    byPos[chunk.slice(0, nl).trim()] = chunk.slice(nl + 1).replace(/\n+$/, '').split('\n§\n')
  }
  return byPos
}

// ---------- translation ----------
function makeTranslator(lang) {
  const words = Object.entries(LATEX_WORDS[lang] || {})
  const latex = s => words.reduce((acc, [en, tr]) => acc.split(`\\text{${en}}`).join(`\\text{${tr}}`), s)
  function decode(src, str, where) {
    const maths = [], marks = []
    for (const c of src.content) {
      if (c.type === 'mathInline') maths.push(c)
      if (c.type === 'text' && c.marks?.length) { const k = JSON.stringify(c.marks); if (!marks.includes(k)) marks.push(k) }
    }
    const out = [], usedM = new Set(), usedK = new Set()
    const text = (t, mk) => { if (t) out.push(mk ? { type: 'text', text: t, marks: JSON.parse(mk) } : { type: 'text', text: t }) }
    const re = /⟦(\d+)⟧|«(\d+)\|([^»]*)»|⏎/g
    let last = 0, m
    while ((m = re.exec(str))) {
      text(str.slice(last, m.index))
      if (m[0] === '⏎') out.push({ type: 'hardBreak' })
      else if (m[1] !== undefined) {
        const n = +m[1]; if (!maths[n]) throw new Error(`${where}: no formula ⟦${n}⟧`)
        usedM.add(n); out.push({ ...maths[n], attrs: { ...maths[n].attrs, latex: latex(maths[n].attrs.latex) } })
      } else {
        const k = +m[2]; if (!marks[k]) throw new Error(`${where}: no mark ${k}`)
        usedK.add(k); text(m[3], marks[k])
      }
      last = re.lastIndex
    }
    text(str.slice(last))
    if (usedM.size !== maths.length) throw new Error(`${where}: uses formulas [${[...usedM]}] of ${maths.length}: ${str}`)
    if (usedK.size !== marks.length) throw new Error(`${where}: uses marks [${[...usedK]}] of ${marks.length}: ${str}`)
    return out
  }
  return function translate(node, segs, where) {
    const n = structuredClone(node)
    const take = prefix => {
      const s = segs.shift()
      if (s === undefined) throw new Error(`${where}: too few segments`)
      if (prefix ? !s.startsWith(prefix + ' ') && !s.startsWith(prefix + '\n') : s.startsWith('#'))
        throw new Error(`${where}: expected ${prefix || 'a paragraph'}, got: ${s.slice(0, 60)}`)
      return prefix ? s.slice(prefix.length + 1) : s
    }
    const walk = x => {
      if (x.type === 'paragraph') { if (x.content?.length) x.content = decode(x, take(), where); return }
      if (x.type === 'mathBlock') x.attrs.latex = latex(x.attrs.latex)
      if (x.type === 'callout' && x.attrs?.title) x.attrs.title = take('#CALLOUT')
      if (x.type === 'diagram') x.attrs.source = take('#DIAGRAM')
      if (x.type === 'functionPlot') {
        const a = x.attrs
        if (a.title) a.title = take('#PLOT.title')
        if (a.labels) a.labels = a.labels.map(() => take('#PLOT.label'))
        for (const k of ['vectors', 'points', 'lines']) for (const v of a[k] || []) if (v.label) v.label = take('#PLOT.' + k)
      }
      for (const c of x.content || []) walk(c)
    }
    walk(n)
    return n
  }
}

// Fails the build if any mermaid diagram doesn't parse (see check-diagrams.mjs).
function checkDiagrams(dir, items) {
  const json = JSON.stringify(items)
  if (!json.includes('"diagram"') && !json.includes('"latex"')) return
  const tmp = path.join(dir, '.diagrams-check.json')
  fs.writeFileSync(tmp, JSON.stringify(items))
  try { execFileSync(process.execPath, [path.join(HERE, 'check-diagrams.mjs'), tmp], { stdio: 'inherit' }) }
  catch { throw new Error('fix the diagrams above, then build again') }
  finally { fs.rmSync(tmp, { force: true }) }
}

// ---------- commands ----------
function pull(title) {
  if (!title) throw new Error('usage: pull "<collection title substring>"')
  const like = title.replace(/'/g, "''")
  // A title substring, or an exact collection Id. Each match comes with its parent path.
  let cols = JSON.parse(sql(`with recursive up as (
      select c."Id" start, c."ParentId" pid, 0 d, c."Title" t from "Collections" c where c."Title" ilike '%${like}%' or c."Id"='${like}'
      union all select up.start, p."ParentId", up.d+1, p."Title" from up join "Collections" p on p."Id"=up.pid)
    select coalesce(json_agg(json_build_object('id',c."Id",'title',c."Title",'n',c."NumberOfItems",
      'path',(select string_agg(t,' > ' order by d desc) from up where up.start=c."Id"))),'[]')
    from "Collections" c where c."Title" ilike '%${like}%' or c."Id"='${like}';`))
  const exact = cols.filter(c => c.id === title || c.title.trim().toLowerCase() === title.trim().toLowerCase())
  if (exact.length === 1) cols = exact
  if (cols.length !== 1) {
    console.log(cols.length ? 'Several matches; pass the Id of the one you want:' : 'No collection matches.')
    cols.forEach(c => console.log(` - ${c.path} (${c.n} items)  ${c.id}`)); process.exit(1)
  }
  const col = cols[0]
  const items = JSON.parse(sql(`select coalesce(json_agg(t order by t."Position"),'[]') from (select * from "LearningItems" where "CollectionId"='${col.id}') t;`))
  // Path-based name, so two collections with the same title don't share a folder.
  const dir = path.join(WORK, col.path.replace(/[^\w]+/g, '-').replace(/^-|-$/g, '').toLowerCase())
  fs.mkdirSync(dir, { recursive: true })
  fs.writeFileSync(path.join(dir, 'collection.json'), JSON.stringify(col, null, 2))
  fs.writeFileSync(path.join(dir, 'items.json'), JSON.stringify(items))
  fs.writeFileSync(path.join(dir, 'all.txt'), items.map(i => `=== ${i.Position}\n${segmentsOf(i).join('\n§\n')}`).join('\n') + '\n')
  console.log(`${col.title}: ${items.length} items -> ${dir}`)
  for (const i of items) console.log(`${i.Position}\t[d${i.Difficulty}]\t${i.Title}`)
}

function build(dir, args) {
  if (!dir) throw new Error('usage: build <dir> [--lang fa] [--order 3,1,2,...]')
  dir = path.resolve(dir)
  const opt = {}
  for (let i = 0; i < args.length; i++) {
    const k = args[i].replace(/^--/, '')
    if (k === 'raw') opt.raw = true; else opt[k] = args[++i]
  }
  const col = JSON.parse(fs.readFileSync(path.join(dir, 'collection.json'), 'utf8'))
  const items = JSON.parse(fs.readFileSync(path.join(dir, 'items.json'), 'utf8'))
  const newPos = {}
  if (opt.order) {
    const order = opt.order.split(',').map(Number)
    const have = items.map(i => i.Position).sort((a, b) => a - b).join()
    if ([...order].sort((a, b) => a - b).join() !== have) throw new Error(`--order must list every current position once: ${have}`)
    order.forEach((p, i) => (newPos[p] = i + 1))
  }
  const lang = opt.lang
  const tr = lang && readSegmentFile(dir, lang)
  const translate = lang && makeTranslator(lang)
  const heading = t => ({ type: 'paragraph', content: [{ type: 'text', text: t, marks: [{ type: 'bold' }] }] })
  const now = new Date(Date.now() - 3 * 3600e3).toISOString().slice(0, 19) + '-03:00'
  let out = 'BEGIN;\n'
  const preview = []
  for (const it of items) {
    const set = [`"LastModified"=${lit(now)}`]
    let title = it.Title
    if (lang) {
      const segs = tr[String(it.Position)]
      if (!segs) throw new Error(`${lang}: missing "=== ${it.Position}"`)
      const tTitle = segs.shift().replace(/^#TITLE /, '')
      const where = `${lang} item ${it.Position}`
      const blocks = it.Content.content.map(b => translate(b, segs, where))
      if (segs.length) throw new Error(`${where}: ${segs.length} extra segments`)
      const content = { type: 'doc', content: [heading(LANGS[lang] || lang), ...blocks, heading('English'), ...it.Content.content] }
      title = `${tTitle} / ${it.Title}`
      set.push(`"Title"=${lit(title)}`, titleSql(title), `"Content"=${lit(JSON.stringify(content))}::jsonb`, `"ShareSummary"=NULL`)
    }
    else if (opt.raw) {
      // Free-form edits: whatever was changed by hand in items.json (Title, Content, Difficulty...)
      // The rich title (the card's front: answer options, lists) is rebuilt only when the plain
      // Title no longer matches it; rebuilding an untouched one flattened its option lists.
      const front = frontSql(it)
      set.push(`"Title"=${lit(it.Title)}`, ...(front ? [front] : []), `"Content"=${lit(JSON.stringify(it.Content))}::jsonb`,
        `"Difficulty"=${it.Difficulty == null ? 'NULL' : Number(it.Difficulty)}`,
        `"Priority"=${it.Priority == null ? 'NULL' : Number(it.Priority)}`,
        // As items.json has it: when an answer is rewritten, rewrite (or empty) its ShareSummary too.
        `"ShareSummary"=${it.ShareSummary ? lit(it.ShareSummary) : 'NULL'}`)
    }
    const pos = newPos[it.Position] ?? it.Position
    if (opt.order) set.push(`"Position"=${pos}`)
    out += `UPDATE "LearningItems" SET ${set.join(', ')} WHERE "Id"=${lit(it.Id)};\n`
    preview.push([pos, title])
  }
  out += `UPDATE "Collections" SET "LastModified"=${lit(now)} WHERE "Id"=${lit(col.id)};\nCOMMIT;\n`
  if (opt.raw) checkDiagrams(dir, items)
  fs.writeFileSync(path.join(dir, 'update.sql'), out)
  preview.sort((a, b) => a[0] - b[0]).forEach(([p, t]) => console.log(`${p}. ${t.length > 110 ? t.slice(0, 110) + '…' : t}`))
  console.log(`OK -> ${path.join(dir, 'update.sql')}`)
}

// New items from markdown, converted with the app's own converter (src/utils/markdown.ts),
// so everything the app renders works: > [!tip] Title callouts, ```csharp, ```mermaid,
// ```plot, tables, $math$, ==highlight==, [text]{.blue}.
// File format: each item starts with a line "=== <title>"; the body is markdown.
// Difficulty comes from an "L1/L2/L3" title prefix (or an optional "difficulty: n" first line).
// Markdown file -> [{ title, diff, content }]. A line "{{keep N}}" reuses block N (1-based) of
// `source` (the card being split) as it is: its picture, plot or table, without redrawing it.
async function mdItems(file, source) {
  const front = path.resolve(BACKEND, '../LearningApp-frontend')
  const bundle = path.join(WORK, '.markdown.mjs')
  // bin/esbuild is a node script on Windows but the native binary on macOS/Linux
  const esbuild = path.join(front, 'node_modules/esbuild/bin/esbuild')
  const [cmd, pre] = process.platform === 'win32' ? [process.execPath, [esbuild]] : [esbuild, []]
  execFileSync(cmd, [...pre,
    path.join(front, 'src/utils/markdown.ts'), '--bundle', '--platform=node', '--format=esm',
    '--loader:.vue=empty', '--log-level=error', `--outfile=${bundle}`])
  const { markdownToTiptap } = await import('file:///' + bundle.replace(/\\/g, '/') + '?' + Date.now())
  const text = fs.readFileSync(path.resolve(file), 'utf8').replace(/\r/g, '')
  return text.split(/^=== /m).slice(1).map(chunk => {
    const nl = chunk.indexOf('\n')
    const title = chunk.slice(0, nl).trim()
    if (!title.endsWith('?')) console.warn(`WARNING: title is not a question: ${title}`)
    let body = chunk.slice(nl + 1)
    let diff = /^L(\d)\b/.exec(title)?.[1]
    const d = /^difficulty:\s*(\d)\s*\n/.exec(body); if (d) { diff = d[1]; body = body.slice(d[0].length) }
    // ![alt](img/x.svg) / (img/x.png): local pictures next to the .md file are embedded in
    // the item as base64 data URIs (no hosting needed; works in the web app and the extension).
    body = body.replace(/\]\((img\/[^)\s]+\.(svg|png|jpg|jpeg|webp))\)/g, (_, rel, ext) => {
      const mime = { svg: 'image/svg+xml', png: 'image/png', jpg: 'image/jpeg', jpeg: 'image/jpeg', webp: 'image/webp' }[ext]
      const bytes = fs.readFileSync(path.join(path.dirname(path.resolve(file)), rel))
      return `](data:${mime};base64,${bytes.toString('base64')})`
    })
    body = body.replace(/^\{\{keep (\d+)\}\}$/gm, 'KEEPBLOCK$1')
    const content = markdownToTiptap(body.trim())
    content.content = content.content.map(b => {
      const m = b.type === 'paragraph' && /^KEEPBLOCK(\d+)$/.exec(b.content?.[0]?.text ?? '')
      if (!m) return b
      const kept = source?.Content.content[m[1] - 1]
      if (!kept) throw new Error(`{{keep ${m[1]}}} in "${title}": the source card has no block ${m[1]}`)
      return kept
    })
    // A paragraph that starts in Persian/Arabic script but also holds Latin words is laid out
    // right-to-left by the app, which scrambles the English. Table cells are fine.
    const plain = n => n.text ?? (n.content || []).map(plain).join('')
    const walk = n => {
      if (n.type === 'table') return
      if (n.type === 'paragraph') {
        const s = plain(n)
        if (/^[^\p{L}]*[֐-ࣿ]/u.test(s) && /[A-Za-z]{3}/.test(s))
          console.warn(`WARNING: "${title}": line starts right-to-left but holds English: ${s.slice(0, 60)}`)
      }
      ;(n.content || []).forEach(walk)
    }
    walk(content)
    return { title, diff, content }
  })
}

const insertSql = (col, it, pos, now) =>
  `INSERT INTO "LearningItems" ("Id","CollectionId","Title","TitleContent","Content","Priority","Difficulty","DateCreated","LastModified","Position") VALUES (${lit(crypto.randomUUID())}, ${lit(col.id)}, ${lit(it.title)}, ${lit(JSON.stringify(titleDoc(it.title)))}::jsonb,${lit(JSON.stringify(it.content))}::jsonb, NULL, ${it.diff ? Number(it.diff) : 'NULL'}, ${lit(now)}, ${lit(now)}, ${pos});\n`

// Split one card into several: the first new card replaces the original (same Id, so its study
// history stays), the others go right after it and the later cards move down.
async function split(dir, posArg, file) {
  if (!dir || !posArg || !file) throw new Error('usage: split <dir> <position> <cards.md>')
  dir = path.resolve(dir)
  const col = JSON.parse(fs.readFileSync(path.join(dir, 'collection.json'), 'utf8'))
  const items = JSON.parse(fs.readFileSync(path.join(dir, 'items.json'), 'utf8'))
  const pos = Number(posArg)
  const orig = items.find(i => i.Position === pos)
  if (!orig) throw new Error(`no item at position ${pos}`)
  const parts = await mdItems(file, orig)
  if (parts.length < 2) throw new Error('a split needs at least 2 cards')
  const now = new Date(Date.now() - 3 * 3600e3).toISOString().slice(0, 19) + '-03:00'
  const [first, ...rest] = parts
  let out = 'BEGIN;\n'
  out += `UPDATE "LearningItems" SET "Position"="Position"+${rest.length}, "LastModified"=${lit(now)} WHERE "CollectionId"=${lit(col.id)} AND "Position">${pos};\n`
  out += `UPDATE "LearningItems" SET "Title"=${lit(first.title)}, ${titleSql(first.title)}, "Content"=${lit(JSON.stringify(first.content))}::jsonb, "ShareSummary"=NULL, "LastModified"=${lit(now)}${first.diff ? `, "Difficulty"=${Number(first.diff)}` : ''} WHERE "Id"=${lit(orig.Id)};\n`
  rest.forEach((it, i) => { out += insertSql(col, it, pos + 1 + i, now) })
  checkDiagrams(dir, parts.map((p, i) => ({ Position: pos + i, Content: p.content })))
  out += `UPDATE "Collections" SET "NumberOfItems"=(select count(*) from "LearningItems" where "CollectionId"=${lit(col.id)}), "LastModified"=${lit(now)} WHERE "Id"=${lit(col.id)};\nCOMMIT;\n`
  fs.writeFileSync(path.join(dir, 'update.sql'), out)
  console.log(`- ${pos}. ${orig.Title}`)
  parts.forEach((p, i) => console.log(`${pos + i}. ${p.title}  (${p.content.content.map(b => b.type).join(',')})`))
  const total = items.length + rest.length
  if (total > 12) console.warn(`WARNING: the collection now has ${total} cards (aim for 4-12): consider a new subcollection`)
  console.log(`${parts.length} cards from 1 -> ${path.join(dir, 'update.sql')} (run push)`)
}

async function add(dir, file, flag) {
  if (!dir || !file) throw new Error('usage: add <dir from pull> <items.md> [--at-start]')
  const atStart = flag === '--at-start'
  dir = path.resolve(dir)
  const col = JSON.parse(fs.readFileSync(path.join(dir, 'collection.json'), 'utf8'))
  const existing = JSON.parse(fs.readFileSync(path.join(dir, 'items.json'), 'utf8'))
  const now = new Date(Date.now() - 3 * 3600e3).toISOString().slice(0, 19) + '-03:00'
  const parts = await mdItems(file)
  let out = 'BEGIN;\n', n = 0
  const created = []
  // --at-start: new items take positions 1..n and the existing ones move down by n
  let pos = atStart ? 0 : Math.max(0, ...existing.map(i => i.Position ?? 0))
  if (atStart) out += `UPDATE "LearningItems" SET "Position"="Position"+${parts.length}, "LastModified"=${lit(now)} WHERE "CollectionId"=${lit(col.id)};\n`
  for (const it of parts) {
    created.push({ Position: pos + 1, Content: it.content })
    out += insertSql(col, it, ++pos, now)
    console.log(`${pos}. ${it.title}  (${it.content.content.map(b => b.type).join(',')})`)
    n++
  }
  checkDiagrams(dir, created)
  out += `UPDATE "Collections" SET "NumberOfItems"=(select count(*) from "LearningItems" where "CollectionId"=${lit(col.id)}), "LastModified"=${lit(now)} WHERE "Id"=${lit(col.id)};\nCOMMIT;\n`
  fs.writeFileSync(path.join(dir, 'update.sql'), out)
  console.log(`${n} new items -> ${path.join(dir, 'update.sql')} (run push)`)
}

// Delete items by position (with their study history), then renumber the rest 1..n.
function remove(dir, list) {
  if (!dir || !list) throw new Error('usage: remove <dir> <pos,pos,...>')
  dir = path.resolve(dir)
  const col = JSON.parse(fs.readFileSync(path.join(dir, 'collection.json'), 'utf8'))
  const items = JSON.parse(fs.readFileSync(path.join(dir, 'items.json'), 'utf8'))
  const drop = new Set(list.split(',').map(Number))
  const gone = items.filter(i => drop.has(i.Position))
  if (gone.length !== drop.size) throw new Error('unknown positions: ' + [...drop].filter(p => !gone.some(i => i.Position === p)))
  const now = new Date(Date.now() - 3 * 3600e3).toISOString().slice(0, 19) + '-03:00'
  const ids = gone.map(i => lit(i.Id)).join(',')
  let out = 'BEGIN;\n'
  for (const t of ['AttemptLogs', 'CardProgress', 'ExcludedItems']) out += `DELETE FROM "${t}" WHERE "LearningItemId" IN (${ids});\n`
  out += `DELETE FROM "LearningItems" WHERE "Id" IN (${ids});\n`
  let pos = 0
  for (const it of items.filter(i => !drop.has(i.Position)).sort((a, b) => a.Position - b.Position))
    if (it.Position !== ++pos) out += `UPDATE "LearningItems" SET "Position"=${pos}, "LastModified"=${lit(now)} WHERE "Id"=${lit(it.Id)};\n`
  out += `UPDATE "Collections" SET "NumberOfItems"=${pos}, "LastModified"=${lit(now)} WHERE "Id"=${lit(col.id)};\nCOMMIT;\n`
  fs.writeFileSync(path.join(dir, 'update.sql'), out)
  gone.forEach(i => console.log(`- ${i.Position}. ${i.Title}`))
  console.log(`${gone.length} to delete, ${pos} remain -> update.sql (run push)`)
}

// The "With answer" share picture's text, written ahead so sharing costs no API call.
// <dir>/summaries.txt: "=== <position>" then 2-4 short plain lines (<= 50 words, the card's
// language, no markdown). Only the listed items change.
function summaries(dir) {
  if (!dir) throw new Error('usage: summaries <dir>')
  dir = path.resolve(dir)
  const col = JSON.parse(fs.readFileSync(path.join(dir, 'collection.json'), 'utf8'))
  const items = JSON.parse(fs.readFileSync(path.join(dir, 'items.json'), 'utf8'))
  const byPos = new Map(items.map(i => [String(i.Position), i]))
  const now = new Date(Date.now() - 3 * 3600e3).toISOString().slice(0, 19) + '-03:00'
  let out = 'BEGIN;\n', n = 0
  for (const block of fs.readFileSync(path.join(dir, 'summaries.txt'), 'utf8').split(/^=== /m).slice(1)) {
    const [pos, ...rest] = block.split('\n')
    const it = byPos.get(pos.trim())
    if (!it) throw new Error(`summaries.txt: no item at position ${pos.trim()}`)
    const lines = rest.map(l => l.trim()).filter(Boolean)
    if (lines.length < 1 || lines.length > 4) throw new Error(`position ${pos.trim()}: ${lines.length} lines (want 1-4)`)
    // LastModified moves so the app's pull takes the new value.
    out += `UPDATE "LearningItems" SET "ShareSummary"=${lit(lines.join('\n'))}, "LastModified"=${lit(now)} WHERE "Id"=${lit(it.Id)};\n`
    n++
  }
  out += 'COMMIT;\n'
  fs.writeFileSync(path.join(dir, 'update.sql'), out)
  console.log(`${col.title}: ${n} summaries -> update.sql (run push)`)
}

// The local copy (LearningApp-backend/docker-compose.yml) to preview changes before production.
const LOCAL_CONTAINER = 'learningapp-backend-postgres-1'

function push(dir, flags = []) {
  if (!dir) throw new Error('usage: push <dir> [--local]')
  const file = path.join(path.resolve(dir), 'update.sql')
  if (flags.includes('--local')) {
    // Keeps update.sql, so the same changes can go to production afterwards.
    execFileSync('docker', ['exec', '-i', LOCAL_CONTAINER, 'psql', '-v', 'ON_ERROR_STOP=1', '-q', '-U', 'admin', '-d', 'learningdatabase'],
      { input: fs.readFileSync(file, 'utf8'), stdio: ['pipe', 'inherit', 'inherit'] })
    console.log(`Applied to the local DB (${LOCAL_CONTAINER}); update.sql kept for production`)
    return
  }
  execFileSync('bash', [path.join(BACKEND, 'backup-server.sh')], { stdio: 'inherit' })
  const res = sql(fs.readFileSync(file, 'utf8'), '-q')
  process.stdout.write(res)
  // Renamed so pushing twice can't apply (e.g. insert) the same changes again
  const done = file.replace(/update\.sql$/, `applied-${new Date().toISOString().slice(0, 19).replace(/[:T]/g, '-')}.sql`)
  fs.renameSync(file, done)
  console.log(`Applied -> ${done}`)
}

const [cmd, a, ...rest] = process.argv.slice(2)
try {
  if (cmd === 'pull') pull(a)
  else if (cmd === 'build') build(a, rest)
  else if (cmd === 'add') await add(a, rest[0], rest[1])
  else if (cmd === 'split') await split(a, rest[0], rest[1])
  else if (cmd === 'remove') remove(a, rest[0])
  else if (cmd === 'summaries') summaries(a)
  else if (cmd === 'push') push(a, rest)
  else { console.log('usage: pull "<title>" | build <dir> [--lang fa] [--order ...] [--raw] | add <dir> <items.md> | push <dir>'); process.exit(1) }
} catch (e) { console.error('ERROR: ' + e.message); process.exit(1) }
