import { useAuthStore } from '@/stores/authStore.ts'
import { ApiClientError, ApiHttpError } from '@/utils/apiError'

const API_URL = `${import.meta.env.VITE_API_URL ?? ''}/api`
const AUTH_ENDPOINTS = new Set([
  '/Auth/login',
  '/Auth/register',
  '/Auth/refresh',
  '/Auth/logout',
  '/Auth/forgot-password',
  '/Auth/reset-password',
])
const COOKIE_ENDPOINTS = new Set(['/Auth/login', '/Auth/refresh', '/Auth/logout'])

type AuthStore = ReturnType<typeof useAuthStore>
type SendRequest = (token: string | null) => Promise<Response>

function createSender(endpoint: string, options?: RequestInit): SendRequest {
  return (token) => {
    const headers = new Headers(options?.headers)
    headers.set('Content-Type', 'application/json')
    if (COOKIE_ENDPOINTS.has(endpoint)) headers.set('X-FocusUp-Request', '1')

    // Never send stale credentials supplied by an individual API wrapper.
    headers.delete('Authorization')
    if (!AUTH_ENDPOINTS.has(endpoint) && token) headers.set('Authorization', `Bearer ${token}`)

    return fetch(`${API_URL}${endpoint}`, {
      ...options,
      credentials: 'include',
      headers,
    }).catch(() => {
      throw new ApiClientError('Keine Verbindung zum Server möglich.')
    })
  }
}

function requireCurrentSession(auth: AuthStore, version: number) {
  if (auth.sessionVersion !== version) throw new ApiClientError('Die Sitzung wurde beendet.')
}

async function retryUnauthorized(
  auth: AuthStore,
  version: number,
  sentToken: string,
  send: SendRequest,
): Promise<Response> {
  let response: Response
  try {
    // A delayed 401 for an older token may arrive after another request refreshed it.
    if (auth.token === sentToken) await auth.refresh()
    requireCurrentSession(auth, version)
    if (!auth.token) throw new ApiClientError('Die Sitzung wurde beendet.')
    response = await send(auth.token)
  } catch {
    if (auth.sessionVersion === version) await auth.logout()
    throw new ApiClientError('Session abgelaufen. Bitte erneut einloggen.')
  }
  requireCurrentSession(auth, version)
  if (response.status === 401) {
    await auth.logout()
    throw new ApiClientError('Session abgelaufen. Bitte erneut einloggen.')
  }
  return response
}

async function readResponse<T>(
  response: Response,
  endpoint: string,
  auth: AuthStore,
  version: number,
): Promise<T> {
  requireCurrentSession(auth, version)
  // Never surface server response bodies (or parse errors containing them) in
  // UI errors or console logs. Status and fixed client-side wording suffice.
  if (!response.ok) throw new ApiHttpError(response.status, endpoint)

  let body: string
  try {
    body = await response.text()
  } catch {
    throw new ApiClientError('Keine Verbindung zum Server möglich.')
  }
  requireCurrentSession(auth, version)
  try {
    return body.trim() ? (JSON.parse(body) as T) : (undefined as T)
  } catch {
    throw new ApiClientError('Ungültige Serverantwort. Bitte versuche es später erneut.')
  }
}

export async function apiFetch<T>(endpoint: string, options?: RequestInit): Promise<T> {
  const auth = useAuthStore()
  const version = auth.sessionVersion
  const send = createSender(endpoint, options)
  const token = auth.token
  let response = await send(token)
  requireCurrentSession(auth, version)

  // 403 means denied, not expired credentials. Retry 401 at most once.
  if (response.status === 401 && !AUTH_ENDPOINTS.has(endpoint) && token !== null) {
    response = await retryUnauthorized(auth, version, token, send)
  }

  return readResponse<T>(response, endpoint, auth, version)
}
