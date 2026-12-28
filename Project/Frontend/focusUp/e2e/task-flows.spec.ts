import {
  test,
  expect,
  login,
  createTask,
  card,
  selectTask,
  api,
  accessToken,
  completeSelected,
} from './support/fixtures'

test('Task erstellen und bearbeiten bleibt nach Neuladen gespeichert', async ({
  page,
  account,
}) => {
  await login(page, account)
  await createTask(page, 'Original task', undefined, '2030-01-15')
  const row = card(page, 'Original task')
  await row.hover()
  await row.locator('button:has(.fa-pencil)').click()
  const form = page.locator('form:visible')
  await form.locator('input[type="text"]').fill('Updated task')
  const saved = page.waitForResponse(
    (r) => r.request().method() === 'PUT' && /\/api\/tasks\/\d+$/.test(r.url()),
  )
  await form.locator('button[type="submit"]').click()
  expect((await saved).ok()).toBeTruthy()
  await page.reload()
  await expect(card(page, 'Updated task')).toBeVisible()
  await expect(card(page, 'Original task')).toHaveCount(0)
  const tasks = await api(page, '/tasks')
  expect(tasks).toHaveLength(1)
  expect(tasks[0].title).toBe('Updated task')
  expect(tasks[0].dueDate.slice(0, 10)).toBe('2030-01-15')
})

test('Abschluss speichert Belohnung und Statistik und vergibt XP nur einmal', async ({
  page,
  account,
}) => {
  await login(page, account)
  // 300 minutes intentionally crosses the first level threshold.
  await createTask(page, 'Rewarded task', undefined, undefined, 300)
  const id = (await api(page, '/tasks'))[0].id
  await selectTask(page, 'Rewarded task')
  const results = await completeSelected(page, 1, 2)
  const awarded = results[0]!.xp
  expect(awarded).toBeGreaterThan(0)
  await expect(card(page, 'Rewarded task')).toHaveCount(0)
  await page.goto('/dashboard')
  const dashboard = await api(page, '/dashboard')
  expect(dashboard.totalXp).toBe(awarded)
  expect(dashboard.level).toBe(2)
  expect(dashboard.streakCount).toBe(1)
  expect(dashboard.tasksDone).toBe(1)
  await expect(page.locator('main')).toContainText(String(awarded))
  await page.goto('/stats')
  const stats = await api(page, '/stats?rangeInDays=7')
  expect(stats.tasksDone).toBe(1)
  expect(stats.totalXp).toBe(awarded)
  await expect(page.locator('table')).toContainText('Rewarded task')
  await page.goto('/profile')
  expect((await api(page, '/badges/unlocked')).length).toBeGreaterThan(0)
  await expect(page.getByText('First Step', { exact: true })).toBeVisible()
  const token = await accessToken(page)
  const duplicate = await page.request.post(`/api/tasks/${id}/complete`, {
    headers: { Authorization: `Bearer ${token}` },
  })
  expect(duplicate.status()).toBe(409)
  expect((await api(page, '/dashboard')).totalXp).toBe(awarded)
  await page.goto('/tasks')
  await page.getByText('Erledigt', { exact: true }).filter({ visible: true }).click()
  await expect(card(page, 'Rewarded task')).toBeVisible()
  await expect(card(page, 'Rewarded task').locator('input[type="checkbox"]').first()).toBeDisabled()
})

test('Mehrfachabschluss schliesst alle ausgewählten Tasks genau einmal ab', async ({
  page,
  account,
}) => {
  await login(page, account)
  await createTask(page, 'Batch task A')
  await createTask(page, 'Batch task B')
  for (const title of ['Batch task A', 'Batch task B']) await selectTask(page, title)
  const results = await completeSelected(page, 2)
  const total = results.reduce((sum, result) => sum + result.xp, 0)
  await expect(page.getByRole('button', { name: 'Tasks abschliessen', exact: true })).toHaveCount(0)
  await page.reload()
  const tasks = await api(page, '/tasks')
  expect(tasks).toHaveLength(2)
  expect(tasks.every((task: { status: number }) => task.status === 3)).toBe(true)
  const dashboard = await api(page, '/dashboard')
  expect(dashboard.tasksDone).toBe(2)
  expect(dashboard.totalXp).toBe(total)
  expect(dashboard.lastCompletedTasks).toHaveLength(2)
})

test('Kategorie erstellen, zuweisen und nach Reload filtern', async ({ page, account }) => {
  await login(page, account)
  await page.goto('/tasks')
  await page.locator('select[name="categories"]:visible').selectOption('new')
  const form = page.locator('form:visible')
  await form.locator('input[type="text"]').fill('E2E Kategorie')
  await form.locator('input[type="color"]').fill('#123456')
  const created = page.waitForResponse(
    (r) => r.url().endsWith('/api/categories') && r.request().method() === 'POST',
  )
  await form.locator('button[type="submit"]').click()
  expect((await created).status()).toBe(201)
  await createTask(page, 'Categorized task', 'E2E Kategorie')
  await createTask(page, 'Uncategorized task')
  await page.reload()
  await page.locator('select[name="categories"]:visible').selectOption({ label: 'E2E Kategorie' })
  await expect(card(page, 'Categorized task')).toBeVisible()
  await expect(card(page, 'Uncategorized task')).toHaveCount(0)
  await expect(card(page, 'Categorized task')).toContainText('E2E Kategorie')
  const categories = await api(page, '/categories')
  expect(categories[0].color).toBe('#123456')
  const tasks = await api(page, '/tasks')
  expect(
    tasks.find((task: { title: string }) => task.title === 'Categorized task').categoryId,
  ).toBe(categories[0].id)
})

test('Löschen kann abgebrochen werden und entfernt erst nach Bestätigung dauerhaft', async ({
  page,
  account,
}) => {
  await login(page, account)
  await createTask(page, 'Delete task')
  const row = card(page, 'Delete task')
  await row.hover()
  await row.locator('button:has(.fa-trash-can)').click()
  const confirm = page.getByRole('button', { name: 'Endgültig Löschen', exact: true })
  await expect(confirm).toBeVisible()
  await page.locator('button:has(.fa-x):visible').click()
  await page.reload()
  await expect(row).toBeVisible()
  await row.hover()
  await row.locator('button:has(.fa-trash-can)').click()
  await confirm.click()
  await expect(row).toHaveCount(0)
  await page.reload()
  await expect(row).toHaveCount(0)
  expect(await api(page, '/tasks')).toEqual([])
})
