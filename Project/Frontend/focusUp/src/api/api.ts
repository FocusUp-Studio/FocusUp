import { useAuthStore } from '@/stores/authStore.ts'
import { ApiClientError, ApiHttpError } from '@/utils/apiError'

const API_URL = `${import.meta.env.VITE_API_URL ?? ''}/api`

const AUTH_ENDPOINTS = [
  '/Auth/login',
  '/Auth/register',
  '/Auth/refresh',
  '/Auth/logout',
  '/Auth/forgot-password',
  '/Auth/reset-password',
]

export async function apiFetch<T>(endpoint: string, options?: RequestInit): Promise<T> {
  const authStore = useAuthStore()
  const sessionVersion = authStore.sessionVersion
  function ensureCurrentSession() {
    if (authStore.sessionVersion !== sessionVersion) {
      throw new ApiClientError('Die Sitzung wurde beendet.')
    }
  }

  const isAuthEndpoint = AUTH_ENDPOINTS.includes(endpoint)
  function send(token: string | null) {
    const headers = new Headers(options?.headers)
    headers.set('Content-Type', 'application/json')
    if (['/Auth/login', '/Auth/refresh', '/Auth/logout'].includes(endpoint)) {
      headers.set('X-FocusUp-Request', '1')
    }
    // Never send stale credentials supplied by an individual API wrapper.
    headers.delete('Authorization')
    if (!isAuthEndpoint && token) headers.set('Authorization', `Bearer ${token}`)

    return fetch(`${API_URL}${endpoint}`, {
      ...options,
      credentials: 'include',
      headers,
    }).catch(() => {
      throw new ApiClientError('Keine Verbindung zum Server möglich.')
    })
  }

  const sentToken = authStore.token
  let res = await send(sentToken)
  ensureCurrentSession()

  // 403 means denied, not expired credentials. Retry 401 at most once.
  if (res.status === 401 && !isAuthEndpoint && sentToken !== null) {
    try {
      // A delayed 401 for an older token may arrive after another request refreshed it.
      if (authStore.token === sentToken) await authStore.refresh()
      ensureCurrentSession()
      if (!authStore.token) throw new ApiClientError('Die Sitzung wurde beendet.')
      res = await send(authStore.token)
    } catch {
      if (authStore.sessionVersion === sessionVersion) await authStore.logout()
      throw new ApiClientError('Session abgelaufen. Bitte erneut einloggen.')
    }
    ensureCurrentSession()
    if (res.status === 401) {
      await authStore.logout()
      throw new ApiClientError('Session abgelaufen. Bitte erneut einloggen.')
    }
  }

  ensureCurrentSession()
  // Never surface server response bodies (or parse errors containing them) in
  // UI errors or console logs. Status and fixed client-side wording suffice.
  if (!res.ok) throw new ApiHttpError(res.status, endpoint)

  let body: string
  try {
    body = await res.text()
  } catch {
    throw new ApiClientError('Keine Verbindung zum Server möglich.')
  }
  ensureCurrentSession()
  try {
    return body.trim() ? (JSON.parse(body) as T) : (undefined as T)
  } catch {
    throw new ApiClientError('Ungültige Serverantwort. Bitte versuche es später erneut.')
  }
}
