import AxeBuilder from '@axe-core/playwright'
import type { Page, TestInfo } from '@playwright/test'
import { test, expect, login, createTask, card } from './support/fixtures'

// axe's implemented A/AA rules, not a claim of full manual WCAG 2.2 conformance.
const wcagTags = ['wcag2a', 'wcag2aa', 'wcag21a', 'wcag21aa', 'wcag22aa']

async function audit(page: Page, testInfo: TestInfo) {
  await page.evaluate(() => document.fonts.ready)
  const results = await new AxeBuilder({ page }).withTags(wcagTags).analyze()
  // Attach only synthetic-test rule/selector details, not complete document HTML.
  const findings = results.violations.map(({ id, impact, nodes }) => ({
    id,
    impact,
    targets: nodes.map(({ target, failureSummary }) => ({ target, failureSummary })),
  }))
  await testInfo.attach('axe-findings', {
    body: JSON.stringify(findings, null, 2),
    contentType: 'application/json',
  })
  await testInfo.attach('axe-manual-review', {
    body: JSON.stringify(
      results.incomplete.map(({ id, nodes }) => ({
        id,
        targets: nodes.map(({ target }) => target),
      })),
      null,
      2,
    ),
    contentType: 'application/json',
  })
  expect(results.passes.length, 'axe must actually run at least one rule').toBeGreaterThan(0)
  expect(findings, JSON.stringify(findings, null, 2)).toEqual([])
}

for (const [route, ready] of [
  ['/login', 'Anmelden'],
  ['/register', 'Registrieren'],
  ['/forgot-password', 'Reset-Link senden'],
] as const) {
  test(`WCAG-A/AA automatisierte Prüfungen: ${route}`, async ({ page }, testInfo) => {
    await page.goto(route)
    await expect(page.getByRole('button', { name: ready, exact: true })).toBeVisible()
    await audit(page, testInfo)
  })
}

test('WCAG-A/AA automatisierte Prüfungen: Login mobil', async ({ page }, testInfo) => {
  await page.setViewportSize({ width: 390, height: 844 })
  await page.goto('/login')
  await expect(page.getByRole('button', { name: 'Anmelden', exact: true })).toBeVisible()
  await audit(page, testInfo)
})

const privateRoutes = [
  ['/dashboard', 'Gesamt XP'],
  ['/tasks', 'Accessible synthetic task'],
  ['/stats', 'Produktivität'],
  ['/profile', 'Logout'],
] as const

for (const [route, ready] of privateRoutes) {
  test(`WCAG-A/AA automatisierte Prüfungen: ${route}`, async ({ page, account }, testInfo) => {
    await login(page, account)
    if (route === '/tasks') await createTask(page, ready)
    if (!page.url().endsWith(route)) await page.goto(route)
    await expect(page).toHaveURL(new RegExp(route + '$'))
    await expect(page.getByRole('link', { name: 'Profil', exact: true })).toBeVisible()
    if (route === '/tasks') await expect(card(page, ready)).toBeVisible()
    else await expect(page.getByText(ready, { exact: false }).first()).toBeVisible()
    await audit(page, testInfo)
  })
}

test('Passwort-Schalter ist beschriftet, per Tastatur bedienbar und behält den Fokus', async ({
  page,
}) => {
  await page.goto('/login')
  const show = page.getByRole('button', { name: 'Passwort anzeigen', exact: true })
  const password = page.locator('input[autocomplete="current-password"]')
  await password.fill('Synthetic-Test-Password!')
  await password.focus()
  await page.keyboard.press('Tab')
  await expect(show).toBeFocused()
  await page.keyboard.press('Space')
  const hide = page.getByRole('button', { name: 'Passwort verbergen', exact: true })
  await expect(hide).toBeFocused()
  await expect(hide).toHaveAttribute('aria-pressed', 'true')
  await expect(password).toHaveAttribute('type', 'text')
  await page.keyboard.press('Enter')
  await expect(show).toBeFocused()
  await expect(password).toHaveAttribute('type', 'password')
})
