import { flushPromises } from '@vue/test-utils'
import { describe, expect, it } from 'vitest'
import StatsCard from '@/components/ui/StatsCard.vue'
import Loading from '@/components/ui/Loading.vue'
import { button, charts, json, mockHttp, openPage, productivity } from './testSupport'
import { deferred, scenario } from './integrationSupport'

describe('Asynchrone Daten und Teilausfälle', () => {
  it('zeigt bei umgekehrter Antwortreihenfolge weiterhin den zuletzt gewählten Zeitraum', async () => {
    const server = scenario()
    const month = deferred<Response>()
    const quarter = deferred<Response>()
    const requests = mockHttp({
      ...server.routes,
      'GET /api/stats/productivity': ({ url }) => {
        const days = url.searchParams.get('rangeInDays')
        if (days === '30') return month.promise
        if (days === '90') return quarter.promise
        return json([productivity({ xpGained: 14 })])
      },
    })
    const page = await openPage('/dashboard', true, true)
    await button(page, '1M').trigger('click')
    await button(page, '3M').trigger('click')
    await flushPromises()
    expect(
      requests('GET', '/api/stats/productivity').map((r) => r.url.searchParams.get('rangeInDays')),
    ).toEqual(expect.arrayContaining(['30', '90']))
    quarter.resolve(json([productivity({ xpGained: 90 })]))
    await flushPromises()
    expect(charts(page)[0]?.series[0].data).toEqual([90])
    month.resolve(json([productivity({ xpGained: 30 })]))
    await flushPromises()
    expect(charts(page)[0]?.series[0].data).toEqual([90])
  }, 15000)

  it('zeigt trotz fehlgeschlagener Heatmap Kennzahlen und andere Diagramme', async () => {
    const server = scenario()
    mockHttp({
      ...server.routes,
      'GET /api/stats/productivity': ({ url }) =>
        url.searchParams.get('rangeInDays') === '91'
          ? json({ message: 'Heatmap unavailable' }, 503)
          : json([productivity({ xpGained: 35, completedTasks: 1 })]),
    })
    const page = await openPage('/stats', true, true)
    expect(page.findComponent(Loading).exists()).toBe(false)
    expect(page.findAllComponents(StatsCard)).toHaveLength(4)
    expect(page.get('[role="alert"]').text()).toContain('Die Heatmap konnte nicht geladen werden.')
    const [bars, , xp, heatmap] = charts(page)
    expect(bars?.series[0].data).toEqual([1])
    expect(xp?.series[0].data).toEqual([35])
    expect(heatmap?.series[0].data).toEqual([])
  }, 15000)
})
