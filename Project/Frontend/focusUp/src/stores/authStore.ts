import { defineStore } from 'pinia'
import { useTaskStore } from '@/stores/taskStore'
import { useCategoryStore } from '@/stores/categoryStore'
import { useStatsStore } from '@/stores/statsStore'
import { useBadgeStore } from '@/stores/badgeStore'
import {
  deleteUserApi,
  ForgotPasswordApi,
  loginApi,
  logoutApi,
  meApi,
  RefreshApi,
  registerApi,
  ResetPasswordApi,
} from '@/api/auth.api.ts'
import { computed, onScopeDispose, ref } from 'vue'
import type { User } from '@/types/user.ts'
import { getUserError } from '@/utils/userError.ts'
import type { ResetPasswordRequest } from '@/types/resetPasswordRequest.ts'
import type { ForgotPasswortRequest } from '@/types/forgotPasswortRequest.ts'

// A hint, not an authentication decision: only the HttpOnly refresh cookie can
// re-establish a session. Never persist a bearer token in browser storage.
export const SESSION_HINT = 'focusup-session'

function readHint(key: string): string | null {
  try {
    return localStorage.getItem(key)
  } catch {
    return null
  }
}

function writeHint(key: string, value: string | null) {
  try {
    if (value === null) localStorage.removeItem(key)
    else localStorage.setItem(key, value)
  } catch {
    // Blocking storage must not prevent an in-memory session.
  }
}

export const useAuthStore = defineStore('auth', () => {
  const loading = ref<boolean>(false)
  const userData = ref<User | null>(null)
  const error = ref<string | null>(null)
  const token = ref<string | null>(null)
  const sessionVersion = ref(0)
  const isAuth = computed(() => !!token.value)

  // Existing installations upgrade from localStorage bearer authentication.
  // The old credential is discarded, never trusted or sent back to the API.
  const hadLegacyToken = readHint('token') !== null
  writeHint('token', null)
  if (hadLegacyToken && readHint(SESSION_HINT) === null) writeHint(SESSION_HINT, '1')

  let cookieQueue: Promise<void> = Promise.resolve()
  let pendingRefresh: { version: number; promise: Promise<void> } | undefined
  let initialRestoreAttempted = false

  // Cookie-rotating operations need serialization: a late refresh response
  // must not replace the cookie of a subsequent logout or login. Web Locks
  // also coordinates same-origin tabs on supported secure browser contexts.
  function cookieOperation<T>(action: () => Promise<T>): Promise<T> {
    const result = cookieQueue.then(() =>
      navigator.locks ? navigator.locks.request('focusup-auth-cookie', action) : action(),
    )
    cookieQueue = result.then(
      () => undefined,
      () => undefined,
    )
    return result
  }

  function clearSession(forgetHint = true) {
    sessionVersion.value++
    const userId = userData.value?.id
    if (userId !== undefined) writeHint(`checkedTasks_${userId}`, null)
    useTaskStore().$patch({ allTasksData: null, loading: false, error: null })
    useCategoryStore().$patch({ categoriesData: null, loading: false, error: null })
    useStatsStore().$patch({
      dashboardData: null,
      statsData: null,
      productivityData: null,
      loading: false,
      error: null,
    })
    useBadgeStore().$patch({
      badgeData: null,
      badgeUnlockedData: null,
      badgeLockedData: null,
      loading: false,
      error: null,
    })
    userData.value = null
    token.value = null
    loading.value = false
    writeHint('token', null)
    if (forgetHint) writeHint(SESSION_HINT, null)
  }

  function onStorage(event: StorageEvent) {
    if ((event.key === SESSION_HINT || event.key === null) && event.newValue === null) {
      clearSession(false)
    }
  }
  globalThis.addEventListener('storage', onStorage)
  onScopeDispose(() => globalThis.removeEventListener('storage', onStorage))

  async function login(usernameOrEmail: string, password: string) {
    clearSession()
    initialRestoreAttempted = true
    const version = sessionVersion.value
    loading.value = true
    error.value = null

    try {
      await cookieOperation(async () => {
        if (version !== sessionVersion.value) return
        const data = await loginApi(usernameOrEmail, password)
        if (version !== sessionVersion.value) return
        if (!data?.token) throw new Error('Ungültige Anmeldeantwort.')
        token.value = data.token
        writeHint(SESSION_HINT, '1')
      })
    } catch (e) {
      if (version === sessionVersion.value) error.value = getUserError(e)
    } finally {
      if (version === sessionVersion.value) loading.value = false
    }
  }

  async function register(username: string, email: string, password: string) {
    loading.value = true
    error.value = null
    const version = sessionVersion.value

    try {
      const result = await registerApi(username, email, password)
      if (version !== sessionVersion.value) return
      await login(username, password)
      return result
    } catch (e) {
      if (version === sessionVersion.value) error.value = getUserError(e)
    } finally {
      if (version === sessionVersion.value) loading.value = false
    }
  }

  async function me() {
    const version = sessionVersion.value
    if (token.value === null) return
    loading.value = true
    error.value = null

    try {
      const user = await meApi()
      if (version !== sessionVersion.value) return
      userData.value = user
    } catch (e) {
      if (version !== sessionVersion.value) return
      clearSession()
      error.value = getUserError(e)
    } finally {
      if (version === sessionVersion.value) loading.value = false
    }
  }

  async function deleteUser() {
    if (!token.value) return false
    const version = sessionVersion.value

    error.value = null
    try {
      await deleteUserApi()
      if (version !== sessionVersion.value) return false
      clearSession()
      return true
    } catch (e) {
      if (version === sessionVersion.value) error.value = getUserError(e)
      return false
    }
  }

  async function logout() {
    // Clear access immediately, even if revoking the cookie takes time.
    clearSession()
    initialRestoreAttempted = true
    const version = sessionVersion.value
    try {
      await cookieOperation(logoutApi)
    } catch (e) {
      if (version === sessionVersion.value) error.value = getUserError(e)
    }
  }

  function refresh(): Promise<void> {
    const version = sessionVersion.value
    if (pendingRefresh?.version === version) return pendingRefresh.promise

    const hadSession = token.value !== null
    const promise = cookieOperation(async () => {
      if (version !== sessionVersion.value) throw new Error('Die Sitzung wurde beendet.')
      const res = await RefreshApi()
      if (version !== sessionVersion.value) throw new Error('Die Sitzung wurde beendet.')
      if (!res?.newAccessToken) throw new Error('Ungültige Antwort bei der Token-Erneuerung.')
      token.value = res.newAccessToken
      writeHint(SESSION_HINT, '1')
    })
      .catch(async (e: unknown) => {
        if (version !== sessionVersion.value) throw e
        if (hadSession) await logout()
        else clearSession()
        error.value = getUserError(e)
        throw e
      })
      .finally(() => {
        if (pendingRefresh?.promise === promise) pendingRefresh = undefined
      })
    pendingRefresh = { version, promise }
    return promise
  }

  async function restoreSession() {
    if (token.value !== null) return
    if (pendingRefresh?.version === sessionVersion.value) {
      await pendingRefresh.promise.catch(() => undefined)
      return
    }
    if (initialRestoreAttempted || readHint(SESSION_HINT) !== '1') return
    initialRestoreAttempted = true
    await refresh().catch(() => undefined)
  }

  async function forgotPassword(forgotPasswort: ForgotPasswortRequest) {
    try {
      return await ForgotPasswordApi(forgotPasswort)
    } catch (e) {
      error.value = getUserError(e)
      throw e
    }
  }

  async function resetPassword(resetRequest: ResetPasswordRequest) {
    try {
      const result = await ResetPasswordApi(resetRequest)
      // Password reset revokes server sessions; discard the local bearer too.
      clearSession()
      return result
    } catch (e) {
      error.value = getUserError(e)
      throw e
    }
  }

  return {
    sessionVersion,
    token,
    loading,
    error,
    login,
    me,
    user: userData,
    isAuth,
    register,
    logout,
    deleteUser,
    refresh,
    restoreSession,
    forgotPassword,
    resetPassword,
  }
})
