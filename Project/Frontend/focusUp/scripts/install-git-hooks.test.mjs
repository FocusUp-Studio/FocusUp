import { test } from 'node:test'
import assert from 'node:assert/strict'
import { install, selectTrustedGit } from './install-git-hooks.mjs'

test('selects only fixed system Git paths independent of npm PATH', () => {
  assert.equal(
    selectTrustedGit('linux', (path) => path === '/usr/bin/git'),
    '/usr/bin/git',
  )
  assert.equal(
    selectTrustedGit('darwin', (path) => path === '/usr/bin/git'),
    '/usr/bin/git',
  )
  assert.equal(
    selectTrustedGit('win32', (path) => path === 'C:\\Program Files\\Git\\cmd\\git.exe'),
    'C:\\Program Files\\Git\\cmd\\git.exe',
  )
  assert.equal(
    selectTrustedGit('linux', (path) => path === '/repo/node_modules/.bin/git'),
    null,
  )
  assert.equal(
    selectTrustedGit('unsupported', () => true),
    null,
  )
})

test('fails safe without system Git, even when PATH points to a project executable', () => {
  let calls = 0
  install({
    platform: 'linux',
    env: { PATH: '/repo/node_modules/.bin' },
    exists: (path) => path === '/repo/node_modules/.bin/git',
    spawn: () => {
      calls++
    },
    log: () => {},
  })
  assert.equal(calls, 0)
})

test('does not overwrite existing custom hooks and never executes PATH git', () => {
  const calls = []
  assert.throws(
    () =>
      install({
        platform: 'linux',
        env: { PATH: '/repo/node_modules/.bin' },
        exists: () => true,
        spawn: (executable, args, options) => {
          calls.push({ executable, args, options })
          return args[0] === 'rev-parse'
            ? { status: 0, stdout: '/repo' }
            : { status: 0, stdout: '/existing/hooks' }
        },
        chmod: () => assert.fail('existing hooks must remain unchanged'),
        log: () => {},
      }),
    /Bereits konfigurierte Git-Hooks/,
  )
  assert.equal(calls.length, 2)
  assert.ok(
    calls.every(
      ({ executable, options }) => executable === '/usr/bin/git' && options.shell === false,
    ),
  )
})

test('skips CI and configures only the local hook when safe', () => {
  install({ env: { CI: 'true' }, spawn: () => assert.fail('CI must not invoke Git') })
  const calls = []
  const chmodCalls = []
  install({
    platform: 'linux',
    env: {},
    exists: () => true,
    spawn: (path, args) => {
      assert.equal(path, '/usr/bin/git')
      calls.push(args)
      if (args[0] === 'rev-parse') return { status: 0, stdout: '/repo' }
      if (args.includes('--get')) return { status: 1, stdout: '' }
      return { status: 0, stdout: '' }
    },
    chmod: (...args) => chmodCalls.push(args),
    log: () => {},
  })
  assert.deepEqual(calls.at(-1), ['config', '--local', 'core.hooksPath', '.githooks'])
  assert.equal(chmodCalls.length, 1)
})
