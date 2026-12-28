import { describe, expect, it } from 'vitest'
import { apiFetch } from '@/api/api'
import { loginApi } from '@/api/auth.api'
import { SESSION_HINT, useAuthStore } from '@/stores/authStore'
import { json, mockHttp, noContent, task, user } from './testSupport'
import { deferred } from './integrationSupport'

function seedSession() {
  localStorage.setItem(SESSION_HINT, '1')
  useAuthStore().$patch({ token: 'old-token', user })
}

describe('API-Client und Sitzung', () => {
  it('verwendet den Sitzungstoken und verarbeitet eine Antwort ohne Inhalt', async () => {
    seedSession()
    const requests = mockHttp({ 'DELETE /api/tasks/1': () => noContent() })
    await expect(apiFetch('/tasks/1', { method: 'DELETE' })).resolves.toBeUndefined()
    const [request] = requests('DELETE', '/api/tasks/1')
    expect(request?.headers.get('Authorization')).toBe('Bearer old-token')
    expect(request?.credentials).toBe('include')
  })

  it('erneuert den Token bei HTTP 401 und wiederholt die Anfrage mit dem neuen Token', async () => {
    seedSession()
    const requests = mockHttp({
      'GET /api/tasks': ({ headers }) =>
        headers.get('Authorization') === 'Bearer renewed' ? json([task()]) : json({}, 401),
      'POST /api/Auth/refresh': () => json({ newAccessToken: 'renewed' }),
    })
    await expect(apiFetch('/tasks')).resolves.toMatchObject([{ id: 1 }])
    expect(
      requests('GET', '/api/tasks').map(({ headers }) => headers.get('Authorization')),
    ).toEqual(['Bearer old-token', 'Bearer renewed'])
    expect(requests('POST', '/api/Auth/refresh')).toHaveLength(1)
    expect(requests('POST', '/api/Auth/refresh')[0]?.headers.get('X-FocusUp-Request')).toBe('1')
    expect(useAuthStore().token).toBe('renewed')
    expect(localStorage.getItem('token')).toBeNull()
  })

  it('entfernt die Sitzung bei abgelehnter Token-Erneuerung', async () => {
    seedSession()
    const requests = mockHttp({
      'GET /api/tasks': () => json({}, 401),
      'POST /api/Auth/refresh': () => json({}, 401),
      'POST /api/Auth/logout': () => noContent(),
    })
    await expect(apiFetch('/tasks')).rejects.toThrow('Session abgelaufen.')
    expect(requests('GET', '/api/tasks')).toHaveLength(1)
    expect(requests('POST', '/api/Auth/logout')).toHaveLength(1)
    expect(requests('POST', '/api/Auth/logout')[0]?.headers.get('X-FocusUp-Request')).toBe('1')
    expect(localStorage.getItem('token')).toBeNull()
    expect(localStorage.getItem(SESSION_HINT)).toBeNull()
    expect(useAuthStore().isAuth).toBe(false)
    expect(useAuthStore().user).toBeNull()
  })

  it('führt bei parallelen 401-Antworten nur eine Rotation aus und verwendet das Ergebnis gemeinsam', async () => {
    seedSession()
    const rotation = deferred<Response>()
    const requests = mockHttp({
      'GET /api/tasks': ({ headers }) =>
        headers.get('Authorization') === 'Bearer renewed' ? json([task()]) : json({}, 401),
      'POST /api/Auth/refresh': () => rotation.promise,
    })
    const one = apiFetch('/tasks')
    const two = apiFetch('/tasks')
    await Promise.resolve()
    await Promise.resolve()
    rotation.resolve(json({ newAccessToken: 'renewed' }))
    await expect(Promise.all([one, two])).resolves.toHaveLength(2)
    expect(requests('POST', '/api/Auth/refresh')).toHaveLength(1)
    expect(requests('POST', '/api/Auth/refresh')[0]?.headers.get('X-FocusUp-Request')).toBe('1')
    expect(requests('GET', '/api/tasks')).toHaveLength(4)
    expect(localStorage.getItem('token')).toBeNull()
  })

  it('verwendet für eine verzögerte alte 401-Antwort den bereits erneuerten Token', async () => {
    seedSession()
    const late401 = deferred<Response>()
    let initial = 0
    const requests = mockHttp({
      'GET /api/tasks': ({ headers }) => {
        if (headers.get('Authorization') === 'Bearer renewed') return json([task()])
        return ++initial === 1 ? late401.promise : json({}, 401)
      },
      'POST /api/Auth/refresh': () => json({ newAccessToken: 'renewed' }),
    })
    const first = apiFetch('/tasks')
    await expect(apiFetch('/tasks')).resolves.toHaveLength(1)
    late401.resolve(json({}, 401))
    await expect(first).resolves.toHaveLength(1)
    expect(requests('POST', '/api/Auth/refresh')).toHaveLength(1)
    expect(requests('POST', '/api/Auth/refresh')[0]?.headers.get('X-FocusUp-Request')).toBe('1')
  })

  it('dreht bei einer fehlenden Berechtigung 403 keine Sitzung und versucht nicht erneut', async () => {
    seedSession()
    const requests = mockHttp({ 'GET /api/tasks': () => json({}, 403) })
    await expect(apiFetch('/tasks')).rejects.toMatchObject({
      status: 403,
      message: 'Du hast keine Berechtigung für diese Aktion.',
    })
    expect(requests('GET', '/api/tasks')).toHaveLength(1)
    expect(requests('POST', '/api/Auth/refresh')).toHaveLength(0)
    expect(useAuthStore().token).toBe('old-token')
  })

  it('nimmt eine verspätete Refresh-Antwort nach Logout nicht an', async () => {
    seedSession()
    const rotation = deferred<Response>()
    const requests = mockHttp({
      'POST /api/Auth/refresh': () => rotation.promise,
      'POST /api/Auth/logout': () => noContent(),
    })
    const auth = useAuthStore()
    const refresh = auth.refresh()
    const rejected = refresh.catch((error: unknown) => error)
    await Promise.resolve()
    await Promise.resolve()
    expect(requests('POST', '/api/Auth/refresh')).toHaveLength(1)
    expect(requests('POST', '/api/Auth/refresh')[0]?.headers.get('X-FocusUp-Request')).toBe('1')
    const logout = auth.logout()
    expect(auth.token).toBeNull()
    rotation.resolve(json({ newAccessToken: 'must-not-revive' }))
    expect(await rejected).toMatchObject({ message: 'Die Sitzung wurde beendet.' })
    await logout
    expect(requests('POST', '/api/Auth/logout')).toHaveLength(1)
    expect(requests('POST', '/api/Auth/logout')[0]?.headers.get('X-FocusUp-Request')).toBe('1')
    expect(auth.token).toBeNull()
    expect(localStorage.getItem(SESSION_HINT)).toBeNull()
  })

  it('räumt einen Retry-401 weg, ohne unendlich weiter zu erneuern', async () => {
    seedSession()
    const requests = mockHttp({
      'GET /api/tasks': () => json({}, 401),
      'POST /api/Auth/refresh': () => json({ newAccessToken: 'renewed' }),
      'POST /api/Auth/logout': () => noContent(),
    })
    await expect(apiFetch('/tasks')).rejects.toThrow('Session abgelaufen')
    expect(requests('POST', '/api/Auth/refresh')).toHaveLength(1)
    expect(requests('POST', '/api/Auth/refresh')[0]?.headers.get('X-FocusUp-Request')).toBe('1')
    expect(requests('GET', '/api/tasks')).toHaveLength(2)
    expect(useAuthStore().token).toBeNull()
  })

  it('beendet die lokale Sitzung auch beim Logout in einem anderen Tab', () => {
    seedSession()
    const auth = useAuthStore()
    const version = auth.sessionVersion
    window.dispatchEvent(
      new StorageEvent('storage', { key: SESSION_HINT, oldValue: '1', newValue: null }),
    )
    expect(auth.sessionVersion).toBe(version + 1)
    expect(auth.token).toBeNull()
    expect(auth.user).toBeNull()
  })

  it('akzeptiert keine Sitzungsmarkierung ohne funktionierendes Refresh-Cookie', async () => {
    localStorage.setItem(SESSION_HINT, '1')
    const requests = mockHttp({ 'POST /api/Auth/refresh': () => json({}, 401) })
    await useAuthStore().restoreSession()
    expect(requests('POST', '/api/Auth/refresh')).toHaveLength(1)
    expect(requests('POST', '/api/Auth/refresh')[0]?.headers.get('X-FocusUp-Request')).toBe('1')
    expect(useAuthStore().isAuth).toBe(false)
    expect(localStorage.getItem(SESSION_HINT)).toBeNull()
  })

  it('versucht nach einem fehlgeschlagenen Login keine Token-Erneuerung', async () => {
    const requests = mockHttp({ 'POST /api/Auth/login': () => json({}, 401) })
    await expect(loginApi('NoraTest', 'falsch')).rejects.toMatchObject({
      status: 401,
      message: 'E-Mail-Adresse oder Passwort ist falsch.',
    })
    expect(requests('POST', '/api/Auth/refresh')).toHaveLength(0)
  })

  it('leitet Status und neutrale Meldung statt sensibler Antwortdetails weiter', async () => {
    mockHttp({
      'GET /api/tasks': () => json({ message: 'Interner Stacktrace mit privaten Daten' }, 503),
    })
    await expect(apiFetch('/tasks')).rejects.toMatchObject({
      status: 503,
      message: 'Bitte versuche es später erneut.',
    })
  })

  it('zeigt bei fehlerhaftem erfolgreichen JSON keine Rohdaten an', async () => {
    mockHttp({ 'GET /api/tasks': () => new Response('interne private Daten', { status: 200 }) })
    await expect(apiFetch('/tasks')).rejects.toThrow(
      'Ungültige Serverantwort. Bitte versuche es später erneut.',
    )
  })
})
