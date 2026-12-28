import { mount } from '@vue/test-utils'
import { describe, expect, it, vi } from 'vitest'
import LevelIncrease from '@/components/ui/CompleteTaskComponents/LevelIncrease.vue'
import XpUpdate from '@/components/ui/CompleteTaskComponents/XpUpdate.vue'
import { useStatsStore } from '@/stores/statsStore'
import { button, dashboard, mockHttp, openPage, submit, task } from './testSupport'

describe('Reward presentation boundaries', () => {
  it('animates exactly across a level threshold and exposes the next requirement', async () => {
    vi.useFakeTimers()
    try {
      const dialog = mount(LevelIncrease, {
        props: { levelBeforeXP: 1, totalTaskXP: 3, currXP: 99, nextLevelXP: 100 },
      })
      expect(dialog.text()).toContain('99 / 100 XP')
      await vi.advanceTimersByTimeAsync(400)
      expect(dialog.text()).toContain('Level 2')
      expect(dialog.text()).toContain('Level Up')
      await vi.runAllTimersAsync()
      expect(dialog.text()).toContain('+ 3 XP')
      expect(dialog.text()).toContain('2 / 400 XP')
      expect(dialog.text()).not.toContain('Level Up')
      await button(dialog, 'Weiter').trigger('click')
      expect(dialog.emitted('submit')).toHaveLength(1)
    } finally {
      vi.useRealTimers()
    }
  })

  it('shows the base, duration and streak reward total and allows skipping the presentation', async () => {
    vi.useFakeTimers()
    try {
      useStatsStore().$patch({ dashboardData: dashboard({ streakCount: 5 }) })
      const dialog = mount(XpUpdate, { props: { task: task({ difficulty: 2, durationMin: 30 }) } })
      await vi.runAllTimersAsync()
      expect(dialog.text()).toContain('35 XP')
      expect(dialog.text()).toContain('+ 20 XP')
      expect(dialog.text()).toContain('+ 10 XP')
      expect(dialog.text()).toContain('+ 3 XP')
      await button(dialog, 'Skip').trigger('click')
      expect(dialog.emitted('skip')).toHaveLength(1)
    } finally {
      vi.useRealTimers()
    }
  })
})

describe('Registration and password reset boundaries', () => {
  it.each([
    ['', 'nora@example.test', 'Der Benutzername muss 1 bis 50 Zeichen enthalten.'],
    ['Nora', 'not-an-email', 'Gib eine gültige E-Mail-Adresse ein'],
    ['a'.repeat(51), 'nora@example.test', 'Der Benutzername muss 1 bis 50 Zeichen enthalten.'],
  ])(
    'rejects invalid registration input before calling the service',
    async (username, email, error) => {
      const requests = mockHttp()
      const page = await openPage('/register')
      await page.get('#username').setValue(username)
      await page.get('#email').setValue(email)
      await page.get('#password').setValue('FixturePassword42!')
      await page.get('#passwordConfirm').setValue('FixturePassword42!')
      await submit(page)
      expect(page.text()).toContain(error)
      expect(requests('POST', '/api/Auth/register')).toHaveLength(0)
    },
  )

  it.each(['/register', '/reset-password#token=' + 'aB12'.repeat(16)])(
    'keeps password and confirmation visibility independent on %s',
    async (path) => {
      const page = await openPage(path)
      const inputs = page.findAll('form input[autocomplete="new-password"]')
      expect(inputs).toHaveLength(2)
      const findToggle = () => page.findAll('form button[type="button"]')
      await findToggle()[0]!.trigger('click')
      expect(inputs[0]!.attributes('type')).toBe('text')
      expect(inputs[1]!.attributes('type')).toBe('password')
      await findToggle()[1]!.trigger('click')
      expect(inputs[1]!.attributes('type')).toBe('text')
      await findToggle()[0]!.trigger('click')
      await findToggle()[1]!.trigger('click')
      expect(inputs.map((input) => input.attributes('type'))).toEqual(['password', 'password'])
    },
  )
})
