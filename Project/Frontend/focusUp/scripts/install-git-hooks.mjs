import { spawnSync } from 'node:child_process'
import { chmodSync, existsSync } from 'node:fs'
import { join, resolve } from 'node:path'
import { fileURLToPath } from 'node:url'

const frontend = fileURLToPath(new URL('..', import.meta.url))

// npm may prepend repository-controlled node_modules/.bin to PATH during
// prepare. Only call Git at fixed system installation locations. Unsupported
// or portable installations can configure the hook explicitly in their shell.
const SYSTEM_GIT = {
  linux: ['/usr/bin/git', '/bin/git'],
  darwin: ['/usr/bin/git'],
  win32: ['C:\\Program Files\\Git\\cmd\\git.exe', 'C:\\Program Files (x86)\\Git\\cmd\\git.exe'],
}

export function selectTrustedGit(platform = process.platform, exists = existsSync) {
  return (SYSTEM_GIT[platform] ?? []).find((path) => exists(path)) ?? null
}

export function install({
  platform = process.platform,
  env = process.env,
  spawn = spawnSync,
  exists = existsSync,
  chmod = chmodSync,
  log = console.log,
} = {}) {
  if (env.CI || env.HUSKY === '0') return

  const git = selectTrustedGit(platform, exists)
  if (!git) {
    log(
      'Git-Hooks übersprungen: kein Git am Systempfad. Manuell: git config --local core.hooksPath .githooks',
    )
    return
  }
  const runGit = (args, cwd) => spawn(git, args, { cwd, encoding: 'utf8', shell: false })
  const rootResult = runGit(['rev-parse', '--show-toplevel'], frontend)

  // Docker builds and source archives may not contain Git metadata.
  if (rootResult.error || rootResult.status !== 0) {
    log('Git-Hooks übersprungen: Git oder Repository nicht verfügbar.')
    return
  }

  const root = rootResult.stdout.trim()
  const hook = join(root, '.githooks', 'commit-msg')
  if (!exists(hook)) {
    throw new Error('Git-Hook fehlt: .githooks/commit-msg im Repository-Hauptverzeichnis.')
  }

  const current = runGit(['config', '--get', 'core.hooksPath'], root)
  if (current.status !== 0 && current.status !== 1) {
    throw new Error('Die bestehende Hook-Konfiguration konnte nicht gelesen werden.')
  }
  const currentPath = current.stdout.trim()
  if (currentPath && currentPath !== '.githooks') {
    throw new Error(`Bereits konfigurierte Git-Hooks: ${currentPath}. Bitte zuerst integrieren.`)
  }

  chmod(hook, 0o755)
  const result = runGit(['config', '--local', 'core.hooksPath', '.githooks'], root)
  if (result.status !== 0) {
    throw new Error('Git-Hooks konnten nicht eingerichtet werden.')
  }
  log('Commit-Regeln automatisch eingerichtet.')
}

if (process.argv[1] && resolve(process.argv[1]) === fileURLToPath(import.meta.url)) install()
