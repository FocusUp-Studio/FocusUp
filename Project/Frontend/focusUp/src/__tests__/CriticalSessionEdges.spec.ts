import { flushPromises, mount } from '@vue/test-utils'
import { getActivePinia } from 'pinia'
import { describe, expect, it, vi } from 'vitest'
import { apiFetch } from '@/api/api'
import { getBadgeByIdApi, getBadgeImgByIdApi } from '@/api/badge.api'
import NavAuth from '@/components/layout/NavAuth.vue'
import router from '@/router'
import { SESSION_HINT, useAuthStore } from '@/stores/authStore'
import { useBadgeStore } from '@/stores/badgeStore'
import { useTaskStore } from '@/stores/taskStore'
import { deferred } from './integrationSupport'
import { badge, json, mockHttp, noContent, task, user } from './testSupport'

function seedSession() {
  localStorage.setItem(SESSION_HINT, '1')
  const auth = useAuthStore()
  auth.$patch({ token: 'fixture-token', user })
  return auth
}

describe('Critical session and request boundaries', () => {
  it('discards a legacy browser bearer before using a valid cookie to restore', async () => {
    localStorage.setItem('token', 'obsolete-bearer')
    const requests = mockHttp({
      'POST /api/Auth/refresh': () => json({ newAccessToken: 'fresh-token' }),
    })
    const auth = useAuthStore()

    expect(auth.token).toBeNull()
    expect(localStorage.getItem('token')).toBeNull()
    await auth.restoreSession()

    expect(auth.token).toBe('fresh-token')
    expect(requests('POST', '/api/Auth/refresh')[0]?.headers.get('Authorization')).toBeNull()
    expect(localStorage.getItem('token')).toBeNull()
  })

  it('works in memory when the browser blocks all local storage operations', async () => {
    const deny = () => {
      throw new DOMException('Blocked', 'SecurityError')
    }
    vi.spyOn(Storage.prototype, 'getItem').mockImplementation(deny)
    vi.spyOn(Storage.prototype, 'setItem').mockImplementation(deny)
    vi.spyOn(Storage.prototype, 'removeItem').mockImplementation(deny)
    const requests = mockHttp({
      'POST /api/Auth/login': () => json({ token: 'session-in-memory' }),
      'POST /api/Auth/logout': () => noContent(),
    })

    const auth = useAuthStore()
    await auth.login('NoraTest', 'fixture-input')
    expect(auth.token).toBe('session-in-memory')
    expect(auth.error).toBeNull()
    await auth.logout()
    expect(auth.token).toBeNull()
    expect(requests('POST', '/api/Auth/logout')).toHaveLength(1)
  })

  it('does not accept a successful HTTP login without a token', async () => {
    mockHttp({ 'POST /api/Auth/login': () => json({}) })
    const auth = useAuthStore()
    await auth.login('NoraTest', 'fixture-input')
    expect(auth.token).toBeNull()
    expect(auth.loading).toBe(false)
    expect(auth.error).toContain('Bitte versuche es später erneut.')
  })

  it('serializes two simultaneous login attempts and discards the stale one', async () => {
    const firstReply = deferred<Response>()
    const requests = mockHttp({
      'POST /api/Auth/login': ({ body }) =>
        (body as { UsernameOrEmail: string }).UsernameOrEmail === 'first'
          ? firstReply.promise
          : json({ token: 'newest-token' }),
    })
    const auth = useAuthStore()
    const first = auth.login('first', 'fixture-input')
    await Promise.resolve()
    expect(requests('POST', '/api/Auth/login')).toHaveLength(1)
    const second = auth.login('second', 'fixture-input')
    await Promise.resolve()
    expect(auth.token).toBeNull()
    firstReply.resolve(json({ token: 'stale-token' }))
    await Promise.all([first, second])
    expect(auth.token).toBe('newest-token')
    expect(auth.error).toBeNull()
    expect(requests('POST', '/api/Auth/login')).toHaveLength(2)
  })

  it('does not automatically sign in after a registration response from an abandoned session', async () => {
    const response = deferred<Response>()
    const requests = mockHttp({
      'POST /api/Auth/register': () => response.promise,
    })
    const auth = useAuthStore()
    const registration = auth.register('NoraTest', 'nora@example.test', 'fixture-input')
    window.dispatchEvent(new StorageEvent('storage', { key: SESSION_HINT, newValue: null }))
    response.resolve(json(7, 201))
    await registration

    expect(auth.token).toBeNull()
    expect(auth.loading).toBe(false)
    expect(auth.error).toBeNull()
    expect(requests('POST', '/api/Auth/login')).toHaveLength(0)
  })

  it('does not read or delete an account without a local session', async () => {
    const requests = mockHttp()
    const auth = useAuthStore()
    await auth.me()
    expect(await auth.deleteUser()).toBe(false)
    expect(requests('GET', '/api/Auth/me')).toHaveLength(0)
    expect(requests('DELETE', '/api/Auth/me')).toHaveLength(0)
  })

  it('clears account caches on a failed identity lookup but not on a denied deletion', async () => {
    const auth = seedSession()
    useTaskStore().$patch({ allTasksData: [task()] })
    mockHttp({
      'DELETE /api/Auth/me': () => json({}, 403),
      'GET /api/Auth/me': () => json({}, 403),
    })
    expect(await auth.deleteUser()).toBe(false)
    expect(auth.token).toBe('fixture-token')
    expect(useTaskStore().allTasksData).toHaveLength(1)

    await auth.me()
    expect(auth.token).toBeNull()
    expect(auth.user).toBeNull()
    expect(useTaskStore().allTasksData).toBeNull()
    expect(localStorage.getItem(SESSION_HINT)).toBeNull()
  })

  it('keeps a server failure during logout from restoring local privileges', async () => {
    const auth = seedSession()
    const requests = mockHttp({ 'POST /api/Auth/logout': () => json({}, 503) })
    await auth.logout()

    expect(auth.token).toBeNull()
    expect(auth.user).toBeNull()
    expect(auth.error).toContain('Bitte versuche es später erneut.')
    expect(requests('POST', '/api/Auth/logout')).toHaveLength(1)
  })

  it('shares a pending session restoration and uses the browser lock when available', async () => {
    localStorage.setItem(SESSION_HINT, '1')
    const lock = vi.fn(async (_name: string, action: () => Promise<unknown>) => action())
    const existingLocks = Object.getOwnPropertyDescriptor(navigator, 'locks')
    Object.defineProperty(navigator, 'locks', { configurable: true, value: { request: lock } })
    try {
      const reply = deferred<Response>()
      const requests = mockHttp({ 'POST /api/Auth/refresh': () => reply.promise })
      const auth = useAuthStore()
      const one = auth.restoreSession()
      const two = auth.restoreSession()
      await Promise.resolve()
      reply.resolve(json({ newAccessToken: 'restored' }))
      await Promise.all([one, two])
      expect(lock).toHaveBeenCalledTimes(1)
      expect(lock.mock.calls[0]?.[0]).toBe('focusup-auth-cookie')
      expect(requests('POST', '/api/Auth/refresh')).toHaveLength(1)
      expect(auth.token).toBe('restored')
    } finally {
      if (existingLocks) Object.defineProperty(navigator, 'locks', existingLocks)
      else Reflect.deleteProperty(navigator, 'locks')
    }
  })

  it('rejects a successful refresh without a replacement token', async () => {
    const auth = seedSession()
    mockHttp({
      'POST /api/Auth/refresh': () => json({}),
      'POST /api/Auth/logout': () => noContent(),
    })
    await expect(auth.refresh()).rejects.toThrow('Ungültige Antwort bei der Token-Erneuerung.')
    expect(auth.token).toBeNull()
    expect(auth.error).toContain('Bitte versuche es später erneut.')
  })

  it('never forwards an individually supplied stale authorization header', async () => {
    seedSession()
    const requests = mockHttp({ 'GET /api/tasks': () => json([]) })
    await apiFetch('/tasks', { headers: { Authorization: 'Bearer pretend-other-session' } })
    expect(requests('GET', '/api/tasks')[0]?.headers.get('Authorization')).toBe(
      'Bearer fixture-token',
    )
  })

  it('does not expose server exception text on a network failure', async () => {
    vi.stubGlobal('fetch', vi.fn().mockRejectedValue(new Error('internal network detail')))
    await expect(apiFetch('/tasks')).rejects.toThrow('Keine Verbindung zum Server möglich.')
  })
})

describe('Badge retrieval and authenticated navigation', () => {
  it('handles locked badge data and privileged badge lookup through the authenticated API', async () => {
    seedSession()
    const example = badge(20, 'Test badge')
    const requests = mockHttp({
      'GET /api/badges/20': () => json(example),
      'GET /api/badges/locked': () => json([example]),
    })
    await expect(getBadgeByIdApi(20)).resolves.toMatchObject({ id: 20 })
    const store = useBadgeStore()
    await store.badgeLocked()
    expect(store.badgeLockedData).toHaveLength(1)
    expect(store.loading).toBe(false)
    expect(requests('GET', '/api/badges/20')[0]?.headers.get('Authorization')).toBe(
      'Bearer fixture-token',
    )
  })

  it('keeps badge retrieval failures neutral and does not attach credentials to SVGs', async () => {
    seedSession()
    const requests = mockHttp({
      'GET /api/badges': () => json({}, 503),
      'GET /api/badges/unlocked': () => json({}, 403),
      'GET /api/badges/locked': () => json({}, 503),
      'GET /uploads/badges/test_badge.svg': () => json({}, 404),
    })
    const store = useBadgeStore()
    await store.allBadges()
    expect(store.badgeData).toBeNull()
    expect(store.loading).toBe(false)
    await store.badgeUnlocked()
    expect(store.badgeUnlockedData).toBeNull()
    expect(store.error).toContain('keine Berechtigung')
    await store.badgeLocked()
    expect(store.badgeLockedData).toBeNull()
    expect(store.loading).toBe(false)
    await expect(store.badgeImgById('Test badge')).resolves.toBeUndefined()
    expect(requests('GET', '/uploads/badges/test_badge.svg')[0]?.credentials).toBe('omit')
    expect(
      requests('GET', '/uploads/badges/test_badge.svg')[0]?.headers.get('Authorization'),
    ).toBeNull()
  })

  it('normalizes rejected SVG requests instead of surfacing their network error', async () => {
    vi.stubGlobal('fetch', vi.fn().mockRejectedValue(new Error('internal network detail')))
    await expect(getBadgeImgByIdApi('test_badge')).rejects.toThrow(
      'Die Badge-Grafik konnte nicht geladen werden.',
    )
  })

  it('opens and closes the mobile navigation on real route links', async () => {
    seedSession()
    mockHttp({ 'GET /api/Auth/me': () => json(user) })
    const navigation = mount(NavAuth, { global: { plugins: [getActivePinia()!, router] } })
    await flushPromises()
    expect(navigation.text()).toContain('No')
    const menuToggle = navigation.get('button')
    for (const [name, path] of [
      ['Dashboard', '/dashboard'],
      ['Tasks', '/tasks'],
      ['Stats', '/stats'],
      ['Profil', '/profile'],
    ] as const) {
      await menuToggle.trigger('click')
      const link = navigation
        .findAll('a.mobile-link')
        .find((candidate) => candidate.text() === name)
      expect(link).toBeDefined()
      await link!.trigger('click')
      await flushPromises()
      expect(router.currentRoute.value.path).toBe(path)
      expect(navigation.find('a.mobile-link').exists()).toBe(false)
    }
  })
})
