import { flushPromises } from '@vue/test-utils'
import { describe, expect, it, vi } from 'vitest'
import Categories from '@/components/ui/Categories.vue'
import CreateCategory from '@/components/ui/CreateCategory.vue'
import CreateTask from '@/components/ui/CreateTask.vue'
import Filter from '@/components/ui/Filter.vue'
import TasksComponent from '@/components/ui/TasksComponent.vue'
import { useAuthStore } from '@/stores/authStore'
import { deferred } from './integrationSupport'
import {
  button,
  category,
  dashboardRoutes,
  json,
  mockHttp,
  noContent,
  openPage,
  task,
} from './testSupport'

const first = task({ categoryId: category.id, dueDate: new Date('2026-02-10T12:00:00Z') })
const second = task({ id: 2, title: 'Write report', durationMin: 10 })
const third = task({ id: 3, title: 'Done', status: 3, categoryId: category.id })
const fourth = task({ id: 4, title: 'Buy supplies', durationMin: 5 })
const routes = {
  ...dashboardRoutes,
  'GET /api/tasks': () => json([first, second, third, fourth]),
  'GET /api/categories': () => json([category]),
}

function titles(page: Awaited<ReturnType<typeof openPage>>) {
  return page.findAllComponents(TasksComponent).map((card) => card.props('taskTitle'))
}

describe('Task selection and reward boundaries', () => {
  it('preserves category, search and selection while resizing the desktop task list', async () => {
    mockHttp(routes)
    vi.stubGlobal('innerHeight', 1200)
    const page = await openPage('/tasks', true)
    expect(titles(page)).toEqual([first.title, second.title, fourth.title])
    const categoryChip = page
      .findAllComponents(Categories)
      .find((chip) => chip.props('id') === category.id)!
    await categoryChip.trigger('click')
    expect(titles(page)).toEqual([first.title])

    await page
      .findAll('main span')
      .find((tab) => tab.text() === 'Alle')!
      .trigger('click')
    expect(titles(page)).toEqual([first.title, third.title])
    await page.getComponent(TasksComponent).get('input[type="checkbox"]').trigger('click')
    expect(localStorage.getItem('checkedTasks_7')).toBe('[1]')
    expect(
      page.findAllComponents(TasksComponent)[1]!.get('input[type="checkbox"]').element,
    ).toHaveProperty('disabled', true)

    vi.stubGlobal('innerHeight', 720)
    window.dispatchEvent(new Event('resize'))
    await flushPromises()
    expect(titles(page)).toEqual([first.title, third.title])
    expect(page.getComponent(TasksComponent).get('input[type="checkbox"]').element).toHaveProperty(
      'checked',
      true,
    )
    await page.getComponent(TasksComponent).get('input[type="checkbox"]').trigger('click')
    expect(localStorage.getItem('checkedTasks_7')).toBe('[]')
  })

  it('supports desktop filters, sorting, category removal and cancelled creation without mutations', async () => {
    const requests = mockHttp({
      ...routes,
      'DELETE /api/categories/3': () => noContent(),
    })
    vi.stubGlobal('innerHeight', 1200)
    const page = await openPage('/tasks', true)
    await button(page, 'nach Datum').trigger('click')
    expect(titles(page)[0]).toBe(first.title)
    await button(page, 'nach Datum').trigger('click')
    expect(titles(page)).toEqual([first.title, second.title, fourth.title])
    await button(page, 'Filter').trigger('click')
    const filter = page.getComponent(Filter)
    await button(filter, 'Kurze Aufgaben').trigger('click')
    await button(filter, 'Anwenden').trigger('click')
    expect(titles(page)).toEqual([second.title, fourth.title])
    await button(page, 'Filter').trigger('click')
    expect(titles(page)).toEqual([first.title, second.title, fourth.title])

    await button(page, 'Neue Task erstellen').trigger('click')
    const create = page.getComponent(CreateTask)
    expect(create.props('isShown')).toBe(true)
    create.vm.$emit('cancel')
    await flushPromises()
    expect(create.props('isShown')).toBe(false)
    expect(requests('POST', '/api/tasks')).toHaveLength(0)
    await page
      .findAll('main span')
      .find((span) => span.text() === 'Erstelle Kategorie')!
      .trigger('click')
    const createCategory = page.getComponent(CreateCategory)
    expect(createCategory.props('isShown')).toBe(true)
    createCategory.vm.$emit('cancel')
    await flushPromises()
    expect(createCategory.props('isShown')).toBe(false)
    const chip = page
      .findAllComponents(Categories)
      .find((item) => item.props('id') === category.id)!
    await chip.get('button').trigger('click')
    await flushPromises()
    expect(requests('DELETE', '/api/categories/3')).toHaveLength(1)
  })

  it('retains failed selected tasks and prevents a duplicate in-flight completion', async () => {
    const inflight = deferred<Response>()
    const requests = mockHttp({
      ...routes,
      'POST /api/tasks/1/complete': () => inflight.promise,
      'POST /api/tasks/2/complete': () => json({}, 409),
    })
    const page = await openPage('/tasks', true)
    const cards = page.findAllComponents(TasksComponent)
    await cards[0]!.get('input[type="checkbox"]').trigger('click')
    await cards[1]!.get('input[type="checkbox"]').trigger('click')
    const complete = button(page, 'Tasks abschliessen')
    await complete.trigger('click')
    await complete.trigger('click')
    expect(complete.element).toHaveProperty('disabled', true)
    expect(requests('POST', '/api/tasks/1/complete')).toHaveLength(1)
    inflight.resolve(
      json({
        task: { ...first, status: 3 },
        xp: 35,
        streakCountBefore: 1,
        streakCountAfter: 1,
        isStreakIncreased: false,
        badges: [],
      }),
    )
    await flushPromises()
    expect(requests('POST', '/api/tasks/2/complete')).toHaveLength(1)
    expect(localStorage.getItem('checkedTasks_7')).toBe('[2]')
    expect(page.get('[role="alert"]').text()).toContain(
      'Einige Tasks konnten nicht abgeschlossen werden',
    )
  })

  it('does not apply an abandoned in-flight reward to the next account', async () => {
    const inflight = deferred<Response>()
    const requests = mockHttp({
      ...routes,
      'POST /api/tasks/1/complete': () => inflight.promise,
      'POST /api/Auth/logout': () => noContent(),
    })
    const page = await openPage('/tasks', true)
    await page.getComponent(TasksComponent).get('input[type="checkbox"]').trigger('click')
    await button(page, 'Tasks abschliessen').trigger('click')
    await useAuthStore().logout()
    inflight.resolve(
      json({
        task: { ...first, status: 3 },
        xp: 35,
        streakCountBefore: 1,
        streakCountAfter: 1,
        isStreakIncreased: false,
        badges: [],
      }),
    )
    await flushPromises()
    expect(requests('POST', '/api/tasks/1/complete')).toHaveLength(1)
    expect(useAuthStore().token).toBeNull()
    expect(page.text()).not.toContain('XP verdient')
  })
})
