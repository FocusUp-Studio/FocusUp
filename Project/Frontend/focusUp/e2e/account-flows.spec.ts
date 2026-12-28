import {
  test,
  expect,
  register,
  login,
  createTask,
  card,
  selectTask,
  api,
  accessToken,
  resetLink,
} from './support/fixtures'

test('Registrieren, anmelden und abmelden schützt private Seiten', async ({ page, request }) => {
  const account = {
    username: 'ui_' + Date.now(),
    email: 'ui_' + Date.now() + '@example.test',
    password: 'E2e-Password123!',
  }
  await page.goto('/register')
  await page.locator('#username').fill(account.username)
  await page.locator('#email').fill(account.email)
  await page.locator('#password').fill(account.password)
  await page.locator('#passwordConfirm').fill(account.password)
  await page.getByRole('button', { name: 'Registrieren', exact: true }).click()
  await expect(page).toHaveURL(/\/dashboard$/)
  await expect(page.getByText('Gesamt XP', { exact: true })).toBeVisible()
  await expect.poll(async () => (await api(page, '/Auth/me')).email).toBe(account.email)
  await page.goto('/profile')
  await expect(page.getByText(account.email, { exact: true })).toBeVisible()
  await page.getByRole('button', { name: 'Logout', exact: true }).click()
  await expect(page).toHaveURL(/\/login$/)
  await page.goto('/tasks')
  await expect(page).toHaveURL(/\/login$/)
  expect(await page.evaluate(() => localStorage.getItem('token'))).toBeNull()
  expect(await page.evaluate(() => localStorage.getItem('focusup-session'))).toBeNull()
  expect((await request.get('/api/tasks')).status()).toBe(401)
})

test('Benutzerwechsel trennt Daten und Auswahl', async ({ page, request, account }) => {
  await login(page, account)
  // Seed non-empty data so a stale store would be observable after switching users.
  const token = await accessToken(page)
  const headers = { Authorization: `Bearer ${token}` }
  expect(
    (
      await page.request.post('/api/categories', {
        headers,
        data: { name: 'Private category A', color: '#345678' },
      })
    ).status(),
  ).toBe(201)
  await createTask(page, 'Completed private task A', 'Private category A')
  const completedId = (await api(page, '/tasks'))[0].id
  expect(
    (await page.request.post(`/api/tasks/${completedId}/complete`, { headers })).status(),
  ).toBe(200)
  expect((await api(page, '/dashboard')).totalXp).toBeGreaterThan(0)
  const privateTitle = 'Private task A'
  await createTask(page, privateTitle, 'Private category A')
  await selectTask(page, privateTitle)
  await page.getByRole('link', { name: 'Profil', exact: true }).click()
  await page.getByRole('button', { name: 'Logout', exact: true }).click()
  await expect(page).toHaveURL(/\/login$/)
  const second = await register(request)
  await login(page, second)
  await expect(
    page.locator('.box-hover-animation').filter({ hasText: 'Gesamt XP' }).locator('.text-3xl'),
  ).toHaveText('0')
  await page.getByRole('link', { name: 'Tasks', exact: true }).click()
  await expect(card(page, privateTitle)).toHaveCount(0)
  expect(await api(page, '/tasks')).toEqual([])
  expect(await api(page, '/categories')).toEqual([])
  await expect(page.locator('select[name="categories"]:visible')).not.toContainText(
    'Private category A',
  )
  expect(await api(page, '/badges/unlocked')).toEqual([])
  expect((await api(page, '/dashboard')).totalXp).toBe(0)
  await expect(page.getByRole('button', { name: 'Tasks abschliessen', exact: true })).toHaveCount(0)
})

test('Passwort-Reset aus dem Testpostfach gilt genau einmal', async ({ page, account }) => {
  await page.goto('/forgot-password')
  await page.locator('#email').fill(account.email)
  await page.getByRole('button', { name: 'Reset-Link senden', exact: true }).click()
  await expect(page.getByText('Anfrage erfolgreich gesendet.', { exact: true })).toBeVisible()
  const link = await resetLink(account)
  const password = 'Changed-E2e-Password123!'
  await page.goto(link)
  await expect(page).toHaveURL(/\/reset-password$/)
  await page.locator('form input').nth(0).fill(password)
  await page.locator('form input').nth(1).fill(password)
  await page.getByRole('button', { name: /Passwort.*(ändern|zurücksetzen)/i }).click()
  await expect(
    page.getByText('Das Passwort konnte erfolgreich geändert werden.', { exact: true }),
  ).toBeVisible()
  await login(page, { ...account, password })
  await page.goto(link)
  await expect(page).toHaveURL(/\/reset-password$/)
  await page.locator('form input').nth(0).fill('Another-Password123!')
  await page.locator('form input').nth(1).fill('Another-Password123!')
  await page.getByRole('button', { name: /Passwort.*(ändern|zurücksetzen)/i }).click()
  await expect(
    page.getByText('Der Link ist ungültig oder abgelaufen.', { exact: true }),
  ).toBeVisible()
  await page.goto('/login')
  await page.locator('#email').fill(account.email)
  await page.locator('#password').fill(account.password)
  await page.getByRole('button', { name: 'Anmelden', exact: true }).click()
  await expect(page).toHaveURL(/\/login$/)
  await expect(
    page.getByText('E-Mail-Adresse oder Passwort ist falsch.', { exact: true }),
  ).toBeVisible()
  await login(page, { ...account, password })
})

test('Sitzung bleibt bei Reload und direkter geschützter URL erhalten', async ({
  page,
  account,
}) => {
  await login(page, account)
  await createTask(page, 'Persistente Sitzung')
  await page.reload()
  await expect(page).toHaveURL(/\/tasks$/)
  await expect(card(page, 'Persistente Sitzung')).toBeVisible()
  await page.goto('/stats')
  await expect(page).toHaveURL(/\/stats$/)
  expect((await api(page, '/Auth/me')).email).toBe(account.email)
})

test('Parallele Tabs stellen die Cookie-Sitzung wieder her und werden gemeinsam abgemeldet', async ({
  page,
  context,
  account,
}) => {
  await login(page, account)
  expect(await page.evaluate(() => localStorage.getItem('token'))).toBeNull()
  const initialCookies = await context.cookies()
  const refresh = initialCookies.find((cookie) => cookie.name === '__Host-focusup-refresh')
  expect(refresh?.httpOnly).toBe(true)
  expect(refresh?.secure).toBe(true)

  const second = await context.newPage()
  const third = await context.newPage()
  try {
    await Promise.all([second.goto('/tasks'), third.goto('/stats')])
    await expect(second).toHaveURL(/\/tasks$/)
    await expect(third).toHaveURL(/\/stats$/)
    await expect(second.getByRole('link', { name: 'Profil', exact: true })).toBeVisible()
    await expect(third.getByRole('link', { name: 'Profil', exact: true })).toBeVisible()
    expect(await second.evaluate(() => localStorage.getItem('token'))).toBeNull()

    await page.getByRole('link', { name: 'Profil', exact: true }).click()
    await page.getByRole('button', { name: 'Logout', exact: true }).click()
    await expect(page).toHaveURL(/\/login$/)
    await expect(second).toHaveURL(/\/login$/)
    await expect(third).toHaveURL(/\/login$/)
    expect(await second.evaluate(() => localStorage.getItem('focusup-session'))).toBeNull()
    await expect
      .poll(async () =>
        (await context.cookies()).some((cookie) => cookie.name === '__Host-focusup-refresh'),
      )
      .toBe(false)
  } finally {
    await second.close()
    await third.close()
  }
})
