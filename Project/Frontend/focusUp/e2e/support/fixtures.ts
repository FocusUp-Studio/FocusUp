import { test as base, expect, type APIRequestContext, type Page } from '@playwright/test'
import { randomUUID, createHash } from 'node:crypto'
import { readFile } from 'node:fs/promises'
import { join } from 'node:path'

export interface Account { username: string; email: string; password: string }

export async function register(request: APIRequestContext): Promise<Account> {
  const username = 'e2e_' + randomUUID().replaceAll('-', '').slice(0, 14)
  const account = { username, email: username + '@example.test', password: 'E2e-Password123!' }
  const result = await request.post('/api/Auth/register', { data: account })
  expect(result.status(), await result.text()).toBe(201)
  return account
}

export const test = base.extend<{ account: Account }>({
  account: async ({ request }, use) => { await use(await register(request)) },
})
export { expect }

export async function login(page: Page, account: Account) {
  if (!page.url().endsWith('/login')) await page.goto('/login')
  await page.locator('#email').fill(account.email)
  await page.locator('#password').fill(account.password)
  await page.getByRole('button', { name: 'Anmelden', exact: true }).click()
  await expect(page).toHaveURL(/\/dashboard$/)
  await expect.poll(() => page.evaluate(() => localStorage.getItem('token'))).toBeTruthy()
  await expect(page.getByText('Gesamt XP', { exact: true })).toBeVisible()
}

export async function api(page: Page, path: string) {
  const token = await page.evaluate(() => localStorage.getItem('token'))
  const result = await page.request.get('/api' + path, { headers: { Authorization: `Bearer ${token}` } })
  expect(result.ok(), await result.text()).toBeTruthy()
  return result.json()
}

export function card(page: Page, title: string) {
  return page.locator('div.group.base-element').filter({ has: page.locator('.title', { hasText: title }) })
}

// Click the visible custom control; the actual input intentionally has zero size.
export async function selectTask(page: Page, title: string) {
  const label = card(page, title).locator('label').filter({ has: page.locator('.checkmark:visible') })
  await label.locator('.checkmark').click()
  await expect(label.locator('input')).toBeChecked()
}

export async function createTask(page: Page, title: string, category?: string, dueDate?: string, duration = 30) {
  if (!page.url().endsWith('/tasks')) await page.goto('/tasks')
  await page.locator('button:has(.fa-plus):visible').click()
  const form = page.locator('form:visible')
  await form.locator('input[type="text"]').fill(title)
  await form.locator('input[type="number"]').fill(String(duration))
  await form.getByRole('button', { name: 'Easy', exact: true }).click()
  if (category) await form.locator('select').selectOption({ label: category })
  if (dueDate) await form.locator('input[type="date"]').fill(dueDate)
  const response = page.waitForResponse(r => r.url().endsWith('/api/tasks') && r.request().method() === 'POST')
  await form.getByRole('button', { name: 'Task erstellen', exact: true }).click()
  expect((await response).status()).toBe(201)
  await expect(card(page, title)).toBeVisible()
}

interface CompletionResult {
  xp: number
  badges: Array<{ name: string }>
  isStreakIncreased: boolean
}

export async function finishRewards(page: Page, results: CompletionResult[], expectedLevel?: number) {
  const next = page.getByRole('button', { name: 'Weiter', exact: true })
  if (results.some(result => result.isStreakIncreased)) {
    await expect(page.getByText('Streak verlängert!', { exact: true })).toBeVisible()
    await next.click()
  }
  for (let index = 0; index < results.length; index++) await next.click()
  await expect(page.getByText('Level Belohnung', { exact: true })).toBeVisible()
  if (expectedLevel) await expect(page.getByText(`Level ${expectedLevel}`, { exact: true })).toBeVisible()
  await next.click()
  for (const badge of results.flatMap(result => result.badges)) {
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
    if (/\/api\/tasks\/\d+\/complete$/.test(response.url()) && response.request().method() === 'POST')
      responses.push(response.json().then(data => { expect(response.status()).toBe(200); results.push(data) }))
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
  } finally { page.off('response', listener) }
}

export async function resetLink(account: Account) {
  const name = createHash('sha256').update(account.email).digest('hex').toUpperCase() + '.json'
  const path = join(process.env.FOCUSUP_E2E_DIR!, 'mail', name)
  let body = ''
  await expect.poll(async () => {
    try { body = JSON.parse(await readFile(path, 'utf8')).text; return body.includes('?token=') }
    catch { return false }
  }).toBe(true)
  const token = body.match(/[?]token=([A-Fa-f0-9]+)/)?.[1]
  expect(token).toBeTruthy()
  return '/reset-password?token=' + token
}
