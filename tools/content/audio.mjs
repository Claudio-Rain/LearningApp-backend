#!/usr/bin/env node
// Spoken versions of a collection's cards, to listen to in the car or on a walk.
//
//   node audio.mjs <dir from pull> [--fa-voice fa-IR-FaridNeural] [--es-voice es-CL-LorenzoNeural]
//
// Reads <dir>/audio.txt, one script per card:
//   === <position>
//   es: ¿Cómo se dice "te extraño" en persa?     <- a line in a language (es, en, fa)
//   pause: 3                                     <- seconds of silence (time to answer)
//   fa-slow: دلم برات تنگ شده                     <- "-slow" = spoken at 70% speed
// Every card gets <dir>/audio/<position>.mp3, and an `audioClip` node at the top of its answer
// in items.json (the mp3 as a data URI, so it plays offline); then `content.mjs build --raw`
// and `push` as usual. <dir>/audio/all.mp3 is the whole collection in one file.
// Voices are Microsoft Edge's free neural voices (no key). Unchanged scripts are not regenerated.
import fs from 'node:fs'
import path from 'node:path'
import crypto from 'node:crypto'
import { MsEdgeTTS, OUTPUT_FORMAT } from 'msedge-tts'

const args = process.argv.slice(2)
const dir = path.resolve(args[0] ?? '')
const opt = k => { const i = args.indexOf(`--${k}`); return i > 0 ? args[i + 1] : undefined }
const VOICES = {
  es: opt('es-voice') ?? 'es-CL-CatalinaNeural',
  en: opt('en-voice') ?? 'en-US-AvaNeural',
  fa: opt('fa-voice') ?? 'fa-IR-DilaraNeural',
}
if (!fs.existsSync(path.join(dir, 'audio.txt'))) throw new Error('usage: audio.mjs <dir> (needs <dir>/audio.txt)')

// Edge returns MPEG-2 layer III, 24 kHz mono 48 kbps: 144-byte frames of 24 ms, no ID3 tag,
// so clips join by plain concatenation and silence is frames with empty side info.
const FRAME = Buffer.concat([Buffer.from('fff364c4', 'hex'), Buffer.alloc(140)])
const silence = s => Buffer.concat(Array(Math.round(s / 0.024)).fill(FRAME))
const GAP = silence(0.4)

const engines = {}
async function speak(lang, text, slow) {
  const voice = VOICES[lang]
  if (!voice) throw new Error(`unknown language "${lang}"`)
  for (let attempt = 1; ; attempt++) {
    try {
      if (!engines[voice]) {
        const tts = new MsEdgeTTS()
        await tts.setMetadata(voice, OUTPUT_FORMAT.AUDIO_24KHZ_48KBITRATE_MONO_MP3)
        engines[voice] = tts
      }
      const { audioStream } = engines[voice].toStream(text, slow ? { rate: '-30%' } : undefined)
      const chunks = []
      for await (const c of audioStream) chunks.push(c)
      return Buffer.concat(chunks)
    } catch (e) {
      delete engines[voice]
      if (attempt >= 3) throw new Error(`TTS failed for "${text}": ${e.message}`)
      await new Promise(r => setTimeout(r, 1500 * attempt))
    }
  }
}

const scripts = {}
for (const chunk of fs.readFileSync(path.join(dir, 'audio.txt'), 'utf8').replace(/\r/g, '').split(/^=== /m).slice(1)) {
  const [head, ...lines] = chunk.split('\n')
  scripts[head.trim()] = lines.map(l => l.trim()).filter(Boolean)
}

const out = path.join(dir, 'audio')
fs.mkdirSync(out, { recursive: true })
const itemsFile = path.join(dir, 'items.json')
const items = JSON.parse(fs.readFileSync(itemsFile, 'utf8')).sort((a, b) => a.Position - b.Position)
const all = []
for (const it of items) {
  const lines = scripts[String(it.Position)]
  if (!lines) continue
  const hash = crypto.createHash('sha1').update(JSON.stringify([VOICES, lines])).digest('hex')
  const mp3 = path.join(out, `${it.Position}.mp3`), stamp = path.join(out, `${it.Position}.hash`)
  let audio
  if (fs.existsSync(mp3) && fs.existsSync(stamp) && fs.readFileSync(stamp, 'utf8') === hash) audio = fs.readFileSync(mp3)
  else {
    const parts = []
    for (const line of lines) {
      const m = /^([a-z]{2})(-slow)?:\s*(.+)$|^pause:\s*([\d.]+)$/.exec(line)
      if (!m) throw new Error(`card ${it.Position}: can't read "${line}"`)
      if (m[4]) parts.push(silence(Number(m[4])))
      else parts.push(await speak(m[1], m[3], !!m[2]), GAP)
    }
    audio = Buffer.concat(parts)
    fs.writeFileSync(mp3, audio)
    fs.writeFileSync(stamp, hash)
  }
  all.push(audio, silence(1.5))
  const blocks = it.Content.content.filter(b => b.type !== 'audioClip')
  blocks.unshift({ type: 'audioClip', attrs: { src: `data:audio/mpeg;base64,${audio.toString('base64')}` } })
  it.Content.content = blocks
  console.log(`${it.Position}. ${(audio.length / 6000).toFixed(1)} s  ${it.Title.split(' / ').pop()}`)
}
fs.writeFileSync(itemsFile, JSON.stringify(items, null, 2))
fs.writeFileSync(path.join(out, 'all.mp3'), Buffer.concat(all))
const missing = items.filter(i => !scripts[String(i.Position)]).map(i => i.Position)
if (missing.length) console.warn(`No script for: ${missing.join(', ')}`)
console.log(`OK: ${all.length / 2} clips in items.json, whole collection in ${path.join(out, 'all.mp3')}. Next: content.mjs build --raw, push`)
process.exit(0)
