/**
 * Collect the license/notice texts shipped by installed production-declared
 * npm dependencies. This conservative inventory may include build tooling;
 * it is not proof that every package is present in a browser bundle, and it
 * does not replace a review of application assets and license obligations.
 */
import {
  closeSync,
  constants,
  fstatSync,
  mkdirSync,
  openSync,
  readFileSync,
  readdirSync,
  realpathSync,
  writeFileSync,
} from 'node:fs'
import { basename, dirname, isAbsolute, join, relative, resolve, sep } from 'node:path'
import { fileURLToPath } from 'node:url'

const isNotice = /^(licen[cs]e|copying|copyright|notice|third[-_ ]?party)(?:$|[.\-_ ])/i
const inside = (child, parent) => {
  const rel = relative(parent, child)
  return rel !== '..' && !rel.startsWith(`..${sep}`) && !isAbsolute(rel)
}

// Do not check a pathname and then open it: a replacement between those
// operations can redirect the read to an unrelated file. Open once without
// following symlinks, validate the opened descriptor, then read that descriptor.
// O_NONBLOCK also prevents a disguised FIFO from blocking the CI process.
function readRegularFileWithin(path, parent) {
  if (!inside(path, parent)) return null
  // The release builder uses Linux. Fail closed on platforms without O_NOFOLLOW.
  if (typeof constants.O_NOFOLLOW !== 'number')
    throw new Error('Secure notice collection requires O_NOFOLLOW')
  let fd
  try {
    const canonicalParent = realpathSync(dirname(path))
    if (!inside(canonicalParent, parent)) return null
    fd = openSync(
      join(canonicalParent, basename(path)),
      constants.O_RDONLY | constants.O_NOFOLLOW | constants.O_NONBLOCK,
    )
    if (!fstatSync(fd).isFile()) return null
    // On Linux, check where the actual open descriptor points. This also
    // catches substitution of a parent directory after canonicalization.
    if (process.platform === 'linux' && !inside(realpathSync(`/proc/self/fd/${fd}`), parent))
      return null
    return readFileSync(fd, 'utf8')
  } catch (error) {
    if (['ENOENT', 'ELOOP', 'ENOTDIR'].includes(error?.code)) return null
    throw error
  } finally {
    if (fd !== undefined) closeSync(fd)
  }
}

function resolvePackagePath(rootPath, modulesRoot, location, entry) {
  const folder = resolve(rootPath, location)
  if (!inside(folder, modulesRoot)) throw new Error('Unsafe package lock path')
  let packagePath
  try {
    packagePath = realpathSync(folder)
  } catch (error) {
    if (error?.code === 'ENOENT' && entry.optional) return null
    throw error
  }
  if (!inside(packagePath, modulesRoot)) throw new Error('Unsafe package directory symlink')
  return packagePath
}

function readPackageManifest(packagePath) {
  const manifest = JSON.parse(readRegularFileWithin(join(packagePath, 'package.json'), packagePath))
  if (!manifest) throw new Error('Package manifest is missing or unsafe')
  if (typeof manifest.name !== 'string' || typeof manifest.version !== 'string')
    throw new Error('Invalid package metadata')
  return manifest
}

function collectPackageNotices(packagePath, license) {
  const files = new Set(readdirSync(packagePath).filter((file) => isNotice.test(file)))
  if (typeof license === 'string' && license.startsWith('SEE LICENSE IN ')) {
    files.add(license.slice('SEE LICENSE IN '.length))
  }
  const notices = []
  // Explicit code-unit order is deterministic across locale/ICU versions and
  // preserves the previous default string ordering.
  for (const file of [...files].sort((left, right) => (left < right ? -1 : Number(left > right)))) {
    const path = resolve(packagePath, file)
    const content = readRegularFileWithin(path, packagePath)
    if (content !== null) notices.push(`--- ${basename(file)} ---\n${content}\n`)
  }
  return notices
}

function buildSection(key, license, notices) {
  const label = typeof license === 'string' ? license : JSON.stringify(license)
  return [
    `===============================================================================\n${key}\nDeclared license: ${label}\n`,
    ...(notices.length
      ? notices
      : ['No separate notice file detected; inspect upstream distribution manually.\n']),
  ].join('\n')
}

export function collectNotices(root, output) {
  const rootPath = realpathSync(root)
  const modulesRoot = realpathSync(join(rootPath, 'node_modules'))
  const lock = JSON.parse(readRegularFileWithin(join(rootPath, 'package-lock.json'), rootPath))
  if (!lock || lock.lockfileVersion < 2 || !lock.packages)
    throw new Error('A modern npm lockfile is required')
  const sections = new Map()
  for (const [location, entry] of Object.entries(lock.packages).sort(([a], [b]) =>
    a.localeCompare(b, 'en'),
  )) {
    if (!location || entry.dev === true || !location.startsWith('node_modules/')) continue
    const packagePath = resolvePackagePath(rootPath, modulesRoot, location, entry)
    if (packagePath === null) continue
    const manifest = readPackageManifest(packagePath)
    const key = `${manifest.name}@${manifest.version}`
    if (sections.has(key)) continue

    const license = manifest.license ?? entry.license ?? 'UNKNOWN (manual review)'
    const notices = collectPackageNotices(packagePath, license)
    sections.set(key, buildSection(key, license, notices))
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
