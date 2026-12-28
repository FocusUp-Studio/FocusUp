import { flushPromises } from '@vue/test-utils'
import { describe, expect, it } from 'vitest'
import CreateTask from '@/components/ui/CreateTask.vue'
import CreateCategory from '@/components/ui/CreateCategory.vue'
import Badges from '@/components/ui/Badges.vue'
import StatsCard from '@/components/ui/StatsCard.vue'
import StatsOverviewCard from '@/components/ui/StatsOverviewCard.vue'
import TaskCompleteHandler from '@/components/ui/CompleteTaskComponents/TaskCompleteHandler.vue'
import { SESSION_HINT, useAuthStore } from '@/stores/authStore'
import { useTaskStore } from '@/stores/taskStore'
import { useStatsStore } from '@/stores/statsStore'
import { useCategoryStore } from '@/stores/categoryStore'
import router from '@/router'
import { button, category, json, mockHttp, openPage, submit, task } from './testSupport'
import {
  deferred,
  finishRewards,
  navigate,
  scenario,
  selectTasks,
  titles,
} from './integrationSupport'

async function createForm(page: Awaited<ReturnType<typeof openPage>>) {
  await button(page, 'Neue Task').trigger('click')
  const form = page.getComponent(CreateTask)
  await form.get('input[type="text"]').setValue('Integration task')
  await form.get('input[type="number"]').setValue('30')
  await button(form, 'Easy').trigger('click')
  return form
}

describe('Seitenübergreifende Frontend-Integration', () => {
  it('aktualisiert nach Abschluss Tasks, Dashboard, Statistik und Profil mit denselben Serverdaten', async () => {
    const server = scenario()
    const requests = mockHttp({
      ...server.routes,
      'POST /api/tasks/1/complete': () => server.complete(1),
    })
    const page = await openPage('/tasks', true, true)
    await page
      .findAllComponents({ name: 'TasksComponent' })[0]!
      .get('input[type="checkbox"]')
      .trigger('click')
    await button(page, 'Tasks abschliessen').trigger('click')
    await flushPromises()
    await finishRewards(page)
    expect(titles(page)).toEqual(['Bericht schreiben'])
    await navigate('/dashboard')
    const xp = page
      .findAllComponents(StatsOverviewCard)
      .find((card) => card.props('statsName') === 'Gesamt XP')
    expect(xp?.props('statsValue')).toBe(35)
    await navigate('/stats')
    expect(
      page
        .findAllComponents(StatsCard)
        .find((card) => card.props('title') === 'Erledigte Task')
        ?.props('cardValue'),
    ).toBe(1)
    await navigate('/profile')
    expect(page.getComponent(Badges).props('checked')).toBe(true)
    expect(page.text()).toContain('4-Tage-Streak')
    expect(requests('POST', '/api/tasks/1/complete')).toHaveLength(1)
  }, 15000)

  it('behält beim Mehrfachabschluss nur fehlgeschlagene Tasks ausgewählt und belohnt beim Wiederholen keine Task doppelt', async () => {
    const server = scenario()
    let rejectSecond = true
    const requests = mockHttp({
      ...server.routes,
      'POST /api/tasks/1/complete': () => server.complete(1),
      'POST /api/tasks/2/complete': () =>
        rejectSecond ? json({ message: 'Unavailable' }, 503) : server.complete(2),
    })
    const page = await openPage('/tasks', true, true)
    await selectTasks(page)
    await button(page, 'Tasks abschliessen').trigger('click')
    await flushPromises()
    const retained = JSON.parse(localStorage.getItem('checkedTasks_7') ?? '[]')
    expect(retained).toEqual([2])
    await finishRewards(page)
    expect(titles(page)).toEqual(['Bericht schreiben'])
    rejectSecond = false
    await button(page, 'Tasks abschliessen').trigger('click')
    await flushPromises()
    await finishRewards(page)
    expect(server.state.completed.size).toBe(2)
    expect(requests('POST', '/api/tasks/1/complete')).toHaveLength(1)
    expect(requests('POST', '/api/tasks/2/complete')).toHaveLength(2)
    expect(localStorage.getItem('checkedTasks_7')).toBeNull()
  }, 15000)

  it('sendet bei Doppelklick auf Speichern während einer offenen Anfrage nur einen POST', async () => {
    const server = scenario()
    const pending = deferred<Response>()
    const requests = mockHttp({ ...server.routes, 'POST /api/tasks': () => pending.promise })
    const page = await openPage('/tasks', true, true)
    const form = await createForm(page)
    await form.get('button[type="submit"]').trigger('click')
    await form.get('button[type="submit"]').trigger('click')
    try {
      expect(requests('POST', '/api/tasks')).toHaveLength(1)
      expect(form.get('button[type="submit"]').attributes('disabled')).toBeDefined()
    } finally {
      pending.resolve(json(3, 201))
      await flushPromises()
    }
  }, 15000)

  it('sendet bei Doppelklick auf Abschliessen nur eine Anfrage pro Task', async () => {
    const server = scenario()
    const pending = deferred<Response>()
    const requests = mockHttp({
      ...server.routes,
      'POST /api/tasks/1/complete': () => pending.promise,
    })
    const page = await openPage('/tasks', true, true)
    await page
      .findAllComponents({ name: 'TasksComponent' })[0]!
      .get('input[type="checkbox"]')
      .trigger('click')
    await button(page, 'Tasks abschliessen').trigger('click')
    await button(page, 'Tasks abschliessen').trigger('click')
    try {
      expect(requests('POST', '/api/tasks/1/complete')).toHaveLength(1)
      expect(button(page, 'Tasks abschliessen').attributes('disabled')).toBeDefined()
    } finally {
      pending.resolve(server.complete(1))
      await flushPromises()
    }
  }, 15000)

  it.each([true, false])(
    'erhält Bearbeitungseingaben bei Sitzungsablauf und behandelt Refresh-Erfolg=%s',
    async (refreshSucceeds) => {
      const server = scenario()
      const refresh = deferred<Response>()
      const requests = mockHttp({
        ...server.routes,
        'POST /api/tasks': ({ headers }) =>
          headers.get('Authorization') === 'Bearer refreshed' ? json(3, 201) : json({}, 401),
        'POST /api/Auth/refresh': () => refresh.promise,
      })
      const page = await openPage('/tasks', true, true)
      const form = await createForm(page)
      await form.get('form').trigger('submit')
      await flushPromises()
      expect(form.get<HTMLInputElement>('input[type="text"]').element.value).toBe(
        'Integration task',
      )
      refresh.resolve(refreshSucceeds ? json({ newAccessToken: 'refreshed' }) : json({}, 401))
      await flushPromises()
      expect(requests('POST', '/api/Auth/refresh')).toHaveLength(1)
      expect(requests('POST', '/api/tasks')).toHaveLength(refreshSucceeds ? 2 : 1)
      expect(router.currentRoute.value.path).toBe(refreshSucceeds ? '/tasks' : '/login')
      expect(useAuthStore().isAuth).toBe(refreshSucceeds)
      expect(localStorage.getItem('token')).toBeNull()
      expect(useAuthStore().token).toBe(refreshSucceeds ? 'refreshed' : null)
      expect(localStorage.getItem(SESSION_HINT)).toBe(refreshSucceeds ? '1' : null)
      expect(
        requests('POST', '/api/tasks')[requests('POST', '/api/tasks').length - 1]?.headers.get(
          'Authorization',
        ),
      ).toBe(refreshSucceeds ? 'Bearer refreshed' : 'Bearer test-token')
    },
    15000,
  )

  it('trennt nach Logout und Login mit anderem Benutzer Tasks, Kategorien, Statistik und Auswahl', async () => {
    const server = scenario()
    mockHttp(server.routes)
    const page = await openPage('/tasks', true, true)
    await selectTasks(page)
    await navigate('/profile')
    await button(page, 'Logout').trigger('click')
    await flushPromises()
    expect.soft(useTaskStore().allTasksData ?? []).toEqual([])
    expect.soft(useCategoryStore().categoriesData ?? []).toEqual([])
    expect.soft(useStatsStore().dashboardData).toBeNull()
    server.state.user = { id: 8, username: 'SecondUser', email: 'second@example.test' }
    server.state.tasks = [task({ id: 8, title: 'Private second task' })]
    server.state.categories = [{ ...category, id: 8, userId: 8, name: 'Second category' }]
    server.state.completed.clear()
    await page.get('#email').setValue('second@example.test')
    await page.get('#password').setValue('Password123!')
    await submit(page)
    await navigate('/tasks')
    expect(titles(page)).toEqual(['Private second task'])
    expect(page.text()).not.toContain('Schule')
    expect(page.text()).not.toContain('Mathe üben')
    expect(page.get('select[name="categories"]').text()).toContain('Second category')
    expect(
      page
        .findAll('input[type="checkbox"]')
        .every((input) => !(input.element as HTMLInputElement).checked),
    ).toBe(true)
    expect(localStorage.getItem('checkedTasks_8')).toBeNull()
  }, 15000)

  it('verwendet eine neu angelegte Kategorie direkt im Taskformular, in der Liste und im Filter', async () => {
    const server = scenario()
    const added = { ...category, id: 9, name: 'Integration category', color: '#123456' }
    const requests = mockHttp({
      ...server.routes,
      'POST /api/categories': () => {
        server.state.categories.push(added)
        return json(9, 201)
      },
      'POST /api/tasks': ({ body }) => {
        server.state.tasks.push(
          task({ ...(body as object), id: 3, title: 'Integration task', categoryId: 9 }),
        )
        return json(3, 201)
      },
    })
    const page = await openPage('/tasks', true, true)
    await page.get('select[name="categories"]').setValue('new')
    const categoryForm = page.getComponent(CreateCategory)
    await categoryForm.get('input[type="text"]').setValue(added.name)
    await categoryForm.get('input[type="color"]').setValue(added.color)
    await submit(categoryForm)
    const form = await createForm(page)
    expect(form.get('select').text()).toContain(added.name)
    await form.get('select').setValue('9')
    await submit(form)
    expect(requests('POST', '/api/tasks')[0]?.body).toMatchObject({ categoryId: 9 })
    await page.get('select[name="categories"]').setValue(added.name)
    expect(titles(page)).toEqual(['Integration task'])
    const card = page.findAllComponents({ name: 'TasksComponent' })[0]!
    expect(card.text()).toContain(added.name)
    expect(card.html()).toContain('rgb(18, 52, 86)')
  }, 15000)

  it('behält nach Netzwerkfehler die Eingaben und kann die Task beim erneuten Versuch speichern', async () => {
    const server = scenario()
    let attempts = 0
    const requests = mockHttp({
      ...server.routes,
      'POST /api/tasks': () => {
        if (++attempts === 1) throw new TypeError('Network request failed')
        server.state.tasks.push(task({ id: 3, title: 'Integration task' }))
        return json(3, 201)
      },
    })
    const page = await openPage('/tasks', true, true)
    const form = await createForm(page)
    await submit(form)
    expect(form.props('isShown')).toBe(true)
    expect(form.get<HTMLInputElement>('input[type="text"]').element.value).toBe('Integration task')
    expect(form.text()).toContain('Die Task konnte nicht gespeichert werden.')
    expect(useTaskStore().loading).toBe(false)
    await submit(form)
    expect(form.props('isShown')).toBe(false)
    expect(titles(page)).toContain('Integration task')
    expect(requests('POST', '/api/tasks')).toHaveLength(2)
    expect(page.findComponent(TaskCompleteHandler).exists()).toBe(false)
  }, 15000)
  it('übernimmt eine verspätete Task-Antwort der alten Sitzung nicht in die neue Sitzung', async () => {
    const server = scenario()
    const oldResponse = deferred<Response>()
    let delayNext = false
    mockHttp({
      ...server.routes,
      'GET /api/tasks': () => {
        if (delayNext) {
          delayNext = false
          return oldResponse.promise
        }
        return json(server.state.tasks)
      },
    })
    const page = await openPage('/tasks', true, true)
    const previousTasks = [...server.state.tasks]
    delayNext = true
    const previousRequest = useTaskStore().getAllTasks()
    await useAuthStore().logout()
    await flushPromises()
    server.state.user = { id: 8, username: 'NewUser', email: 'new@example.test' }
    server.state.tasks = [task({ id: 8, title: 'New user task' })]
    server.state.categories = []
    await page.get('#email').setValue('new@example.test')
    await page.get('#password').setValue('Password123!')
    await submit(page)
    oldResponse.resolve(json(previousTasks))
    await previousRequest
    await navigate('/tasks')
    expect(titles(page)).toEqual(['New user task'])
    expect(useTaskStore().allTasksData?.map((item) => item.id)).toEqual([8])
    expect(useAuthStore().user?.id).toBe(8)
  }, 15000)
})
