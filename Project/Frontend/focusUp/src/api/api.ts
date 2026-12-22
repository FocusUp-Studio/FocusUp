import { useAuthStore } from '@/stores/authStore.ts'

const API_URL = `${import.meta.env.VITE_API_URL}/api`

const AUTH_ENDPOINTS = [
  '/Auth/login',
  '/Auth/register',
  '/Auth/refresh',
  '/Auth/logout',
]

export async function apiFetch<T>(endpoint: string, options?: RequestInit): Promise<T> {
  const authStore = useAuthStore()
  const sessionVersion = authStore.sessionVersion
  function ensureCurrentSession() {
    if (authStore.sessionVersion !== sessionVersion) {
      throw new Error('Die Sitzung wurde beendet.')
    }
  }

  const isAuthEndpoint = AUTH_ENDPOINTS.includes(endpoint)

  let res = await fetch(`${API_URL}${endpoint}`, {
    ...options,
    credentials: 'include',
    headers: {
      'Content-Type': 'application/json',
      ...options?.headers,
      ...(authStore.token && !isAuthEndpoint
        ? { Authorization: `Bearer ${authStore.token}` } : {}),
    },
  })

  ensureCurrentSession()

  if ((res.status === 401 || res.status === 403) && !isAuthEndpoint) {
    try {
      await authStore.refresh()
      ensureCurrentSession()

      res = await fetch(`${API_URL}${endpoint}`, {
        ...options,
        credentials: 'include',
        headers: {
          'Content-Type': 'application/json',
          ...options?.headers,
          ...(authStore.token
            ? { Authorization: `Bearer ${authStore.token}` }
            : {}),
        },
      })
    } catch {
      if (authStore.sessionVersion === sessionVersion) await authStore.logout()
      throw new Error('Session abgelaufen. Bitte erneut einloggen.')
    }
  }

  ensureCurrentSession()

  if (!res.ok) {
    const text = await res.text()
    throw new Error(`ERROR: ${res.status}: ${text}`)
  }

  const body = await res.text()
  ensureCurrentSession()
  return body.trim() ? (JSON.parse(body) as T) : (undefined as T)
}
