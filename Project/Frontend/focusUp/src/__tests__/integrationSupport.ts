import { flushPromises, type VueWrapper } from '@vue/test-utils'
import router from '@/router'
import TasksComponent from '@/components/ui/TasksComponent.vue'
import TaskCompleteHandler from '@/components/ui/CompleteTaskComponents/TaskCompleteHandler.vue'
import {
  badge,
  category,
  dashboard,
  dashboardRoutes,
  json,
  productivity,
  stats,
  task,
  taskLog,
  user,
} from './testSupport'

export function deferred<T>() {
  let resolve!: (value: T) => void
  const promise = new Promise<T>((accept) => {
    resolve = accept
  })
  return { promise, resolve }
}

export function scenario() {
  const state = {
    user: { ...user },
    tasks: [task(), task({ id: 2, title: 'Bericht schreiben' })],
    categories: [{ ...category }],
    awards: [badge(1, 'First Step')],
    completed: new Set<number>(),
  }
  const summary = () => ({
    tasksDone: state.completed.size,
    tasksOpen: state.tasks.filter((t) => t.status !== 3).length,
    totalXp: state.completed.size * 35,
    streakCount: state.completed.size ? 4 : 3,
  })
  const routes = {
    ...dashboardRoutes,
    'GET /api/Auth/me': () => json(state.user),
    'POST /api/Auth/logout': () => new Response(null, { status: 204 }),
    'POST /api/Auth/login': () => json({ token: 'new-token' }),
    'GET /api/tasks': () => json(state.tasks),
    'GET /api/tasks/1': () => json(state.tasks[0]),
    'GET /api/tasks/2': () => json(state.tasks[1]),
    'GET /api/categories': () => json(state.categories),
    'GET /api/categories/3': () => json(state.categories[0]),
    'GET /api/dashboard': () =>
      json(
        dashboard({
          ...summary(),
          lastCompletedTasks: [...state.completed].map((id) => taskLog(id)),
        }),
      ),
    'GET /api/stats': () => json(stats(summary())),
    'GET /api/stats/productivity': () =>
      json([
        productivity({
          date: new Date(),
          completedTasks: state.completed.size,
          xpGained: state.completed.size * 35,
        }),
      ]),
    'GET /api/badges': () => json(state.awards),
    'GET /api/badges/unlocked': () => json(state.completed.size ? state.awards : []),
    'GET /uploads/badges/first_step.svg': () => new Response('<svg/>'),
  }
  function complete(id: number) {
    const item = state.tasks.find((t) => t.id === id)!
    if (state.completed.has(id)) return json({ message: 'Already completed' }, 409)
    state.completed.add(id)
    item.status = 3
    item.completedAt = new Date()
    return json({
      task: item,
      xp: 35,
      streakCountBefore: 3,
      streakCountAfter: 4,
      isStreakIncreased: state.completed.size === 1,
      badges: state.completed.size === 1 ? state.awards : [],
    })
  }
  return { state, routes, complete }
}

export function titles(page: VueWrapper) {
  return page.findAllComponents(TasksComponent).map((card) => card.props('taskTitle'))
}

export async function selectTasks(page: VueWrapper) {
  for (const card of page.findAllComponents(TasksComponent))
    await card.get('input[type="checkbox"]').trigger('click')
}

export async function finishRewards(page: VueWrapper) {
  // Bound the loop so a regression in the dialog fails without hanging the suite.
  for (let step = 0; step < 10 && page.findComponent(TaskCompleteHandler).exists(); step++) {
    const next = page
      .getComponent(TaskCompleteHandler)
      .findAll('button')
      .find((control) => control.text() === 'Weiter' || control.text() === 'Fertig')
    if (!next) throw new Error('Abschlussdialog bietet keinen nächsten Schritt an.')
    await next.trigger('click')
    await flushPromises()
  }
}

export async function navigate(path: string) {
  await router.push(path)
  await flushPromises()
}
