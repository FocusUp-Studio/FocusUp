import { test as base, expect, type APIRequestContext, type Page } from '@playwright/test'
import { randomUUID, createHash } from 'node:crypto'
import { readFile } from 'node:fs/promises'
import { join } from 'node:path'

export interface Account {
  username: string
  email: string
  password: string
}

export async function register(request: APIRequestContext): Promise<Account> {
  const username = 'e2e_' + randomUUID().replaceAll('-', '').slice(0, 14)
  const account = {
    username,
    email: username + '@example.test',
    password: 'E2e-' + randomUUID() + '!aA1',
  }
  const result = await request.post('/api/Auth/register', { data: account })
  expect(result.status(), await result.text()).toBe(201)
  return account
}

// The test harness observes only its own disposable API's successful auth
// responses. Bearer tokens remain in process memory, never in web storage.
const tokens = new WeakMap<Page, string>()

export async function accessToken(page: Page) {
  await expect.poll(() => tokens.has(page)).toBe(true)
  return tokens.get(page)!
}

export const test = base.extend<{ account: Account }>({
  account: async ({ request }, use) => {
    await use(await register(request))
  },
  page: async ({ page, baseURL }, use) => {
    const violations: string[] = []
    if (process.env.FOCUSUP_E2E_PRODUCTION === '1') {
      // Capture browser-enforced CSP violations across reloads and tabs.
      await page.context().exposeBinding('recordCspViolation', (_source, directive: string) => {
        violations.push(directive)
      })
      await page.context().addInitScript(() => {
        document.addEventListener('securitypolicyviolation', (event) => {
          const report = (
            globalThis as unknown as { recordCspViolation: (directive: string) => Promise<void> }
          ).recordCspViolation
          void report(event.violatedDirective)
        })
      })
    }
    page.on('response', async (response) => {
      const url = new URL(response.url())
      if (
        url.origin !== new URL(baseURL!).origin ||
        response.request().method() !== 'POST' ||
        !response.ok()
      )
        return
      if (url.pathname === '/api/Auth/logout') {
        tokens.delete(page)
      } else if (url.pathname === '/api/Auth/login' || url.pathname === '/api/Auth/refresh') {
        const body = await response.json().catch(() => null)
        const token = body?.token ?? body?.newAccessToken
        if (typeof token === 'string') tokens.set(page, token)
      }
    })
    await use(page)
    tokens.delete(page)
    expect(violations, 'Unexpected production CSP violations').toEqual([])
  },
})
export { expect } from '@playwright/test'

export async function login(page: Page, account: Account) {
  if (!page.url().endsWith('/login')) await page.goto('/login')
  await page.locator('#email').fill(account.email)
  await page.locator('#password').fill(account.password)
  await page.getByRole('button', { name: 'Anmelden', exact: true }).click()
  await expect(page).toHaveURL(/\/dashboard$/)
  await accessToken(page)
  await expect.poll(() => page.evaluate(() => localStorage.getItem('focusup-session'))).toBe('1')
  expect(await page.evaluate(() => localStorage.getItem('token'))).toBeNull()
  await expect(page.getByText('Gesamt XP', { exact: true })).toBeVisible()
}

export async function api(page: Page, path: string) {
  const token = await accessToken(page)
  const result = await page.request.get('/api' + path, {
    headers: { Authorization: `Bearer ${token}` },
  })
  expect(result.ok(), await result.text()).toBeTruthy()
  return result.json()
}

export function card(page: Page, title: string) {
  return page
    .locator('div.group.base-element')
    .filter({ has: page.locator('.title', { hasText: title }) })
}

// Click the visible custom control; the actual input intentionally has zero size.
export async function selectTask(page: Page, title: string) {
  const label = card(page, title)
    .locator('label')
    .filter({ has: page.locator('.checkmark:visible') })
  await label.locator('.checkmark').click()
  await expect(label.locator('input')).toBeChecked()
}

export async function createTask(
  page: Page,
  title: string,
  category?: string,
  dueDate?: string,
  duration = 30,
) {
  if (!page.url().endsWith('/tasks')) await page.goto('/tasks')
  await page.locator('button:has(.fa-plus):visible').click()
  const form = page.locator('form:visible')
  await form.locator('input[type="text"]').fill(title)
  await form.locator('input[type="number"]').fill(String(duration))
  await form.getByRole('button', { name: 'Easy', exact: true }).click()
  if (category) await form.locator('select').selectOption({ label: category })
  if (dueDate) await form.locator('input[type="date"]').fill(dueDate)
  const response = page.waitForResponse(
    (r) => r.url().endsWith('/api/tasks') && r.request().method() === 'POST',
  )
  await form.getByRole('button', { name: 'Task erstellen', exact: true }).click()
  expect((await response).status()).toBe(201)
  await expect(card(page, title)).toBeVisible()
}

interface CompletionResult {
  xp: number
  badges: Array<{ name: string }>
  isStreakIncreased: boolean
}

export async function finishRewards(
  page: Page,
  results: CompletionResult[],
  expectedLevel?: number,
) {
  const next = page.getByRole('button', { name: 'Weiter', exact: true })
  if (results.some((result) => result.isStreakIncreased)) {
    await expect(page.getByText('Streak verlängert!', { exact: true })).toBeVisible()
    await next.click()
  }
  for (const _result of results) await next.click()
  await expect(page.getByText('Level Belohnung', { exact: true })).toBeVisible()
  if (expectedLevel)
    await expect(page.getByText(`Level ${expectedLevel}`, { exact: true })).toBeVisible()
  await next.click()
  for (const badge of results.flatMap((result) => result.badges)) {
    await expect(page.getByText('Badge freigeschaltet!', { exact: true })).toBeVisible()
    await expect(page.getByText(badge.name, { exact: true })).toBeVisible()
    await page.getByRole('button', { name: 'Fertig', exact: true }).click()
  }
  await expect(page.getByRole('button', { name: /^(Weiter|Fertig)$/ })).toHaveCount(0)
}

export async function completeSelected(page: Page, count: number, expectedLevel?: number) {
  const responses: Array<Promise<unknown>> = []
  const results: CompletionResult[] = []
  const listener = (response: import('@playwright/test').Response) => {
    if (
      /\/api\/tasks\/\d+\/complete$/.test(response.url()) &&
      response.request().method() === 'POST'
    )
      responses.push(
        response.json().then((data) => {
          expect(response.status()).toBe(200)
          results.push(data)
        }),
      )
  }
  page.on('response', listener)
  try {
    await page.getByRole('button', { name: 'Tasks abschliessen', exact: true }).click()
    await expect(page.getByRole('button', { name: 'Weiter', exact: true })).toBeVisible()
    await expect.poll(() => responses.length).toBe(count)
    await Promise.all(responses)
    await finishRewards(page, results, expectedLevel)
    expect(responses).toHaveLength(count)
    return results
  } finally {
    page.off('response', listener)
  }
}

export async function resetLink(account: Account) {
  const name = createHash('sha256').update(account.email).digest('hex').toUpperCase() + '.json'
  const path = join(process.env.FOCUSUP_E2E_DIR!, 'mail', name)
  let body = ''
  await expect
    .poll(async () => {
      try {
        body = JSON.parse(await readFile(path, 'utf8')).text
        return /[?#]token=[A-Fa-f0-9]{64}/.test(body)
      } catch {
        return false
      }
    })
    .toBe(true)
  const link = body.match(/([?#])token=([A-Fa-f0-9]{64})/)
  expect(link).not.toBeNull()
  // Newly generated links must keep the token in the fragment.
  expect(link![1]).toBe('#')
  // Legacy query links are covered in the isolated frontend unit tests.
  return '/reset-password' + link![1] + 'token=' + link![2]
}
