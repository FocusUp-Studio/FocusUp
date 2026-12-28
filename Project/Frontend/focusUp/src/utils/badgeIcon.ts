export interface BadgeIconGeometry {
  viewBox: string
  paths: string[]
}

const SVG_NAMESPACE = 'http://www.w3.org/2000/svg'
const PATH_DATA = /^[MmZzLlHhVvCcSsQqTtAa0-9.,eE+\-\s]+$/

// Backend badge icons currently contain one SVG path using currentColor.
// Parse geometry only: never insert XML markup, event handlers, URLs, styles,
// foreignObject, animations or external resources into the DOM.
export function parseBadgeIcon(markup: string): BadgeIconGeometry | null {
  if (!markup || markup.length > 64_000 || /<!DOCTYPE|<!ENTITY/i.test(markup)) return null
  // Reject executable markup before even creating a detached XML document.
  // Some browsers report CSP violations for event attributes during parsing.
  if (
    /<\s*(?:[\w.-]+:)?(?:script|foreignObject|image|use|animate|set|style)\b/i.test(markup) ||
    /(?:^|[\s:])on[\w.-]+\s*=/i.test(markup) ||
    /<\?(?!xml\s+version)/i.test(markup)
  )
    return null
  const root = new DOMParser().parseFromString(markup, 'image/svg+xml').documentElement
  if (root.localName !== 'svg' || root.namespaceURI !== SVG_NAMESPACE) return null

  const viewBox = (root.getAttribute('viewBox') ?? '0 0 512 512').trim()
  const bounds = viewBox.split(/[\s,]+/).map(Number)
  if (
    bounds.length !== 4 ||
    bounds.some((n) => !Number.isFinite(n) || Math.abs(n) > 100_000) ||
    (bounds[2] ?? 0) <= 0 ||
    (bounds[3] ?? 0) <= 0
  )
    return null

  const paths: string[] = []
  if (root.children.length > 32) return null
  for (const node of root.children) {
    if (node.localName !== 'path' || node.namespaceURI !== SVG_NAMESPACE || node.children.length)
      return null
    const d = node.getAttribute('d')
    if (!d || !PATH_DATA.test(d)) return null
    paths.push(d)
  }
  return { viewBox: bounds.join(' '), paths }
}
