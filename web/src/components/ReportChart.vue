<script setup lang="ts">
import { onBeforeUnmount, onMounted, ref, watch, nextTick } from 'vue'
import * as echarts from 'echarts'

export interface ChartConfig {
  type: 'bar' | 'line' | 'area' | 'pie' | 'scatter'
  title?: string
  dimension: string
  measures: string[]
  horizontal?: boolean
  stack?: boolean
  smooth?: boolean
  showLegend?: boolean
}

const props = defineProps<{
  config: ChartConfig | null | undefined
  rows: Record<string, any>[]
  height?: number
  dark?: boolean
}>()

const el = ref<HTMLDivElement | null>(null)
let chart: echarts.ECharts | null = null

function toNum(v: any): number {
  if (v === null || v === undefined || v === '') return 0
  const n = Number(v)
  return Number.isFinite(n) ? n : 0
}

/** 按维度聚合度量值：同一维度多行时求和，避免折线图出现重复点 */
function aggregate(cfg: ChartConfig) {
  const order: string[] = []
  const map = new Map<string, Record<string, number>>()
  for (const row of props.rows) {
    const key = String(row[cfg.dimension] ?? '')
    if (!map.has(key)) {
      map.set(key, {})
      order.push(key)
    }
    const bucket = map.get(key)!
    for (const m of cfg.measures) {
      bucket[m] = (bucket[m] || 0) + toNum(row[m])
    }
  }
  return order.map((k) => ({ name: k, values: map.get(k)! }))
}

function buildOption(cfg: ChartConfig): echarts.EChartsOption {
  const data = aggregate(cfg)
  const names = data.map((d) => d.name)
  const legend = cfg.showLegend !== false
  const textColor = props.dark ? '#c9d1e0' : '#3a4358'
  const axisLine = props.dark ? 'rgba(140,155,185,.25)' : 'rgba(90,105,135,.22)'
  const palette = ['#2F5CFF', '#7D4BFF', '#00B8A9', '#F59E0B', '#EF476F', '#06B6D4', '#8B5CF6', '#22C55E']

  const base: echarts.EChartsOption = {
    color: palette,
    backgroundColor: 'transparent',
    title: cfg.title
      ? { text: cfg.title, left: 4, top: 2, textStyle: { fontSize: 13, fontWeight: 600, color: textColor } }
      : undefined,
    tooltip: { trigger: cfg.type === 'pie' ? 'item' : 'axis', confine: true },
    legend: legend
      ? { top: cfg.title ? 26 : 4, left: 4, textStyle: { color: textColor, fontSize: 11 }, itemWidth: 12, itemHeight: 8 }
      : undefined,
    grid: { left: 12, right: 18, top: cfg.title ? 64 : 40, bottom: 8, containLabel: true }
  }

  if (cfg.type === 'pie') {
    const measure = cfg.measures[0]
    return {
      ...base,
      legend: legend ? { orient: 'vertical', right: 6, top: 'middle', textStyle: { color: textColor, fontSize: 11 } } : undefined,
      series: [{
        type: 'pie',
        radius: ['42%', '70%'],
        center: ['42%', '54%'],
        avoidLabelOverlap: true,
        itemStyle: { borderRadius: 6, borderColor: props.dark ? '#171b26' : '#fff', borderWidth: 2 },
        label: { color: textColor, fontSize: 11, formatter: '{b}\n{d}%' },
        data: data.map((d) => ({ name: d.name || '(空)', value: d.values[measure] }))
      }]
    }
  }

  if (cfg.type === 'scatter') {
    const yField = cfg.measures[0]
    return {
      ...base,
      xAxis: { type: 'value', axisLine: { lineStyle: { color: axisLine } }, splitLine: { lineStyle: { color: axisLine } }, axisLabel: { color: textColor } },
      yAxis: { type: 'value', axisLine: { lineStyle: { color: axisLine } }, splitLine: { lineStyle: { color: axisLine } }, axisLabel: { color: textColor } },
      series: cfg.measures.map((m) => ({
        type: 'scatter',
        name: m,
        symbolSize: 9,
        data: props.rows.map((r) => [toNum(r[cfg.dimension]), toNum(r[m])])
      }))
    }
  }

  const categoryAxis = {
    type: 'category' as const,
    data: names,
    axisLine: { lineStyle: { color: axisLine } },
    axisTick: { show: false },
    axisLabel: { color: textColor, fontSize: 11, hideOverlap: true }
  }
  const valueAxis = {
    type: 'value' as const,
    axisLine: { show: false },
    splitLine: { lineStyle: { color: axisLine } },
    axisLabel: { color: textColor, fontSize: 11 }
  }

  const series = cfg.measures.map((m) => ({
    name: m,
    type: cfg.type === 'bar' ? 'bar' as const : 'line' as const,
    stack: cfg.stack ? 'total' : undefined,
    smooth: cfg.type === 'bar' ? undefined : cfg.smooth !== false,
    barMaxWidth: 34,
    areaStyle: cfg.type === 'area' ? { opacity: 0.18 } : undefined,
    symbol: 'circle',
    symbolSize: 6,
    data: data.map((d) => d.values[m])
  }))

  return {
    ...base,
    xAxis: cfg.horizontal ? valueAxis : categoryAxis,
    yAxis: cfg.horizontal ? categoryAxis : valueAxis,
    series
  }
}

function render() {
  if (!el.value || !props.config || !props.config.measures?.length) return
  if (!chart) chart = echarts.init(el.value)
  chart.setOption(buildOption(props.config), true)
  chart.resize()
}

function onResize() {
  chart?.resize()
}

onMounted(() => {
  nextTick(render)
  window.addEventListener('resize', onResize)
})

watch(() => [props.config, props.rows, props.dark], () => nextTick(render), { deep: true })

onBeforeUnmount(() => {
  window.removeEventListener('resize', onResize)
  chart?.dispose()
  chart = null
})
</script>

<template>
  <div ref="el" :style="{ width: '100%', height: (height || 320) + 'px' }"></div>
</template>
