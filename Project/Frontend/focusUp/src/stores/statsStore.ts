import { useAuthStore } from '@/stores/authStore'
import { defineStore} from 'pinia'
import { dashboardApi, getProductivityApi, getStatsApi } from '@/api/stats.api.ts'
import { ref } from 'vue'
import type { Dashboard } from '@/types/dashboard.ts'
import type { Stats } from '@/types/stats.ts'
import type { Productivity } from '@/types/productivity.ts'
import { useTaskStore } from '@/stores/taskStore.ts'

export const useStatsStore = defineStore('stats', () => {
  const loading = ref<boolean>(false)
  const error = ref<string | null>(null)
  const dashboardData = ref<Dashboard | null>(null);
  const statsData = ref<Stats | null>(null);
  const productivityData = ref<Productivity[] | null>(null);

  const taskStore = useTaskStore();

  async function dashboard(taskLimit: string) {
    const version = useAuthStore().sessionVersion
    loading.value = true
    error.value = null

    try{
      const data = await dashboardApi(taskLimit)

      const mapped = {
        ...data,
        lastCompletedTasks: await Promise.all(
          data.lastCompletedTasks.map(async (t) => {
            const task = await taskStore.getTaskById(t.taskId)

            return{
              ...t,
              createdAt: new Date(t.createdAt),
              title: task?.title ?? '',
            }
          }),
        )
      }
      if (version !== useAuthStore().sessionVersion) return
      dashboardData.value = mapped

    }catch(e){
      error.value = e instanceof Error ? e.message : 'Unable to fetch dashboard'
    } finally {
      loading.value = false
    }
  }

  async function stats(rangeInDay?: number, from?: Date, to?: Date){
    loading.value = true
    error.value = null

    try{
      statsData.value = await getStatsApi(rangeInDay, from, to)
    }catch(e){
      error.value = e instanceof Error ? e.message : 'Unable to fetch stats'
    } finally {
      loading.value = false
    }
  }

  let productivityRequest = 0

  async function productivity(rangeInDay?: number, from?: Date, to?: Date ){
    const request = ++productivityRequest
    loading.value = true
    error.value = null

    try{
      const data = await getProductivityApi(rangeInDay, from, to)

      const mapped = data.map(t => ({
        ...t,
        // The API date identifies a calendar day, independent of the browser time zone.
        date: new Date(`${t.date.slice(0, 10)}T00:00:00`)
      }))
      if (request === productivityRequest) productivityData.value = mapped
      return mapped

    }catch(e){
      if (request === productivityRequest) {
        error.value = e instanceof Error ? e.message : 'Unable to fetch stats'
      }
      return null
    } finally {
      if (request === productivityRequest) loading.value = false
    }
  }

  return {loading, error, dashboard, dashboardData, stats, productivity, statsData, productivityData}
})
