<script setup lang="ts">
import { onMounted, onBeforeUnmount, ref, watch } from 'vue'
import * as monaco from 'monaco-editor'
import editorWorker from 'monaco-editor/esm/vs/editor/editor.worker?worker'

;(self as any).MonacoEnvironment = {
  getWorker: () => new editorWorker()
}

const props = withDefaults(
  defineProps<{
    modelValue: string
    height?: string
    readonly?: boolean
    theme?: 'vs' | 'vs-dark'
    schema?: {
      tables: { name: string; comment?: string; columns: { name: string; dataType?: string; comment?: string }[] }[]
      viewTables?: { name: string; comment?: string; columns: { name: string; dataType?: string; comment?: string }[] }[]
      functions?: string[]
      procedures?: string[]
      views?: string[]
    } | null
  }>(),
  { height: '340px', readonly: false, theme: 'vs' }
)

const emit = defineEmits<{
  (e: 'update:modelValue', v: string): void
  (e: 'ready', editor: monaco.editor.IStandaloneCodeEditor): void
}>()

const container = ref<HTMLDivElement | null>(null)
let editor: monaco.editor.IStandaloneCodeEditor | null = null
let suppress = false
let completionProvider: monaco.IDisposable | null = null

const SQL_KEYWORDS = [
  'SELECT', 'FROM', 'WHERE', 'GROUP BY', 'ORDER BY', 'HAVING', 'LIMIT', 'OFFSET',
  'JOIN', 'LEFT JOIN', 'RIGHT JOIN', 'INNER JOIN', 'OUTER JOIN', 'FULL JOIN', 'CROSS JOIN',
  'ON', 'AS', 'AND', 'OR', 'NOT', 'IN', 'EXISTS', 'BETWEEN', 'LIKE', 'IS NULL',
  'DISTINCT', 'CASE', 'WHEN', 'THEN', 'ELSE', 'END', 'UNION', 'UNION ALL', 'WITH',
  'INSERT', 'UPDATE', 'DELETE', 'ASC', 'DESC', 'NULLS FIRST', 'NULLS LAST'
]

const SQL_FUNCTIONS = [
  'COUNT', 'SUM', 'AVG', 'MAX', 'MIN', 'ROUND', 'COALESCE', 'CAST', 'CONVERT',
  'DATE_TRUNC', 'TO_CHAR', 'TO_DATE', 'EXTRACT', 'NOW', 'CURRENT_DATE', 'CURRENT_TIMESTAMP',
  'IFNULL', 'NULLIF', 'ABS', 'CEIL', 'FLOOR', 'LENGTH', 'LOWER', 'UPPER', 'TRIM',
  'SUBSTRING', 'CONCAT', 'ROW_NUMBER', 'RANK', 'DENSE_RANK', 'LAG', 'LEAD'
]

type SchemaTable = {
  name: string
  comment?: string
  columns: { name: string; dataType?: string; comment?: string }[]
}

const ALIAS_STOPWORDS = new Set([
  'where', 'on', 'join', 'left', 'right', 'inner', 'outer', 'full', 'cross', 'group', 'order',
  'having', 'limit', 'offset', 'union', 'as', 'using', 'and', 'or', 'from', 'select', 'set',
  'with', 'window', 'fetch', 'for'
])

function normalizeIdent(v: string) {
  return v.replace(/[`"[\]]/g, '')
}

/** 编辑器统一使用 ANSI 双引号；执行时由后端转换成 MySQL 反引号或 SQL Server 方括号 */
function quoteIdentifier(name: string) {
  return name.split('.').map((part) => `"${part.replace(/"/g, '""')}"`).join('.')
}

/** 取最后一条分号之后到光标处的文本，避免把上一条语句的表算进来 */
function currentStatement(model: monaco.editor.ITextModel, position: monaco.Position) {
  const text = model.getValueInRange({
    startLineNumber: 1,
    startColumn: 1,
    endLineNumber: position.lineNumber,
    endColumn: position.column
  })
  const idx = text.lastIndexOf(';')
  return idx >= 0 ? text.slice(idx + 1) : text
}

/** 光标所在的整条语句（含光标之后的部分）—— SELECT 列表里的别名常在 FROM 之前，必须看完整语句 */
function currentStatementFull(model: monaco.editor.ITextModel, position: monaco.Position) {
  const text = model.getValue()
  const offset = model.getOffsetAt(position)
  const start = text.lastIndexOf(';', offset - 1)
  const end = text.indexOf(';', offset)
  return text.slice(start >= 0 ? start + 1 : 0, end >= 0 ? end : text.length)
}

/** 解析 FROM / JOIN 后的表与别名，如 FROM Orders o、JOIN public.users AS u */
function parseTableRefs(stmt: string) {
  const refs: { table: string; alias: string }[] = []
  const re = /\b(?:from|join)\s+([`"[\].\w]+)(?:\s+(?:as\s+)?([`"[\]\w]+))?/gi
  let m: RegExpExecArray | null
  while ((m = re.exec(stmt))) {
    const table = normalizeIdent(m[1])
    let alias = m[2] ? normalizeIdent(m[2]) : ''
    if (alias && ALIAS_STOPWORDS.has(alias.toLowerCase())) alias = ''
    if (!alias) alias = table.split('.').pop() || table
    refs.push({ table, alias })
  }
  return refs
}

function allObjects(): SchemaTable[] {
  const s = props.schema
  if (!s) return []
  return [...(s.tables || []), ...(s.viewTables || [])]
}

/** 按全名或末段匹配表 / 视图 */
function findObject(name: string): SchemaTable | undefined {
  const lower = name.toLowerCase()
  const list = allObjects()
  return (
    list.find((t) => t.name.toLowerCase() === lower) ||
    list.find((t) => (t.name.split('.').pop() || '').toLowerCase() === lower)
  )
}

function columnItems(t: SchemaTable, range: monaco.IRange) {
  return (t.columns || []).map<monaco.languages.CompletionItem>((c) => ({
    label: { label: c.name, detail: t.name, description: c.comment || c.dataType || '' },
    kind: monaco.languages.CompletionItemKind.Field,
    insertText: quoteIdentifier(c.name),
    detail: `${t.name}.${c.name}${c.dataType ? ' · ' + c.dataType : ''}`,
    documentation: c.comment ? { value: c.comment } : undefined,
    sortText: `1_${t.name}_${c.name}`,
    range
  }))
}

function tableItems(range: monaco.IRange) {
  const items: monaco.languages.CompletionItem[] = []
  for (const t of props.schema?.tables || []) {
    items.push({
      label: { label: t.name, detail: '表', description: t.comment || '' },
      kind: monaco.languages.CompletionItemKind.Struct,
      insertText: quoteIdentifier(t.name),
      detail: t.comment ? `表 · ${t.comment}` : '表',
      documentation: t.comment ? { value: t.comment } : undefined,
      sortText: `1_${t.name}`,
      range
    })
  }
  for (const v of props.schema?.viewTables || []) {
    items.push({
      label: { label: v.name, detail: '视图' },
      kind: monaco.languages.CompletionItemKind.Interface,
      insertText: quoteIdentifier(v.name),
      detail: '视图',
      sortText: `1_${v.name}`,
      range
    })
  }
  // 没有字段信息的视图也给出名字
  for (const v of props.schema?.views || []) {
    if (findObject(v)) continue
    items.push({
      label: { label: v, detail: '视图' },
      kind: monaco.languages.CompletionItemKind.Interface,
      insertText: quoteIdentifier(v),
      detail: '视图',
      sortText: `1_${v}`,
      range
    })
  }
  return items
}

function keywordAndFunctionItems(range: monaco.IRange) {
  const items: monaco.languages.CompletionItem[] = []
  for (const k of SQL_KEYWORDS) {
    items.push({
      label: { label: k, detail: '关键字' },
      kind: monaco.languages.CompletionItemKind.Keyword,
      insertText: k,
      detail: '关键字',
      sortText: `4_${k}`,
      range
    })
  }
  for (const f of SQL_FUNCTIONS) {
    items.push({
      label: { label: f, detail: '内置函数' },
      kind: monaco.languages.CompletionItemKind.Function,
      insertText: `${f}($0)`,
      insertTextRules: monaco.languages.CompletionItemInsertTextRule.InsertAsSnippet,
      detail: '内置函数',
      sortText: `5_${f}`,
      range
    })
  }
  for (const f of props.schema?.functions || []) {
    items.push({
      label: { label: f, detail: '函数' },
      kind: monaco.languages.CompletionItemKind.Function,
      insertText: f,
      detail: '函数',
      sortText: `3_${f}`,
      range
    })
  }
  for (const p of props.schema?.procedures || []) {
    items.push({
      label: { label: p, detail: '存储过程' },
      kind: monaco.languages.CompletionItemKind.Method,
      insertText: p,
      detail: '存储过程',
      sortText: `3_${p}`,
      range
    })
  }
  return items
}

/**
 * 上下文感知补全：
 * - `别名.` / `表名.` → 只提示该表 / 视图的字段
 * - FROM / JOIN / INTO 之后 → 提示表与视图
 * - 其他位置 → 优先当前语句涉及表的字段，再补别名、表、关键字
 */
function buildCompletions(
  model: monaco.editor.ITextModel,
  position: monaco.Position,
  range: monaco.IRange
): monaco.languages.CompletionItem[] {
  if (!props.schema) return keywordAndFunctionItems(range)

  const stmt = currentStatement(model, position)
  // 表和别名从整条语句解析，支持 SELECT o. ... FROM Orders o 这种 FROM 在光标之后的写法
  const refs = parseTableRefs(currentStatementFull(model, position))

  // 1) 别名. → 该表字段
  const qualifier = /([`"[\]\w]+)\s*\.\s*$/.exec(stmt)
  if (qualifier) {
    const qual = (normalizeIdent(qualifier[1]).split('.').pop() || '').toLowerCase()
    const ref = refs.find((r) => r.alias.toLowerCase() === qual)
    const obj = findObject(ref ? ref.table : qual)
    return obj ? columnItems(obj, range) : []
  }

  // 2) FROM / JOIN / INTO 之后 → 只提示表、视图
  const partial = /([A-Za-z_]\w*)$/.exec(stmt)
  const beforeWord = stmt.slice(0, stmt.length - (partial ? partial[0].length : 0)).trimEnd()
  const lastToken = (/([A-Za-z_]+)$/.exec(beforeWord)?.[1] || '').toUpperCase()
  if (['FROM', 'JOIN', 'INTO'].includes(lastToken)) return tableItems(range)

  // 3) 普通场景：当前语句涉及表的字段优先
  const items: monaco.languages.CompletionItem[] = []
  const seen = new Set<string>()
  for (const r of refs) {
    const obj = findObject(r.table)
    if (!obj) continue
    for (const c of obj.columns || []) {
      const key = c.name.toLowerCase()
      if (seen.has(key)) continue
      seen.add(key)
      items.push(...columnItems({ ...obj, columns: [c] }, range))
    }
  }
  for (const r of refs) {
    items.push({
      label: { label: r.alias, detail: `别名 · ${r.table}` },
      kind: monaco.languages.CompletionItemKind.Variable,
      insertText: r.alias,
      detail: `表别名 · ${r.table}`,
      sortText: `2_${r.alias}`,
      range
    })
  }
  return [...items, ...tableItems(range), ...keywordAndFunctionItems(range)]
}

// SQL 补全 / 参数高亮用到的关键字
monaco.languages.register({ id: 'sql' })

monaco.languages.setMonarchTokensProvider('sql', {
  ignoreCase: true,
  keywords: [
    'select', 'from', 'where', 'group', 'by', 'order', 'having', 'limit', 'offset',
    'join', 'left', 'right', 'inner', 'outer', 'full', 'cross', 'on', 'as', 'and',
    'or', 'not', 'in', 'exists', 'between', 'like', 'is', 'null', 'distinct', 'case',
    'when', 'then', 'else', 'end', 'union', 'all', 'with', 'insert', 'update', 'delete',
    'count', 'sum', 'avg', 'max', 'min', 'round', 'coalesce', 'cast', 'asc', 'desc',
    'date_trunc', 'to_char', 'extract', 'now', 'current_date', 'interval'
  ],
  tokenizer: {
    root: [
      [/--.*$/, 'comment'],
      [/\/\*/, 'comment', '@comment'],
      [/@[a-zA-Z_][\w]*/, 'variable.parameter'],
      [/'([^'\\]|\\.)*'/, 'string'],
      [/"/, 'string', '@dquoted'],
      [/\b\d+(\.\d+)?\b/, 'number'],
      [/[a-zA-Z_][\w]*/, { cases: { '@keywords': 'keyword', '@default': 'identifier' } }],
      [/[;,.]/, 'delimiter'],
      [/[()]/, '@brackets'],
      [/[<>=!%&+\-*/|~^]/, 'operator']
    ],
    comment: [
      [/[^*/]+/, 'comment'],
      [/\*\//, 'comment', '@pop'],
      [/./, 'comment']
    ],
    dquoted: [
      [/[^"]+/, 'string'],
      [/"/, 'string', '@pop']
    ]
  }
})

const themeName = 'dr-sql-theme'

monaco.editor.defineTheme(themeName, {
  base: 'vs',
  inherit: true,
  rules: [
    { token: 'keyword', foreground: '2F5CFF', fontStyle: 'bold' },
    { token: 'variable.parameter', foreground: 'C2255C', fontStyle: 'bold' },
    { token: 'string', foreground: '0B7285' },
    { token: 'number', foreground: 'E8590C' },
    { token: 'comment', foreground: '868E96', fontStyle: 'italic' },
    { token: 'identifier', foreground: '343A40' }
  ],
  colors: {
    'editor.background': '#FCFDFF',
    'editor.lineHighlightBackground': '#F2F6FF',
    'editorLineNumber.foreground': '#B4BCCB',
    'editorLineNumber.activeForeground': '#2F5CFF',
    'editorCursor.foreground': '#2F5CFF',
    'editor.selectionBackground': '#D6E0FF'
  }
})

const darkThemeName = 'dr-sql-theme-dark'
monaco.editor.defineTheme(darkThemeName, {
  base: 'vs-dark',
  inherit: true,
  rules: [
    { token: 'keyword', foreground: '7FA5FF', fontStyle: 'bold' },
    { token: 'variable.parameter', foreground: 'FF8FB1', fontStyle: 'bold' },
    { token: 'string', foreground: '7BD1C8' },
    { token: 'number', foreground: 'FFB86C' },
    { token: 'comment', foreground: '6B7280', fontStyle: 'italic' }
  ],
  colors: {
    'editor.background': '#0F1420'
  }
})

function currentTheme() {
  return props.theme === 'vs-dark' ? darkThemeName : themeName
}

onMounted(() => {
  if (!container.value) return
  editor = monaco.editor.create(container.value, {
    value: props.modelValue || '',
    language: 'sql',
    theme: currentTheme(),
    automaticLayout: true,
    minimap: { enabled: false },
    fontSize: 13.5,
    lineHeight: 22,
    fontFamily: "'JetBrains Mono', 'Cascadia Code', Consolas, Monaco, monospace",
    fontLigatures: true,
    scrollBeyondLastLine: false,
    readOnly: props.readonly,
    roundedSelection: true,
    padding: { top: 14, bottom: 14 },
    scrollbar: { verticalScrollbarSize: 9, horizontalScrollbarSize: 9 },
    renderLineHighlight: 'line',
    tabSize: 4,
    wordWrap: 'on',
    suggestOnTriggerCharacters: true,
    quickSuggestions: true
  })

  editor.onDidChangeModelContent(() => {
    if (suppress) return
    emit('update:modelValue', editor!.getValue())
  })

  // SQL 智能提示：表、字段（含注释）、视图、函数、存储过程、关键字
  completionProvider = monaco.languages.registerCompletionItemProvider('sql', {
    triggerCharacters: ['.', ' ', '@'],
    provideCompletionItems(model, position) {
      const word = model.getWordUntilPosition(position)
      const range = {
        startLineNumber: position.lineNumber,
        endLineNumber: position.lineNumber,
        startColumn: word.startColumn,
        endColumn: word.endColumn
      }
      return { suggestions: buildCompletions(model, position, range) }
    }
  })

  emit('ready', editor)
})

watch(
  () => props.modelValue,
  (v) => {
    if (!editor) return
    if (v !== editor.getValue()) {
      suppress = true
      editor.setValue(v || '')
      suppress = false
    }
  }
)

watch(
  () => props.theme,
  () => {
    monaco.editor.setTheme(currentTheme())
  }
)

onBeforeUnmount(() => {
  completionProvider?.dispose()
  completionProvider = null
  editor?.dispose()
  editor = null
})

function insertText(text: string) {
  if (!editor) return
  const sel = editor.getSelection()
  if (!sel) return
  editor.executeEdits('insert', [{ range: sel, text, forceMoveMarkers: true }])
  editor.focus()
}

defineExpose({
  insertText,
  insertIdentifier: (name: string) => insertText(quoteIdentifier(name)),
  getValue: () => editor?.getValue() || '',
  format: () => editor?.getAction('editor.action.formatDocument')?.run(),
  focus: () => editor?.focus()
})
</script>

<template>
  <div ref="container" class="sql-editor" :style="{ height: props.height }"></div>
</template>

<style scoped>
.sql-editor {
  width: 100%;
  border-radius: 10px;
  overflow: hidden;
  border: 1px solid rgba(128, 140, 165, 0.2);
}
</style>
