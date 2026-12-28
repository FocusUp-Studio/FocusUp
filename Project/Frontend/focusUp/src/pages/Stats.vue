<script lang="ts" setup>
import NavAuth from '@/components/layout/NavAuth.vue'
import GreetingsSection from '@/components/ui/GreetingsSection.vue'
import StatsCard from '@/components/ui/StatsCard.vue'
import Tag from '@/components/ui/Tag.vue'
import type { Stats } from '@/types/stats.ts'
import VChart from 'vue-echarts'
import { computed, onBeforeUnmount, onMounted, ref, watchEffect } from 'vue'
import { color, use } from 'echarts/core'
import { CanvasRenderer } from 'echarts/renderers'
import { LineChart, BarChart, PieChart, HeatmapChart } from 'echarts/charts'
import {
  GridComponent,
  TooltipComponent,
  LegendComponent,
  VisualMapComponent,
  TitleComponent,
  type TooltipComponentOption,
} from 'echarts/components'
import { LegacyGridContainLabel } from 'echarts/features'
import { useTaskStore } from '@/stores/taskStore.ts'
import { useStatsStore } from '@/stores/statsStore.ts'
import { formatTime, GetTimeFromNow } from '@/utils/date.ts'
import { useCategoryStore } from '@/stores/categoryStore.ts'
import type { Productivity } from '@/types/productivity.ts'
import InsightCardList from '@/components/ui/InsightCardList.vue'
import { applyUIMode } from '@/utils/modeUI.ts'
import Loading from '@/components/ui/Loading.vue'
import { activityHeatmapDays, buildActivityHeatmap } from '@/utils/activityHeatmap'

defineOptions({ name: 'StatsPage' })

use([
  CanvasRenderer,
  LineChart,
  GridComponent,
  TooltipComponent,
  LegendComponent,
  LegacyGridContainLabel,
  BarChart,
  PieChart,
  HeatmapChart,
  VisualMapComponent,
  TitleComponent,
])

// Canvas charts need resolved colors; CSS var() values cannot be used directly.
function readChartColors() {
  const styles = getComputedStyle(document.documentElement)
  const read = (name: string) => styles.getPropertyValue(name).trim()

  return {
    primary: read('--primary-color'),
    secondary: read('--secondary-color'),
    accent: read('--accent-color'),
    warning: read('--warning-color'),
    streak: read('--streak-color'),
    surface: read('--surface-color'),
    text: read('--text-color'),
    muted: read('--text-color-light'),
    border: read('--border-color'),
  }
}

const chartColors = ref(readChartColors())
let themeObserver: MutationObserver | undefined

const chartAppearance = computed(() => ({
  color: [
    chartColors.value.primary,
    chartColors.value.secondary,
    chartColors.value.accent,
    chartColors.value.warning,
    chartColors.value.streak,
  ],
  textStyle: { color: chartColors.value.text },
  tooltip: {
    backgroundColor: chartColors.value.surface,
    borderColor: chartColors.value.border,
    textStyle: { color: chartColors.value.text },
  },
}))

const chartAxis = computed(() => ({
  axisLabel: { color: chartColors.value.muted },
  axisLine: { lineStyle: { color: chartColors.value.border } },
  axisTick: { lineStyle: { color: chartColors.value.border } },
  splitLine: { lineStyle: { color: chartColors.value.border } },
}))

const heatmapColors = computed(() => {
  const stops = [chartColors.value.surface, chartColors.value.primary]
  if (stops.some((stop) => !color.parse(stop))) return []

  return [0, 0.15, 0.4, 0.7, 1].map(
    (level) => color.lerp(level, stops) ?? chartColors.value.primary,
  )
})

onBeforeUnmount(() => themeObserver?.disconnect())

// data
const statsStore = useStatsStore()
const tasksStore = useTaskStore()
const categoryStore = useCategoryStore()
const loadingStatistics = ref(true)

const statsLast14Days = ref<Stats | null>(null)
const statsLast7Days = ref<Stats | null>(null)

const prodInfoInd = ref<Productivity[] | null>(null)
const labels = computed(() => {
  return prodInfoInd.value?.map(
    (t) =>
      `${formatTime(t.date.getDate())}. ${t.date.toLocaleDateString('de-CH', {
        month: 'short',
      })}`,
  )
})
const values = computed(() => {
  return prodInfoInd.value?.map((t) => t.completedTasks)
})

const prodTrend = computed(() => {
  const arr = values.value ?? []

  if (arr.length < 2) return 0

  const last = arr[arr.length - 1]
  const prev = arr[arr.length - 2]

  if (last === undefined || prev === undefined) return 0
  return last - prev
})

const optionProductivity = computed(() => ({
  ...chartAppearance.value,
  xAxis: {
    ...chartAxis.value,
    data: labels.value ?? [],
  },
  grid: {
    left: 20,
    right: 20,
    bottom: 20,
    top: 30,
    containLabel: true,
  },
  yAxis: { ...chartAxis.value },
  series: [
    {
      type: 'bar',
      data: values.value,
      itemStyle: {
        barBorderRadius: 10,
        borderWidth: 1,
        borderType: 'solid',
        color: chartColors.value.primary,
      },
    },
  ],
}))

const totalTasksThisWeek = computed(() => {
  return prodInfoInd.value?.reduce((i, item) => i + item.completedTasks, 0)
})

const taskPerCategory = computed(() => {
  const map = new Map<string, number>()

  for (const task of lastCompletedTasks.value ?? []) {
    const name = task.category?.name ?? 'Keine'
    map.set(name, (map.get(name) ?? 0) + 1)
  }

  return Array.from(map, ([name, value]) => ({
    name,
    value,
  }))
})
const optionDoughnut = computed(() => ({
  ...chartAppearance.value,
  title: {
    text: totalTasksThisWeek.value ?? 0,
    subtext: 'Tasks',
    left: 'center',
    top: 'center',
    textStyle: {
      color: chartColors.value.text,
      fontSize: '28px',
      fontWeight: 'bold',
    },
    subtextStyle: {
      fontSize: '12px',
      color: chartColors.value.muted,
    },
    itemGap: 3,
  },
  grid: {
    left: 20,
    right: 20,
    bottom: 20,
    top: 30,
    containLabel: true,
  },
  series: [
    {
      type: 'pie',
      data: taskPerCategory.value,
      radius: ['50%', '70%'],
      label: { color: chartColors.value.muted },
      labelLine: { lineStyle: { color: chartColors.value.border } },
    },
  ],
}))

const accumulatedXpIncrease = computed(() => {
  let sum = 0
  return (prodInfoInd.value ?? []).map((t) => (sum += t.xpGained))
})
const increaseXpPerDay = computed(() => {
  return (prodInfoInd.value ?? []).map((t) => t.xpGained)
})
const optionLine = computed(() => ({
  ...chartAppearance.value,
  xAxis: {
    ...chartAxis.value,
    data: labels.value ?? [],
  },
  yAxis: [
    {
      ...chartAxis.value,
      type: 'value',
      position: 'left',
      splitLine: {
        show: true,
        lineStyle: { color: chartColors.value.border },
      },
    },
    {
      ...chartAxis.value,
      type: 'value',
      position: 'right',
      splitLine: {
        show: false,
      },
    },
  ],
  grid: {
    left: 20,
    right: 20,
    bottom: 20,
    top: 30,
    containLabel: false,
  },
  series: [
    {
      data: accumulatedXpIncrease.value,
      type: 'line',
      smooth: true,
      lineStyle: {
        color: chartColors.value.secondary,
      },
      itemStyle: {
        color: chartColors.value.secondary,
      },
      yAxisIndex: 0,
    },
    {
      data: increaseXpPerDay.value,
      type: 'line',
      smooth: true,
      lineStyle: {
        color: chartColors.value.primary,
      },
      itemStyle: {
        color: chartColors.value.primary,
      },
      yAxisIndex: 1,
    },
  ],
}))

const heatmapProductivity = ref<Productivity[]>([])
const heatmapFailed = ref(false)
const heatmap = computed(() => buildActivityHeatmap(heatmapProductivity.value, new Date()))
const weekdays = ['Mo', 'Di', 'Mi', 'Do', 'Fr', 'Sa', 'So']
const heatmapDateFormat = new Intl.DateTimeFormat('de-CH', {
  day: '2-digit',
  month: '2-digit',
  year: 'numeric',
  timeZone: 'UTC',
})

const formatHeatmapTooltip: TooltipComponentOption['formatter'] = (params) => {
  if (Array.isArray(params)) return ''

  const cell = heatmap.value.cells[params.dataIndex]
  return cell ? `${heatmapDateFormat.format(cell.date)} · ${cell.value[2]} XP` : ''
}

const optionHeatmap = computed(() => ({
  ...chartAppearance.value,
  tooltip: {
    ...chartAppearance.value.tooltip,
    position: 'top',
    confine: true,
    formatter: formatHeatmapTooltip,
  },
  grid: {
    left: 20,
    right: 20,
    bottom: 20,
    top: 30,
    containLabel: false,
  },
  xAxis: {
    ...chartAxis.value,
    type: 'category',
    data: heatmap.value.weeks,
    splitArea: {
      show: false,
    },
    axisLabel: {
      show: false,
    },
  },
  yAxis: {
    ...chartAxis.value,
    type: 'category',
    data: weekdays,
    inverse: true,
    splitArea: {
      show: false,
    },
  },
  visualMap: {
    min: 0,
    max: heatmap.value.maxXp,
    dimension: 2,
    show: false,
    calculable: true,
    orient: 'horizontal',
    left: 'center',
    bottom: '15%',
    inRange: {
      color: heatmapColors.value,
    },
  },
  series: [
    {
      name: 'Aktivitätsmap',
      type: 'heatmap',
      data: heatmap.value.cells.map(({ value }) => value),
      itemStyle: {
        borderRadius: 4,
        borderWidth: 2,
        borderColor: 'transparent',
      },
      label: {
        show: false,
      },
      emphasis: {
        itemStyle: {
          shadowBlur: 10,
          shadowColor: chartColors.value.border,
        },
      },
    },
  ],
}))

// stats overview
const taskDoneTrend = computed(() => {
  const last14 = statsLast14Days.value?.tasksDone ?? 0
  const last7 = statsLast7Days.value?.tasksDone ?? 0

  const previous7 = last14 - last7

  if (previous7 === 0) return 0

  return Math.round(((last7 - previous7) / previous7) * 100)
})

const totalXpTrend = computed(() => {
  const last14 = statsLast14Days.value?.totalXp ?? 0
  const last7 = statsLast7Days.value?.totalXp ?? 0

  const previous7 = last14 - last7

  if (previous7 === 0) return 0

  return Math.round(((last7 - previous7) / previous7) * 100)
})

const taskPerDayTrend = computed(() => {
  const last14 = (statsLast14Days.value?.tasksDone ?? 0) / 7
  const last7 = (statsLast7Days.value?.tasksDone ?? 0) / 7

  const previous7 = last14 - last7

  if (previous7 === 0) return 0
  return Math.round(previous7)
})

// last completed tasks
const lastCompletedTasks = ref<Awaited<ReturnType<typeof getLastCompletedTasks>>>([])

watchEffect(async () => {
  if (!statsStore.dashboardData) return
  lastCompletedTasks.value = await getLastCompletedTasks()
})

async function getLastCompletedTasks() {
  if (statsStore.dashboardData == null) {
    return []
  }
  return await Promise.all(
    statsStore.dashboardData.lastCompletedTasks.map(async (t) => {
      const task = await tasksStore.getTaskById(t.taskId)

      return {
        ...t,
        task,
        category: task?.categoryId ? await categoryStore.getCategoryById(task.categoryId) : null,
      }
    }),
  )
}

onMounted(async () => {
  applyUIMode()
  chartColors.value = readChartColors()
  themeObserver = new MutationObserver(() => {
    chartColors.value = readChartColors()
  })
  themeObserver.observe(document.documentElement, {
    attributes: true,
    attributeFilter: ['class', 'style'],
  })

  try {
    await statsStore.dashboard('20')
    await getLastCompletedTasks()

    await statsStore.stats(14)
    statsLast14Days.value = statsStore.statsData

    await statsStore.stats(7)
    statsLast7Days.value = statsStore.statsData

    await statsStore.productivity(7)
    prodInfoInd.value = statsStore.productivityData

    await statsStore.productivity(activityHeatmapDays)
    heatmapFailed.value = Boolean(statsStore.error)
    heatmapProductivity.value = heatmapFailed.value ? [] : (statsStore.productivityData ?? [])
  } catch {
    heatmapFailed.value = true
  } finally {
    loadingStatistics.value = false
  }
})
</script>

<template>
  <NavAuth />

  <Loading v-if="loadingStatistics"></Loading>

  <main v-else class="w-full max-w-[80rem] mx-auto px-4 sm:px-6 xl:px-0 py-4">
    <GreetingsSection
      title="Deine Produktivität"
      subtitle="Sehe deine Statistiken ein und untersuche deine Stärken"
    />

    <!--    <section class="flex items-center justify-start h-full gap-3">-->
    <!--      <div-->
    <!--        class="hover:border-[var(&#45;&#45;primary-color)] hover:text-[var(&#45;&#45;primary-color)] transition duration-200 cursor-pointer text-md flex justify-center items-center gap-2 text-[var(&#45;&#45;text-color-light)] border border-gray-300 rounded-lg px-3 py-2"-->
    <!--      >-->
    <!--        <div class="flex justify-center items-center">-->
    <!--          <i class="fa-solid fa-arrow-up-from-bracket"></i>-->
    <!--        </div>-->
    <!--        <span>Export</span>-->
    <!--      </div>-->
    <!--    </section>-->

    <section>
      <span class="subtitle">Übersicht</span>

      <div class="grid grid-cols-1 sm:grid-cols-2 xl:grid-cols-4 gap-4 w-full mt-3">
        <StatsCard
          title="Erledigte Task"
          svg="fa-solid fa-check"
          :card-value="statsStore.dashboardData?.tasksDone ?? 0"
          primary-color="var(--primary-color)"
          secondary-color="var(--primary-color-light)"
        >
          <div
            v-if="taskDoneTrend > 0"
            class="flex justify-center items-center gap-1 text-xs mt-1 text-[var(--accent-color)] bg-[color-mix(in_srgb,var(--accent-color)_12%,var(--surface-color))] rounded-full px-2 py-1 border border-[var(--accent-color)]"
          >
            <div class="flex items-center justify-center">
              <i class="fa-solid fa-arrow-up"></i>
            </div>
            <span>{{ taskDoneTrend }}% vs. letzer Woche</span>
          </div>
          <div
            v-if="taskDoneTrend < 0"
            class="flex justify-center items-center gap-1 text-xs mt-1 text-[var(--error-color)] bg-[color-mix(in_srgb,var(--error-color)_12%,var(--surface-color))] rounded-full px-2 py-1 border border-[var(--error-color)]"
          >
            <div class="flex items-center justify-center">
              <i class="fa-solid fa-arrow-down"></i>
            </div>
            <span>{{ taskDoneTrend }}% vs. letzer Woche</span>
          </div>
          <div v-else class="h-[30px]"></div>
        </StatsCard>

        <StatsCard
          title="Gesamt XP"
          svg="fa-solid fa-bolt"
          :card-value="statsStore.dashboardData?.totalXp ?? 0"
          primary-color="var(--secondary-color)"
          secondary-color="var(--secondary-color-light)"
        >
          <div
            v-if="totalXpTrend > 0"
            class="flex justify-center items-center gap-1 text-xs mt-1 text-[var(--accent-color)] bg-[color-mix(in_srgb,var(--accent-color)_12%,var(--surface-color))] rounded-full px-2 py-1 border border-[var(--accent-color)]"
          >
            <div class="flex items-center justify-center">
              <i class="fa-solid fa-arrow-up"></i>
            </div>
            <span>{{ totalXpTrend }}% vs. letzer Woche</span>
          </div>
          <div
            v-if="totalXpTrend < 0"
            class="flex justify-center items-center gap-1 text-xs mt-1 text-[var(--error-color)] bg-[color-mix(in_srgb,var(--error-color)_12%,var(--surface-color))] rounded-full px-2 py-1 border border-[var(--error-color)]"
          >
            <div class="flex items-center justify-center">
              <i class="fa-solid fa-arrow-down"></i>
            </div>
            <span>{{ totalXpTrend }}% vs. letzer Woche</span>
          </div>
          <div v-else class="h-[30px]"></div>
        </StatsCard>

        <StatsCard
          title="⌀ Tasks pro Tag (letzte 7 Tage)"
          svg="fa-solid fa-chart-line"
          :card-value="Math.round(((statsStore.statsData?.tasksDone ?? 0) / 7) * 10) / 10"
          primary-color="var(--accent-color)"
          secondary-color="color-mix(in srgb, var(--accent-color) 12%, var(--surface-color))"
        >
          <div
            v-if="taskPerDayTrend !== 0"
            class="flex justify-center items-center gap-1 text-xs mt-1 text-[var(--accent-color)] bg-[color-mix(in_srgb,var(--accent-color)_12%,var(--surface-color))] rounded-full px-2 py-1 border border-[var(--accent-color)]"
          >
            <div class="flex items-center justify-center">
              <i class="fa-solid fa-arrow-up"></i>
            </div>
            <span>{{ taskPerDayTrend }}% vs. letzer Woche</span>
          </div>
          <div
            v-if="taskPerDayTrend < 0"
            class="flex justify-center items-center gap-1 text-xs mt-1 text-[var(--error-color)] bg-[color-mix(in_srgb,var(--error-color)_12%,var(--surface-color))] rounded-full px-2 py-1 border border-[var(--error-color)]"
          >
            <div class="flex items-center justify-center">
              <i class="fa-solid fa-arrow-down"></i>
            </div>
            <span>{{ taskPerDayTrend }}% vs. letzer Woche</span>
          </div>
          <div v-else class="h-[30px]"></div>
        </StatsCard>

        <StatsCard
          title="Aktuelle Streak"
          svg="fa-solid fa-meteor"
          :card-value="statsStore.dashboardData?.streakCount ?? 0"
          primary-color="var(--streak-color)"
          secondary-color="color-mix(in srgb, var(--streak-color) 12%, var(--surface-color))"
        >
          <div
            v-if="
              (statsStore.dashboardData?.streakCount ?? 0) >=
              (statsStore.dashboardData?.bestStreak ?? 0)
            "
            class="flex justify-center items-center gap-1 text-xs mt-1 text-[var(--streak-color)] bg-[color-mix(in_srgb,var(--streak-color)_12%,var(--surface-color))] rounded-full px-2 py-1 border border-[var(--streak-color)]"
          >
            <div class="flex items-center justify-center">
              <i class="fa-solid fa-arrow-up"></i>
            </div>
            <span>Persönlicher Rekord!</span>
          </div>
          <div v-else class="h-[30px]"></div>
        </StatsCard>
      </div>
    </section>

    <section>
      <span class="subtitle">Verlauf</span>

      <div class="grid grid-cols-1 xl:grid-cols-6 gap-4 mt-3">
        <div
          class="xl:col-span-4 base-element bg-[var(--surface-color)] h-[360px] sm:h-[420px] xl:h-[500px] flex flex-col"
        >
          <div class="flex flex-col sm:flex-row sm:items-start sm:justify-between gap-3 w-full">
            <div class="flex flex-col">
              <span class="text-lg font-semibold">Produktivität über Zeit</span>
              <span class="text-sm text-[var(--text-color-light)]">Erledigte Tasks pro Tag</span>
            </div>

            <div
              v-if="prodTrend > 0"
              class="w-fit flex items-center justify-center gap-2 text-sm text-[var(--primary-color)] bg-[var(--primary-color-light)] border border-[var(--primary-color)] rounded-full px-3 py-1.5"
            >
              <div class="flex justify-center items-center">
                <i class="fa-solid fa-arrow-up"></i>
              </div>
              <span>Steigend</span>
            </div>

            <div
              v-if="prodTrend < 0"
              class="w-fit flex items-center justify-center gap-2 text-sm text-[var(--error-color)] bg-[color-mix(in_srgb,var(--error-color)_12%,var(--surface-color))] border border-[var(--error-color)] rounded-full px-3 py-1.5"
            >
              <div class="flex justify-center items-center">
                <i class="fa-solid fa-arrow-down"></i>
              </div>
              <span>Sinkend</span>
            </div>

            <div
              v-if="prodTrend === 0"
              class="w-fit flex items-center justify-center gap-2 text-sm text-[var(--primary-color)] bg-[var(--primary-color-light)] border border-[var(--primary-color)] rounded-full px-3 py-1.5"
            >
              <div class="flex justify-center items-center">
                <i class="fa-solid fa-grip-lines"></i>
              </div>
              <span>Stabil</span>
            </div>
          </div>

          <div class="flex flex-wrap gap-5 mt-3">
            <div
              class="flex items-center justify-center gap-2 text-sm text-[var(--text-color-light)]"
            >
              <div class="w-[12px] h-[12px] bg-[var(--primary-color)] rounded-sm"></div>
              <span>Tasks</span>
            </div>
          </div>

          <div class="flex-1 min-h-0 w-full">
            <VChart class="w-full h-full" :option="optionProductivity" autoresize />
          </div>
        </div>

        <div
          class="xl:col-span-2 base-element bg-[var(--surface-color)] h-[360px] sm:h-[420px] xl:h-[500px] flex flex-col"
        >
          <div class="flex items-start justify-between w-full">
            <div class="flex flex-col">
              <span class="text-lg font-semibold">Kategorien</span>
              <span class="text-sm text-[var(--text-color-light)]">
                Task Verteilung diese Woche
              </span>
            </div>
          </div>

          <div class="flex-1 min-h-0 w-full">
            <VChart class="w-full h-full" :option="optionDoughnut" autoresize />
          </div>
        </div>
      </div>
    </section>

    <section>
      <div class="base-element h-[360px] sm:h-[400px] flex flex-col min-h-0">
        <div class="flex flex-col md:flex-row md:items-start md:justify-between gap-3 w-full">
          <div class="flex flex-col">
            <span class="text-lg font-semibold">XP Verlauf</span>
            <span class="text-sm text-[var(--text-color-light)]">
              Kumuliertes Wachstum und tägliche XP
            </span>
          </div>

          <div
            class="flex items-center justify-start md:justify-center gap-2 text-sm text-[var(--primary-color)] rounded-full"
          >
            <div class="flex flex-wrap gap-4 md:gap-5">
              <div
                class="flex items-center justify-center gap-2 text-sm text-[var(--text-color-light)]"
              >
                <div class="w-[12px] h-[12px] bg-[var(--secondary-color)] rounded-sm"></div>
                <span>Kumuliert</span>
              </div>

              <div
                class="flex items-center justify-center gap-2 text-sm text-[var(--text-color-light)]"
              >
                <div class="w-[12px] h-[12px] bg-[var(--primary-color)] rounded-sm"></div>
                <span>Täglich</span>
              </div>
            </div>
          </div>
        </div>

        <div class="flex-1 min-h-0 w-full">
          <VChart class="w-full h-full" :option="optionLine" autoresize />
        </div>
      </div>
    </section>

    <section>
      <div class="base-element min-h-0 flex flex-col overflow-hidden">
        <div class="flex flex-col md:flex-row md:items-start md:justify-between gap-3 w-full">
          <div class="flex flex-col">
            <span class="text-lg font-semibold">Aktivitäts Heatmap</span>
            <span class="text-sm text-[var(--text-color-light)]"
              >Letzte {{ activityHeatmapDays }} Tage</span
            >
          </div>

          <div
            class="flex items-center justify-start md:justify-center gap-2 text-sm text-[var(--primary-color)] rounded-full"
          >
            <div class="flex flex-wrap gap-3 md:gap-5">
              <div
                class="flex items-center justify-center gap-2 text-sm text-[var(--text-color-light)]"
              >
                <span>Weniger</span>
                <div class="flex gap-1.5 sm:gap-2 items-center justify-center">
                  <div
                    v-for="(heatmapColor, index) in heatmapColors"
                    :key="index"
                    :style="{ backgroundColor: heatmapColor }"
                    class="w-[12px] h-[12px] rounded-sm"
                  ></div>
                </div>
                <span>Mehr</span>
              </div>
            </div>
          </div>
        </div>

        <p v-if="heatmapFailed" role="alert" class="mt-3 text-sm text-[var(--error-color)]">
          Die Heatmap konnte nicht geladen werden.
        </p>
        <p
          v-else-if="heatmap.cells.length === 0"
          class="mt-3 text-sm text-[var(--text-color-light)]"
        >
          Keine Aktivitätsdaten vorhanden.
        </p>
        <div
          class="mt-3 w-full overflow-x-auto"
          role="region"
          aria-label="Aktivitäts-Heatmap"
          tabindex="0"
        >
          <div class="h-[260px] min-w-[520px] sm:h-[320px]">
            <VChart class="h-full w-full" :option="optionHeatmap" autoresize />
          </div>
        </div>
      </div>
    </section>

    <section>
      <span class="subtitle">Insights</span>

      <div class="mt-3 flex items-center justify-center gap-4 w-full">
        <InsightCardList
          v-if="!statsStore.loading && statsStore.statsData !== null"
          :stats="statsStore.statsData!"
        />
      </div>
    </section>

    <section>
      <span class="subtitle">Task-Log</span>

      <div class="base-element min-h-[350px] mt-3">
        <div class="flex flex-col sm:flex-row sm:items-center sm:justify-between gap-3 w-full">
          <div class="flex flex-col items-start justify-center gap-1">
            <span class="font-semibold">Letzte erledigte Tasks</span>
            <span
              v-if="statsStore.dashboardData?.lastCompletedTasks.length === 20"
              class="text-[var(--text-color-light)] text-sm"
            >
              {{ statsStore.dashboardData?.lastCompletedTasks.length }} max. Tasks diese Woche
            </span>
            <span
              v-if="(statsStore.dashboardData?.lastCompletedTasks.length ?? 0) < 20"
              class="text-[var(--text-color-light)] text-sm"
            >
              {{ statsStore.dashboardData?.lastCompletedTasks.length }} Tasks diese Woche
            </span>
          </div>

          <RouterLink
            to="/allCompletedTasks"
            class="w-fit hover:bg-[var(--hover-light-color)] transition duration-75 cursor-pointer flex items-center justify-center gap-1 border text-sm border-[var(--border-color)] rounded-lg px-2 py-1 text-[var(--text-color-light)]"
          >
            <span>Alle anzeigen</span>
            <i class="fa-solid fa-angle-right"></i>
          </RouterLink>
        </div>

        <div class="w-full overflow-x-auto mt-3">
          <table class="min-w-[700px] border-collapse">
            <thead>
              <tr>
                <th>Datum</th>
                <th>Task</th>
                <th>Kategorie</th>
                <th>Dauer</th>
                <th>XP</th>
              </tr>
            </thead>
            <tbody>
              <tr
                v-for="lastTask in lastCompletedTasks"
                :key="lastTask.id"
                class="hover:bg-[var(--hover-light-color)] bg-[var(--surface-color)]"
              >
                <td class="text-[var(--text-color-light)] text-sm">
                  {{ GetTimeFromNow(lastTask.createdAt) }}
                </td>
                <td class="font-medium text-sm">
                  {{ lastTask.task?.title || lastTask.title || 'Task nicht verfügbar' }}
                </td>
                <td>
                  <Tag
                    v-if="lastTask.category !== null && lastTask.category !== undefined"
                    class="inline"
                    :name="lastTask.category.name"
                    color-hex="var(--primary-color-light)"
                    text-color-hex="var(--primary-color)"
                  />

                  <Tag
                    v-if="lastTask.category === null || lastTask.category === undefined"
                    class="inline"
                    name="Keine"
                    color-hex="var(--background-color)"
                    text-color-hex="var(--text-color-light)"
                  />
                </td>
                <td class="text-[var(--text-color-light)] text-sm">
                  {{ lastTask.task ? `${lastTask.task.durationMin} min` : '–' }}
                </td>
                <td class="font-semibold text-[var(--primary-color)] text-sm">
                  + {{ lastTask.xpAwarded }} XP
                </td>
              </tr>
            </tbody>
          </table>
        </div>
      </div>
    </section>
  </main>
</template>

<style scoped>
.active {
  background: var(--primary-color);
  border: 1px solid var(--primary-color);
  color: var(--text-color-white);
}

.subtitle {
  text-transform: uppercase;
  color: var(--text-color-light);
  font-size: var(--text-sm);
  line-height: calc(1.25 / 0.875);
}

table {
  width: 100%;
  border-collapse: collapse;
}

th {
  text-transform: uppercase;
  color: var(--text-color-light);
  font-size: var(--text-sm);
  font-weight: normal;
  border-top: 1px solid var(--border-color);
  background-color: var(--background-color);
}

th:last-child,
td:last-child {
  text-align: right;
  padding-right: 20px;
}

th:first-child,
td:first-child {
  text-align: left;
  padding-left: 20px;
}

td,
th {
  border-bottom: 1px solid var(--border-color);
  text-align: left;
  padding: 8px;
}
</style>
