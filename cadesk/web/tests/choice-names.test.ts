import { readdirSync, readFileSync } from 'node:fs'
import { join } from 'node:path'
import { test } from 'node:test'
import assert from 'node:assert/strict'

/* A choice the server doesn't know is refused ("The request could not be read"), so each list of names here
   has to match the server's enum of the same name. */

const domain = join(process.cwd(), '..', 'src', 'CaDesk.Domain')
const api = join(process.cwd(), 'src', 'api')

// lists whose name differs from the server's
const RENAMED: Record<string, string> = { AppealStatus: 'TaxNotices/AppealStatus', TaxAppealStatus: 'TaxLitigation/AppealStatus' }

function serverEnums() {
  const found = new Map<string, string[]>()
  for (const entry of readdirSync(domain, { recursive: true, encoding: 'utf8' })) {
    const path = entry.replaceAll('\\', '/')
    if (!path.endsWith('.cs') || /(^|\/)(bin|obj)\//.test(path)) continue
    const text = readFileSync(join(domain, entry), 'utf8')
    for (const [, name, body] of text.matchAll(/public enum (\w+)[^{]*\{([^}]*)\}/g)) {
      const members = body.replace(/\/\/.*/g, '').replace(/\[[^\]]*\]/g, '').split(',').map(m => m.split('=')[0].trim()).filter(Boolean)
      found.set(name, members)
      found.set(`${path.split('/')[0]}/${name}`, members)
    }
  }
  return found
}

function webLists() {
  const found: [string, string[]][] = []
  for (const file of readdirSync(api).filter(f => f.endsWith('.ts') && !f.endsWith('.test.ts'))) {
    const text = readFileSync(join(api, file), 'utf8')
    for (const [, name, body] of text.matchAll(/export type (\w+) =((?:\s*\|?\s*'[^'\n]+')+)/g)) {
      found.push([name, [...body.matchAll(/'([^']+)'/g)].map(m => m[1])])
    }
  }
  return found
}

const server = serverEnums()
const shared = webLists().flatMap(([name, members]) => {
  const match = server.get(RENAMED[name] ?? name)
  return match ? [{ name, members, match }] : []
})

test('finds the choices shared with the server', () => assert.ok(shared.length > 40, `only ${shared.length} found`))

for (const { name, members, match } of shared) {
  test(`${name} has the server's names`, () => assert.deepEqual([...members].sort(), [...match].sort()))
}
