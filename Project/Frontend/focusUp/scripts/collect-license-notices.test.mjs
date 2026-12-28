import assert from 'node:assert/strict'
import { mkdirSync, mkdtempSync, readFileSync, rmSync, writeFileSync } from 'node:fs'
import { tmpdir } from 'node:os'
import { join } from 'node:path'
import test from 'node:test'
import { collectNotices } from './collect-license-notices.mjs'

test('includes actual package notice files, skips absent optional/dev packages, output is deterministic', () => {
  const root = mkdtempSync(join(tmpdir(), 'focusup-licenses-'))
  try {
    const pkg = join(root, 'node_modules', 'font-demo')
    mkdirSync(pkg, { recursive: true })
    writeFileSync(join(pkg, 'package.json'), JSON.stringify({ name: 'font-demo', version: '1.2.3', license: 'OFL-1.1' }))
    writeFileSync(join(pkg, 'LICENSE.txt'), 'Copyright Example Authors\nOFL license text\n')
    writeFileSync(join(root, 'package-lock.json'), JSON.stringify({
      lockfileVersion: 3,
      packages: {
        '': { name: 'focusup' },
        'node_modules/font-demo': { version: '1.2.3' },
        'node_modules/absent-optional': { optional: true },
        'node_modules/dev-only': { dev: true },
      },
    }))
    const output = join(root, 'dist', 'THIRD-PARTY-NOTICES.txt')
    assert.equal(collectNotices(root, output), 1)
    const first = readFileSync(output, 'utf8')
    assert.match(first, /font-demo@1\.2\.3/)
    assert.match(first, /Copyright Example Authors/)
    assert.doesNotMatch(first, /absent-optional|dev-only/)
    collectNotices(root, output)
    assert.equal(readFileSync(output, 'utf8'), first)
  } finally {
    rmSync(root, { force: true, recursive: true })
  }
})
