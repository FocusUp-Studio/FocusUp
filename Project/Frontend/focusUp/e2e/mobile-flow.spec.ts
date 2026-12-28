import {
  test,
  expect,
  login,
  createTask,
  card,
  selectTask,
  completeSelected,
  api,
} from './support/fixtures'

test.use({ viewport: { width: 390, height: 844 }, hasTouch: true, isMobile: true })

test('Mobile Task-Erstellung, Auswahl und Abschluss funktionieren', async ({ page, account }) => {
  await login(page, account)
  await createTask(page, 'Mobile task')
  await selectTask(page, 'Mobile task')
  await completeSelected(page, 1)
  await expect(card(page, 'Mobile task')).toHaveCount(0)
  await page.reload()
  expect((await api(page, '/dashboard')).tasksDone).toBe(1)
  expect(await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth + 1)).toBe(
    true,
  )
})
