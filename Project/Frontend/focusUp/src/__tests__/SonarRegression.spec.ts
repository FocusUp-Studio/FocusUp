import { flushPromises, mount } from '@vue/test-utils'
import { defineComponent, h } from 'vue'
import { describe, expect, it, vi } from 'vitest'
import CreateTask from '@/components/ui/CreateTask.vue'
import UpdateTaskComponent from '@/components/ui/UpdateTaskComponent.vue'
import CreateCategory from '@/components/ui/CreateCategory.vue'
import TasksComponent from '@/components/ui/TasksComponent.vue'
import Filter from '@/components/ui/Filter.vue'
import PlaceholderTask from '@/components/ui/PlaceholderTask.vue'
import { button, category, json, mockHttp, openPage, task } from './testSupport'

function expectUniqueAssociatedFields(root: Element) {
  const fields = [...root.querySelectorAll<HTMLElement>('input[id], textarea[id], select[id]')]
  expect(new Set(fields.map((field) => field.id)).size).toBe(fields.length)
  for (const label of root.querySelectorAll<HTMLLabelElement>('label[for]')) {
    expect(fields.filter((field) => field.id === label.htmlFor)).toHaveLength(1)
  }
  return fields
}

describe('Form controls and labels', () => {
  it('associates every field in simultaneous create, edit and category dialogs uniquely', async () => {
    mockHttp({ 'GET /api/categories': () => json([category]) })
    const root = mount(
      defineComponent({
        setup: () => () =>
          h('div', [
            h(CreateTask, { isShown: true, onSubmit: vi.fn(async () => true) }),
            h(UpdateTaskComponent, { task: task() }),
            h(UpdateTaskComponent, { task: task({ id: 2 }) }),
            h(CreateCategory, { isShown: true }),
          ]),
      }),
    )
    await flushPromises()
    expect(expectUniqueAssociatedFields(root.element)).toHaveLength(17)
    const swatch = root.get('button[aria-label="Farbe #efb7b0"]')
    expect(swatch.attributes('type')).toBe('button')
    await swatch.trigger('click')
    expect(swatch.attributes('aria-pressed')).toBe('true')
  })

  it('labels the two reset password fields independently and retains password-manager semantics', async () => {
    const wrapper = await openPage('/reset-password#token=' + 'a'.repeat(64))
    const fields = expectUniqueAssociatedFields(wrapper.element)
    expect(fields).toHaveLength(2)
    expect(fields.map((field) => field.getAttribute('autocomplete'))).toEqual([
      'new-password',
      'new-password',
    ])
  })

  it('does not expose a selectable checkbox while a task card is loading', () => {
    const wrapper = mount(PlaceholderTask)
    expect(wrapper.find('input').exists()).toBe(false)
    expect(wrapper.find('[aria-hidden="true"]').exists()).toBe(true)
  })

  it('gives mobile and desktop selection controls unique accessible labels', async () => {
    const wrapper = mount(TasksComponent, {
      props: {
        taskTitle: 'Mathe',
        taskDescription: '',
        timeMin: 30,
        xp: 35,
        completed: false,
        difficulty: 1,
        isChecked: false,
        isCompleted: false,
      },
    })
    const fields = expectUniqueAssociatedFields(wrapper.element)
    expect(fields).toHaveLength(2)
    const labels = wrapper.findAll('label[for]')
    expect(labels).toHaveLength(2)
    expect(labels.map((label) => label.text())).toEqual(['Mathe auswählen', 'Mathe auswählen'])
    await wrapper.get('input[type="checkbox"]').trigger('click')
    expect(wrapper.emitted('checked')).toHaveLength(1)
  })
})

it('preserves the selected quick filter when clearing previously active extended filters', async () => {
  const tasks = [
    task({ id: 1, xp: 35, status: 1 }),
    task({ id: 2, xp: 120, status: 3 }),
    task({ id: 3, xp: 40, status: 3 }),
  ]
  const filter = mount(Filter, { props: { isShown: true, tasks, categories: [category] } })
  await button(filter, 'Erweiterter Filter').trigger('click')
  await filter.get('input[name="status"][value="Open"]').setValue()
  await button(filter, 'Hohes XP').trigger('click')
  await button(filter, 'Anwenden').trigger('click')
  expect(filter.emitted('submit')).toEqual([[[tasks[1]]]])
})
