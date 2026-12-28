import { test, expect } from '@playwright/test'

test('Produktions-CSP blockiert eingeschleuste Inline-CSS und erlaubt gezielte CSSOM-Updates', async ({
  page,
}) => {
  test.skip(
    process.env.FOCUSUP_E2E_PRODUCTION !== '1',
    'Production bundle with Nginx headers required',
  )
  const baselineViolations: string[] = []
  await page.exposeBinding('recordInitialCspViolation', (_source, directive: string) => {
    baselineViolations.push(directive)
  })
  await page.addInitScript(() => {
    document.addEventListener('securitypolicyviolation', (event) => {
      void (
        window as unknown as { recordInitialCspViolation: (directive: string) => Promise<void> }
      ).recordInitialCspViolation(event.violatedDirective)
    })
  })
  const response = await page.goto('/')
  const policy = response?.headers()['content-security-policy'] ?? ''
  expect(policy).toContain("style-src 'self';")
  expect(policy).not.toContain("'unsafe-inline'")
  await expect(page.locator('h1').first()).toBeVisible()
  expect(baselineViolations, 'Initial landing page must render without CSP violations').toEqual([])
  // The test uses a disposable local page and does not execute external content.
  const result = await page.evaluate(async () => {
    const violations: string[] = []
    document.addEventListener('securitypolicyviolation', (event) => {
      violations.push(event.violatedDirective)
    })
    const element = document.createElement('div')
    element.id = 'focusup-csp-probe'
    document.body.append(element)
    element.setAttribute('style', 'color: rgb(255, 0, 0)')
    const injectedAttributeApplied = getComputedStyle(element).color === 'rgb(255, 0, 0)'
    const style = document.createElement('style')
    style.textContent = '#focusup-csp-probe { color: rgb(0, 255, 0) }'
    document.head.append(style)
    const injectedElementApplied = getComputedStyle(element).color === 'rgb(0, 255, 0)'
    element.style.color = 'rgb(0, 0, 255)'
    const cssomApplied = getComputedStyle(element).color === 'rgb(0, 0, 255)'
    // CSP violations arrive asynchronously.
    await new Promise<void>((resolve) => {
      if (violations.length >= 2) return resolve()
      const timeout = window.setTimeout(resolve, 1000)
      document.addEventListener('securitypolicyviolation', () => {
        if (violations.length >= 2) {
          window.clearTimeout(timeout)
          resolve()
        }
      })
    })
    element.remove()
    style.remove()
    return { violations, injectedAttributeApplied, injectedElementApplied, cssomApplied }
  })

  expect(result.injectedAttributeApplied).toBe(false)
  expect(result.injectedElementApplied).toBe(false)
  expect(result.cssomApplied).toBe(true)
  expect(result.violations).toEqual(expect.arrayContaining(['style-src-attr', 'style-src-elem']))
})
