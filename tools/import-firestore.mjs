// HISTORICAL (Phase B, 2026-11-29). Firestore was locked with deny-all rules
// after the final import, and the frontend no longer ships the firebase
// package, so this no longer runs as is. Kept as the record of how the data
// moved. The data itself is in learning-app/backups/firestore/.
//
// Copy every Firestore document into the backend through its API, keeping the
// Firestore ids, then read everything back and compare it field by field.
//
//   node tools/import-firestore.mjs ../LearningApp-frontend [https://learningapp.alwaysdata.net]
//
// Firestore is only read. Every write is a create-or-replace PUT under the
// document's id, so running it again updates rather than duplicates. It does
// not delete: a document removed from Firestore after an import stays on the
// server. The API key is asked for without echo (or taken from API_KEY).
import { createRequire } from 'node:module'
import { existsSync, readFileSync } from 'node:fs'
import { createInterface } from 'node:readline'
import { resolve } from 'node:path'

const [frontendArg, baseArg] = process.argv.slice(2)
const frontend = frontendArg && resolve(frontendArg)
if (!frontend) {
  console.error('Usage: node tools/import-firestore.mjs <path-to-LearningApp-frontend> [api-base-url]')
  process.exit(1)
}
const BASE = (baseArg ?? 'https://learningapp.alwaysdata.net').replace(/\/$/, '') + '/api'

// ── Firestore (read-only) ────────────────────────────────────────────────────
const require = createRequire(frontend + '/package.json')
const { initializeApp } = require('firebase/app')
const { getFirestore, collection, getDocs } = require('firebase/firestore')
// The frontend's Firebase config, read the way Vite does: .env, then
// .env.local on top. (The Mac checkout has .env.local; Windows has .env.)
const envFiles = ['.env', '.env.local'].map(f => `${frontend}/${f}`).filter(existsSync)
if (envFiles.length === 0) {
  console.error(`No .env or .env.local in ${frontend}`)
  process.exit(1)
}
const env = Object.fromEntries(envFiles.flatMap(f => readFileSync(f, 'utf8').split(/\r?\n/))
  .map(l => l.match(/^\s*(VITE_[A-Z_]+)\s*=\s*"?([^"]*)"?\s*$/)).filter(Boolean).map(m => [m[1], m[2]]))
const db = getFirestore(initializeApp({
  apiKey: env.VITE_FIREBASE_API_KEY, authDomain: env.VITE_FIREBASE_AUTH_DOMAIN,
  projectId: env.VITE_FIREBASE_PROJECT_ID, appId: env.VITE_FIREBASE_APP_ID,
}))

// Firestore collection → API route. Rows are { id, ...data }; `remoteId` is a
// stale copy of the doc id some documents carry, which the API doesn't store.
const TABLES = [
  ['categories', 'categories'],
  ['collections', 'collections'],
  ['learning_items', 'learningitems'],
  ['card_progress', 'cardprogress'],
  ['attempt_log', 'attemptlogs'],
  ['excluded_items', 'excludeditems'],
]

// ── API key ──────────────────────────────────────────────────────────────────
async function askHidden(prompt) {
  const rl = createInterface({ input: process.stdin, output: process.stdout, terminal: true })
  rl._writeToOutput = s => { if (s.includes(prompt)) rl.output.write(prompt) }
  const answer = await new Promise(resolve => rl.question(prompt, resolve))
  rl.close()
  process.stdout.write('\n')
  return answer.trim()
}
const API_KEY = process.env.API_KEY || await askHidden('API key: ')

// ── HTTP, with retries for rate limiting and transient errors ────────────────
const sleep = ms => new Promise(r => setTimeout(r, ms))
async function api(method, path, body) {
  for (let attempt = 1; ; attempt++) {
    const res = await fetch(`${BASE}/${path}`, {
      method,
      headers: { 'X-Api-Key': API_KEY, ...(body === undefined ? {} : { 'Content-Type': 'application/json' }) },
      body: body === undefined ? undefined : JSON.stringify(body),
    })
    if (res.ok) return res.status === 204 ? undefined : res.json()
    if (res.status === 401) throw new Error('The API rejected the key (401). Check it and run again.')
    if ((res.status === 429 || res.status >= 500) && attempt < 8) {
      await sleep(Math.min(500 * 2 ** attempt, 15000))
      continue
    }
    throw new Error(`${method} ${path} → ${res.status} ${await res.text()}`)
  }
}

async function inParallel(items, limit, fn) {
  let next = 0, done = 0
  const total = items.length
  const workers = Array.from({ length: Math.min(limit, total) }, async () => {
    while (next < total) {
      const item = items[next++]
      await fn(item)
      if (++done % 200 === 0 || done === total) process.stdout.write(`\r    ${done}/${total}`)
    }
  })
  await Promise.all(workers)
  if (total) process.stdout.write('\n')
}

const strip = ({ id, remoteId, ...data }) => data

// ── Compare: null and absent are the same (the API omits nulls) ──────────────
function same(a, b) {
  if (a === null || a === undefined) return b === null || b === undefined
  if (typeof a !== 'object' || a === null) return a === b
  if (Array.isArray(a)) return Array.isArray(b) && a.length === b.length && a.every((x, i) => same(x, b[i]))
  if (typeof b !== 'object' || b === null || Array.isArray(b)) return false
  const keys = new Set([...Object.keys(a), ...Object.keys(b)])
  return [...keys].every(k => same(a[k], b[k]))
}

// ── Run ──────────────────────────────────────────────────────────────────────
await api('GET', 'collections') // fails fast on a wrong key or unreachable API

let problems = 0
for (const [fsName, route] of TABLES) {
  const docs = (await getDocs(collection(db, fsName))).docs.map(d => ({ id: d.id, ...d.data() }))
  console.log(`${fsName}: ${docs.length} documents`)

  if (route === 'excludeditems') {
    for (let i = 0; i < docs.length; i += 500)
      await api('PUT', 'excludeditems', docs.slice(i, i + 500).map(d => ({ ...strip(d), id: d.id })))
    console.log(`    ${docs.length}/${docs.length}`)
  } else {
    await inParallel(docs, 6, d => api('PUT', `${route}/${encodeURIComponent(d.id)}`, strip(d)))
  }

  const server = new Map((await api('GET', route)).map(r => [r.id, r]))
  const missing = docs.filter(d => !server.has(d.id))
  const differ = docs.filter(d => server.has(d.id) && !same(strip(d), strip(server.get(d.id))))
  const extra = server.size - (docs.length - missing.length)
  console.log(`    on server: ${server.size}, missing: ${missing.length}, different: ${differ.length}, extra: ${extra}`)
  for (const d of [...missing, ...differ].slice(0, 5)) console.log(`      check id ${d.id}`)
  problems += missing.length + differ.length
}

const [settingsDoc] = (await getDocs(collection(db, 'app_settings'))).docs.filter(d => d.id === 'content_widget')
if (settingsDoc) {
  await api('PUT', 'settings/content_widget', settingsDoc.data())
  const back = await api('GET', 'settings/content_widget')
  const ok = same(settingsDoc.data(), back)
  console.log(`app_settings/content_widget: ${ok ? 'copied' : 'DIFFERENT'}`)
  if (!ok) problems++
}

console.log(problems === 0 ? '\nDone: the server matches Firestore exactly.' : `\nDone with ${problems} problem(s), listed above.`)
process.exit(problems === 0 ? 0 : 1)
