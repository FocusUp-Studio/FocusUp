import { flushPromises } from '@vue/test-utils'
import { describe, expect, it, vi } from 'vitest'
import { useStatsStore } from '@/stores/statsStore'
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

  it('zeigt einen neutralen Fehler für den aktuellen Zeitraum und erholt sich nach Auswahl eines anderen', async () => {
    const server = scenario()
    mockHttp({
      ...server.routes,
      'GET /api/stats/productivity': ({ url }) =>
        url.searchParams.get('rangeInDays') === '30'
          ? json({ message: 'Interne sensible Fehlerdetails' }, 503)
          : json([productivity({ xpGained: 21 })]),
    })
    const page = await openPage('/dashboard', true, true)
    await button(page, '1M').trigger('click')
    await flushPromises()
    expect(page.get('[role="alert"]').text()).toBe(
      'Die Produktivitätsdaten konnten nicht geladen werden.',
    )
    expect(page.text()).not.toContain('Interne sensible Fehlerdetails')
    expect(charts(page)[0]?.series[0].data).toBeUndefined()

    await button(page, '3M').trigger('click')
    await flushPromises()
    expect(page.find('[role="alert"]').exists()).toBe(false)
    expect(charts(page)[0]?.series[0].data).toEqual([21])
  })

  it('ignoriert eine abgelehnte ältere Anfrage und behandelt eine aktuelle Promise-Ablehnung', async () => {
    const server = scenario()
    mockHttp(server.routes)
    const page = await openPage('/dashboard', true, true)
    let rejectStale!: (reason: Error) => void
    const stale = new Promise<ReturnType<typeof productivity>[]>((_resolve, reject) => {
      rejectStale = reject
    })
    const spy = vi.spyOn(useStatsStore(), 'productivity').mockReturnValueOnce(stale)
    await button(page, '1M').trigger('click')
    await button(page, '3M').trigger('click')
    await flushPromises()
    rejectStale(new Error('Veraltete Antwort'))
    await flushPromises()
    expect(page.find('[role="alert"]').exists()).toBe(false)

    spy.mockRejectedValueOnce(new Error('Interne Promise-Ablehnung'))
    await button(page, '14T').trigger('click')
    await flushPromises()
    expect(page.get('[role="alert"]').text()).toBe(
      'Die Produktivitätsdaten konnten nicht geladen werden.',
    )
    expect(page.text()).not.toContain('Interne Promise-Ablehnung')
  })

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
