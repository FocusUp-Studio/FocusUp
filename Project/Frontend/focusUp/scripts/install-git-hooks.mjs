import { spawnSync } from 'node:child_process'
import { chmodSync, existsSync } from 'node:fs'
import { join } from 'node:path'
import { fileURLToPath } from 'node:url'

const frontend = fileURLToPath(new URL('..', import.meta.url))

function install() {
  if (process.env.CI || process.env.HUSKY === '0') return

  const rootResult = spawnSync('git', ['rev-parse', '--show-toplevel'], {
    cwd: frontend,
    encoding: 'utf8',
  })

  // Docker builds and source archives may not contain Git metadata.
  if (rootResult.error || rootResult.status !== 0) {
    console.log('Git-Hooks übersprungen: Git oder Repository nicht verfügbar.')
    return
  }

  const root = rootResult.stdout.trim()
  const hook = join(root, '.githooks', 'commit-msg')
  if (!existsSync(hook)) {
    throw new Error('Git-Hook fehlt: .githooks/commit-msg im Repository-Hauptverzeichnis.')
  }

  const current = spawnSync('git', ['config', '--get', 'core.hooksPath'], {
    cwd: root,
    encoding: 'utf8',
  })
  if (current.status !== 0 && current.status !== 1) {
    throw new Error('Die bestehende Hook-Konfiguration konnte nicht gelesen werden.')
  }
  const currentPath = current.stdout.trim()
  if (currentPath && currentPath !== '.githooks') {
    throw new Error(`Bereits konfigurierte Git-Hooks: ${currentPath}. Bitte zuerst integrieren.`)
  }

  chmodSync(hook, 0o755)
  const result = spawnSync('git', ['config', '--local', 'core.hooksPath', '.githooks'], {
    cwd: root,
    encoding: 'utf8',
  })
  if (result.error || result.status !== 0) {
    throw new Error('Git-Hooks konnten nicht eingerichtet werden.')
  }
  console.log('Commit-Regeln automatisch eingerichtet.')
}

install()
