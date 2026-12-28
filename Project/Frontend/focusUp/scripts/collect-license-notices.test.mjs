import assert from 'node:assert/strict'
import { mkdirSync, mkdtempSync, readFileSync, rmSync, symlinkSync, writeFileSync } from 'node:fs'
import { tmpdir } from 'node:os'
import { join } from 'node:path'
import test from 'node:test'
import { collectNotices } from './collect-license-notices.mjs'

test('includes actual package notice files, skips absent optional/dev packages, output is deterministic', () => {
  const root = mkdtempSync(join(tmpdir(), 'focusup-licenses-'))
  try {
    const pkg = join(root, 'node_modules', 'font-demo')
    mkdirSync(pkg, { recursive: true })
    writeFileSync(
      join(pkg, 'package.json'),
      JSON.stringify({ name: 'font-demo', version: '1.2.3', license: 'OFL-1.1' }),
    )
    writeFileSync(join(pkg, 'LICENSE.txt'), 'Copyright Example Authors\nOFL license text\n')
    // Lexical, locale-independent order, not natural-number or case-insensitive sort.
    for (const name of ['NOTICE.b', 'NOTICE.B', 'LICENSE.2', 'LICENSE.10']) {
      writeFileSync(join(pkg, name), 'Public synthetic notice')
    }
    writeFileSync(
      join(root, 'package-lock.json'),
      JSON.stringify({
        lockfileVersion: 3,
        packages: {
          '': { name: 'focusup' },
          'node_modules/font-demo': { version: '1.2.3' },
          'node_modules/absent-optional': { optional: true },
          'node_modules/dev-only': { dev: true },
        },
      }),
    )
    const output = join(root, 'dist', 'THIRD-PARTY-NOTICES.txt')
    assert.equal(collectNotices(root, output), 1)
    const first = readFileSync(output, 'utf8')
    assert.match(first, /font-demo@1\.2\.3/)
    assert.match(first, /Copyright Example Authors/)
    assert.deepEqual(
      [...first.matchAll(/^--- (.+) ---$/gm)].map((match) => match[1]),
      ['LICENSE.10', 'LICENSE.2', 'LICENSE.txt', 'NOTICE.B', 'NOTICE.b'],
    )
    assert.doesNotMatch(first, /absent-optional|dev-only/)
    collectNotices(root, output)
    assert.equal(readFileSync(output, 'utf8'), first)
  } finally {
    rmSync(root, { force: true, recursive: true })
  }
})

test('never copies a symlink, directory or out-of-package license reference into public notices', () => {
  const root = mkdtempSync(join(tmpdir(), 'focusup-licenses-'))
  try {
    const pkg = join(root, 'node_modules', 'demo')
    mkdirSync(join(pkg, 'NOTICE-directory'), { recursive: true })
    const outside = join(root, 'outside')
    mkdirSync(outside)
    writeFileSync(join(outside, 'LICENSE'), 'SYNTHETIC PRIVATE SENTINEL')
    symlinkSync(join(outside, 'LICENSE'), join(pkg, 'LICENSE.txt'))
    symlinkSync(outside, join(pkg, 'elsewhere'), 'dir')
    writeFileSync(join(pkg, 'NOTICE.txt'), 'Public attribution')
    writeFileSync(
      join(pkg, 'package.json'),
      JSON.stringify({
        name: 'demo',
        version: '1.0.0',
        license: 'SEE LICENSE IN elsewhere/LICENSE',
      }),
    )
    writeFileSync(
      join(root, 'package-lock.json'),
      JSON.stringify({
        lockfileVersion: 3,
        packages: { 'node_modules/demo': {} },
      }),
    )
    const output = join(root, 'dist', 'THIRD-PARTY-NOTICES.txt')
    assert.equal(collectNotices(root, output), 1)
    const text = readFileSync(output, 'utf8')
    assert.match(text, /Public attribution/)
    assert.doesNotMatch(
      text,
      /SYNTHETIC PRIVATE SENTINEL|--- LICENSE.txt ---|--- NOTICE-directory ---/,
    )

    // A symlinked manifest is not trusted, even when it points to valid JSON.
    rmSync(join(pkg, 'package.json'))
    writeFileSync(
      join(outside, 'package.json'),
      JSON.stringify({ name: 'foreign', version: '1.0.0' }),
    )
    symlinkSync(join(outside, 'package.json'), join(pkg, 'package.json'))
    assert.throws(() => collectNotices(root, output), /manifest is missing or unsafe/)
  } finally {
    rmSync(root, { force: true, recursive: true })
  }
})
