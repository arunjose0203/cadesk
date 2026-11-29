import test from 'node:test'
import assert from 'node:assert/strict'
import { readFileSync } from 'node:fs'
import { resolve } from 'node:path'

test('service worker uses build id cache name and network-first navigation', () => {
  const swPath = resolve(import.meta.dirname, '..', 'public', 'sw.js')
  const sw = readFileSync(swPath, 'utf8')

  assert.match(sw, /CACHE_NAME\s*=\s*'cadesk-pwa-__BUILD_ID__'/)
  assert.match(sw, /event\.request\.mode\s*===\s*'navigate'/)
  assert.match(sw, /cache:\s*'no-store'/)
})
