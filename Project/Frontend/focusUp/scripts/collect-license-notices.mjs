/**
 * Collect the license/notice texts shipped by installed production-declared
 * npm dependencies. This conservative inventory may include build tooling;
 * it is not proof that every package is present in a browser bundle, and it
 * does not replace a review of application assets and license obligations.
 */
import { existsSync, lstatSync, mkdirSync, readFileSync, readdirSync, realpathSync, writeFileSync } from 'node:fs'
import { basename, dirname, isAbsolute, join, relative, resolve, sep } from 'node:path'
import { fileURLToPath } from 'node:url'

const isNotice = /^(licen[cs]e|copying|copyright|notice|third[-_ ]?party)(?:$|[.\-_ ])/i
const inside = (child, parent) => {
  const rel = relative(parent, child)
  return rel !== '..' && !rel.startsWith(`..${sep}`) && !isAbsolute(rel)
}

export function collectNotices(root, output) {
  const rootPath = realpathSync(root)
  const modulesRoot = realpathSync(join(rootPath, 'node_modules'))
  const lock = JSON.parse(readFileSync(join(rootPath, 'package-lock.json'), 'utf8'))
  if (lock.lockfileVersion < 2 || !lock.packages) throw new Error('A modern npm lockfile is required')
  const sections = new Map()
  for (const [location, entry] of Object.entries(lock.packages).sort(([a], [b]) => a.localeCompare(b, 'en'))) {
    if (!location || entry.dev === true || !location.startsWith('node_modules/')) continue
    const folder = resolve(rootPath, location)
    if (!inside(folder, modulesRoot)) throw new Error('Unsafe package lock path')
    if (!existsSync(folder)) {
      if (entry.optional) continue // npm legitimately omits nonmatching platform packages.
      throw new Error(`Runtime dependency is not installed: ${location}`)
    }
    const packagePath = realpathSync(folder)
    if (!inside(packagePath, modulesRoot)) throw new Error('Unsafe package directory symlink')
    const manifest = JSON.parse(readFileSync(join(packagePath, 'package.json'), 'utf8'))
    const name = manifest.name
    const version = manifest.version
    if (typeof name !== 'string' || typeof version !== 'string') throw new Error('Invalid package metadata')
    const key = `${name}@${version}`
    if (sections.has(key)) continue

    const license = manifest.license ?? entry.license ?? 'UNKNOWN (manual review)'
    const files = new Set(readdirSync(packagePath).filter((file) => isNotice.test(file)))
    if (typeof license === 'string' && license.startsWith('SEE LICENSE IN ')) {
      files.add(license.slice('SEE LICENSE IN '.length))
    }
    const notices = []
    for (const file of [...files].sort()) {
      const path = resolve(packagePath, file)
      if (!inside(path, packagePath) || !existsSync(path) || !lstatSync(path).isFile()) continue
      if (!inside(realpathSync(path), packagePath)) continue
      notices.push(`--- ${basename(file)} ---\n${readFileSync(path, 'utf8')}\n`)
    }
    const label = typeof license === 'string' ? license : JSON.stringify(license)
    sections.set(key, [
      `===============================================================================\n${key}\nDeclared license: ${label}\n`,
      ...notices,
      ...(notices.length ? [] : ['No separate notice file detected; inspect upstream distribution manually.\n']),
    ].join('\n'))
  }
  if (!sections.size) throw new Error('No installed runtime dependency notices found')
  const lines = [
    'FocusUp: third-party license and attribution notices',
    'Generated from installed npm packages declared in the production dependency tree.',
    'Copyright and license text below are supplied by their original authors.',
    'Review nonstandard, missing and reciprocal license obligations before distribution.',
    '',
    ...sections.values(),
  ]
  mkdirSync(dirname(output), { recursive: true })
  writeFileSync(output, lines.join('\n'), 'utf8')
  return sections.size
}

if (process.argv[1] && resolve(process.argv[1]) === fileURLToPath(import.meta.url)) {
  const root = fileURLToPath(new URL('..', import.meta.url))
  const output = join(root, 'dist', 'THIRD-PARTY-NOTICES.txt')
  const count = collectNotices(root, output)
  console.log(`Collected notices/metadata for ${count} installed production dependencies.`)
}
