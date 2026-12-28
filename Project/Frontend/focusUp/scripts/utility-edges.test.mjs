import assert from 'node:assert/strict'
import { mkdirSync, mkdtempSync, readFileSync, rmSync, symlinkSync, writeFileSync } from 'node:fs'
import { tmpdir } from 'node:os'
import { join } from 'node:path'
import test from 'node:test'
import { collectNotices } from './collect-license-notices.mjs'
import { install } from './install-git-hooks.mjs'

test('hook installation fails closed when repository hook configuration cannot be completed', () => {
  const scenarios = [
    {
      response: (args) =>
        args[0] === 'rev-parse' ? { status: 1, stdout: '' } : assert.fail('unexpected Git call'),
      exists: () => true,
      error: null,
    },
    {
      response: () => ({ status: 0, stdout: '/repo' }),
      exists: (path) => path === '/usr/bin/git',
      error: /Git-Hook fehlt/,
    },
    {
      response: (args) =>
        args[0] === 'rev-parse' ? { status: 0, stdout: '/repo' } : { status: 2, stdout: '' },
      exists: () => true,
      error: /Hook-Konfiguration konnte nicht gelesen werden/,
    },
    {
      response: (args) => {
        if (args[0] === 'rev-parse') return { status: 0, stdout: '/repo' }
        if (args.includes('--get')) return { status: 1, stdout: '' }
        return { status: 1, stdout: '' }
      },
      exists: () => true,
      error: /Git-Hooks konnten nicht eingerichtet werden/,
    },
  ]
  for (const scenario of scenarios) {
    const invoke = () =>
      install({
        platform: 'linux',
        env: {},
        exists: scenario.exists,
        spawn: (path, args) => {
          assert.equal(path, '/usr/bin/git')
          return scenario.response(args)
        },
        chmod: () => {},
        log: () => {},
      })
    if (scenario.error) assert.throws(invoke, scenario.error)
    else assert.doesNotThrow(invoke)
  }
})

test('missing required dependencies and unsafe package directory links cannot publish notices', () => {
  const root = mkdtempSync(join(tmpdir(), 'focusup-license-edges-'))
  try {
    const modules = join(root, 'node_modules')
    mkdirSync(modules)
    const output = join(root, 'dist', 'THIRD-PARTY-NOTICES.txt')
    const lock = join(root, 'package-lock.json')
    const writeLock = (packages) =>
      writeFileSync(lock, JSON.stringify({ lockfileVersion: 3, packages }))
    writeLock({ 'node_modules/required': { version: '1.0.0' } })
    assert.throws(() => collectNotices(root, output), /ENOENT/)

    const outside = join(root, 'outside')
    mkdirSync(outside)
    writeFileSync(
      join(outside, 'package.json'),
      JSON.stringify({ name: 'outside', version: '1.0.0' }),
    )
    symlinkSync(outside, join(modules, 'required'), 'dir')
    assert.throws(() => collectNotices(root, output), /Unsafe package directory symlink/)

    writeLock({ 'node_modules/../outside': {} })
    assert.throws(() => collectNotices(root, output), /Unsafe package lock path/)
    writeLock({ 'node_modules/absent-optional': { optional: true } })
    assert.throws(
      () => collectNotices(root, output),
      /No installed runtime dependency notices found/,
    )
  } finally {
    rmSync(root, { force: true, recursive: true })
  }
})

test('metadata without a license file is visibly flagged for review rather than omitted', () => {
  const root = mkdtempSync(join(tmpdir(), 'focusup-license-metadata-'))
  try {
    const modules = join(root, 'node_modules')
    const pkg = join(modules, 'only')
    mkdirSync(pkg, { recursive: true })
    const lock = join(root, 'package-lock.json')
    const output = join(root, 'dist', 'THIRD-PARTY-NOTICES.txt')
    writeFileSync(lock, JSON.stringify({ lockfileVersion: 1 }))
    assert.throws(() => collectNotices(root, output), /modern npm lockfile/)
    writeFileSync(
      lock,
      JSON.stringify({ lockfileVersion: 3, packages: { 'node_modules/only': {} } }),
    )
    writeFileSync(join(pkg, 'package.json'), JSON.stringify({ name: 'only' }))
    assert.throws(() => collectNotices(root, output), /Invalid package metadata/)
    writeFileSync(join(pkg, 'package.json'), JSON.stringify({ name: 'only', version: '1.0.0' }))
    assert.equal(collectNotices(root, output), 1)
    const notice = readFileSync(output, 'utf8')
    assert.match(notice, /UNKNOWN \(manual review\)/)
    assert.match(notice, /inspect upstream distribution manually/)
  } finally {
    rmSync(root, { force: true, recursive: true })
  }
})
