import { defineStore } from 'pinia'
import { useTaskStore } from '@/stores/taskStore'
import { useCategoryStore } from '@/stores/categoryStore'
import { useStatsStore } from '@/stores/statsStore'
import { useBadgeStore } from '@/stores/badgeStore'
import { deleteUserApi, ForgotPasswordApi, loginApi, logoutApi, meApi, RefreshApi, registerApi, ResetPasswordApi } from '@/api/auth.api.ts'
import { computed, ref } from 'vue'
import type { User } from '@/types/user.ts'
import { getUserError } from '@/utils/userError.ts'
import type { ResetPasswordRequest } from '@/types/resetPasswordRequest.ts'
import type { ForgotPasswortRequest } from '@/types/forgotPasswortRequest.ts'

export const useAuthStore = defineStore('auth', () => {
  const loading = ref<boolean>(false)
  const userData = ref<User | null>(null)
  const error = ref<string | null>(null)
  const token = ref<string | null>(localStorage.getItem('token'))

  const sessionVersion = ref(0)

  const isAuth = computed(() => !!token.value)

  async function login(usernameOrEmail: string, password: string) {
    loading.value = true
    error.value = null

    try{
      const data = await loginApi(usernameOrEmail, password)
      token.value = data.token
      localStorage.setItem('token', token.value ?? '')
    }catch(e){
      error.value = getUserError(e)
    } finally {
      loading.value = false
    }
  }

  async function register(username: string, email: string, password: string) {
    loading.value = true
    error.value = null

    try{
      return await registerApi(username, email, password)
    }catch(e){
      error.value = getUserError(e)
    } finally {
      if(!error.value){
        await login(username, password)
      }
    }
  }

  async function me() {
    const version = sessionVersion.value
    if(token.value == null) {
      return
    }
    loading.value = true
    error.value = null

    try{
      const user = await meApi(token.value)
      if (version !== sessionVersion.value) return
      userData.value = user
    }catch(e){
      if (version !== sessionVersion.value) return
      clearSession()
      error.value = e instanceof Error ? e.message : 'Unable to get user informations'
    }finally {
      loading.value = false
    }
  }

  async function deleteUser() {
    if (!token.value) return false

    error.value = null
    try {
      await deleteUserApi(token.value)
      clearSession()
      return true
    } catch (e) {
      error.value = e instanceof Error ? e.message : 'Unable to delete user'
      return false
    }
  }

  function clearSession() {
    sessionVersion.value++
    useTaskStore().$patch({ allTasksData: null, loading: false, error: null })
    useCategoryStore().$patch({ categoriesData: null, loading: false, error: null })
    useStatsStore().$patch({ dashboardData: null, statsData: null, productivityData: null, loading: false, error: null })
    useBadgeStore().$patch({ badgeData: null, badgeUnlockedData: null, badgeLockedData: null, loading: false, error: null })
    userData.value = null
    token.value = null
    localStorage.removeItem('token')
  }

  async function logout(){
    if(token.value == null) {
      return
    }

    try {
      if(token.value)
        await logoutApi(token.value)
    }catch(e){
      error.value = e instanceof Error ? e.message : 'Unable to logout'
    }finally {
      clearSession()
    }
  }

  async function refresh(){
    const version = sessionVersion.value
    try {
      const res = await RefreshApi()
      if (version !== sessionVersion.value) throw new Error('Die Sitzung wurde beendet.')
      if (!res?.newAccessToken) throw new Error('Ungültige Antwort bei der Token-Erneuerung.')
      token.value = res.newAccessToken
      localStorage.setItem('token', token.value ?? '')
    }catch (e){
      if (version !== sessionVersion.value) throw e
      await logout()
      error.value = e instanceof Error ? e.message : 'Unable to refresh'

      throw e
    }
  }

  async function forgotPassword(forgotPasswort: ForgotPasswortRequest){
    try{
      return await ForgotPasswordApi(forgotPasswort)
    }catch (e){
      error.value = e instanceof Error ? e.message : 'Unable to send forgotPassword api'
      throw e
    }
  }

  async function resetPassword(resetRequest: ResetPasswordRequest){
    try{
      return await ResetPasswordApi(resetRequest)
    }catch (e){
      error.value = e instanceof Error ? e.message : 'Unable to reset password'
      throw e
    }
  }

  return { sessionVersion, token, loading, error, login, me, user: userData, isAuth, register, logout, deleteUser, refresh, forgotPassword, resetPassword}
});
