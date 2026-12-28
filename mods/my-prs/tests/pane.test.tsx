import { expect, mock, test } from 'claude-code/testing'

import { MAX_THREAD_PAGES, readAllThreads, toRows } from '../hooks/rows'

const HEAD = 'abc123'
const OPTIONS = {
  bots: JSON.stringify({
    'example-org/app': [
      { name: 'review-bot', reviewLogin: 'review-bot' },
      { name: 'scan-bot', checkRun: 'Scan Bot' },
    ],
  }),
  botCheckRuns: 'Preview Deploy',
  stripPrefixes: 'ci/',
  homeRepo: 'example-org/app',
}
const REQUIRED = ['ci/lint', 'ci/unit']

function pr(over: Record<string, unknown>) {
  return {
    number: 1,
    title: 'fix: sample (ABC-1)',
    url: 'https://github.com/example-org/app/pull/1',
    isDraft: false,
    mergeable: 'MERGEABLE',
    headRefName: 'other-branch',
    headRefOid: HEAD,
    reviewDecision: 'REVIEW_REQUIRED',
    repository: { nameWithOwner: 'example-org/app' },
    autoMergeRequest: null,
    mergeQueueEntry: null,
    commits: { nodes: [{ commit: { statusCheckRollup: { contexts: { nodes: [
      { __typename: 'StatusContext', context: REQUIRED[0], state: 'SUCCESS' },
      { __typename: 'StatusContext', context: REQUIRED[1], state: 'SUCCESS' },
      { __typename: 'CheckRun', name: 'Scan Bot', status: 'COMPLETED', conclusion: 'SUCCESS' },
    ] } } } }] },
    reviewThreads: { nodes: [] },
    latestReviews: { nodes: [
      { state: 'COMMENTED', author: { __typename: 'Bot', login: 'review-bot' }, commit: { oid: HEAD } },
    ] },
    reviewRequests: { nodes: [] },
    ...over,
  }
}

const SEARCH = { data: { search: { nodes: [
  pr({ number: 101, autoMergeRequest: { enabledAt: 'x' } }),
  pr({
    number: 102,
    commits: { nodes: [{ commit: { statusCheckRollup: { contexts: { nodes: [
      { __typename: 'StatusContext', context: REQUIRED[0], state: 'FAILURE' },
    ] } } } }] },
  }),
  pr({
    number: 103,
    reviewThreads: { nodes: [{ isResolved: false }, { isResolved: true }] },
    latestReviews: { nodes: [
      { state: 'APPROVED', author: { __typename: 'User', login: 'alex' }, commit: { oid: 'older' } },
      { state: 'CHANGES_REQUESTED', author: { __typename: 'User', login: 'sam' }, commit: { oid: HEAD } },
    ] },
    reviewRequests: { nodes: [{ requestedReviewer: { __typename: 'Team', name: 'eng' } }] },
  }),
  pr({ number: 104, headRefName: 'abc-1-sample', reviewThreads: { nodes: [{ isResolved: false }] } }),
] } } }

// A PR with 250 review threads: the search answers the first 100 (all resolved) and says there are more.
const BIG = {
  data: { search: { nodes: [
    pr({
      id: 'PR_big',
      number: 105,
      headRefName: 'abc-1-sample',
      reviewThreads: {
        pageInfo: { hasNextPage: true, endCursor: 'c100' },
        nodes: Array.from({ length: 100 }, () => ({ isResolved: true })),
      },
    }),
  ] } },
}

// Pages 2 and 3 of PR_big: 150 more threads, 40 of them open. `broken` makes page 3 fail; `stuck` repeats its cursor.
function threadPages(mode: 'ok' | 'broken' | 'stuck', asked: string[]) {
  return (argv: readonly string[]): { stdout: string; exitCode: number } | null => {
    if (!argv.includes('id=PR_big')) return null
    const after = argv.find(a => a.startsWith('after='))?.slice(6) ?? ''
    asked.push(after)
    const page = (open: number, total: number, next: string | null) => ({
      stdout: JSON.stringify({ data: { node: { reviewThreads: {
        pageInfo: { hasNextPage: next !== null, endCursor: next },
        nodes: Array.from({ length: total }, (_, i) => ({ isResolved: i >= open })),
      } } } }),
      exitCode: 0,
    })
    if (after === 'c100') return page(25, 100, mode === 'stuck' ? 'c100' : 'c200')
    if (mode === 'broken') return { stdout: '', exitCode: 1 }
    return page(15, 50, null)
  }
}

const PANE = {
  plugin: 'my-prs',
  component: 'Pane',
  requestId: 'my-prs',
  props: {
    title: 'My PRs',
    isFocused: false,
    bodyColumns: 60,
    placement: 'dock',
    scroll: { offset: 0, bodyRows: 40 },
    view: {},
  },
} as const

test('the pane shows each PR with its next step', { options: OPTIONS }, async ($, on) => {
  mock.clock(on)
  on('command.register', () => ({ value: { command: 'prs' } }))
  on('ui.open', () => ({ value: { isPlaced: true } }))
  on('session.start', (_, e) => ({ cwd: e.cwd }))
  on('process.run', (_, e) => {
    const isGraphql = e.argv.includes('graphql')
    const stdout = isGraphql ? JSON.stringify(SEARCH) : JSON.stringify(REQUIRED)
    return { value: { exitCode: 0, stdout, stderr: '', isStdoutTruncated: false, isStderrTruncated: false } }
  })

  await $.session.start({ cwd: '/', surface: 'terminal', isInteractive: true })
  await $.command.run({ command: 'prs', args: '', origin: 'person', presentation: 'typed' } as never)

  for (const surface of ['terminal', 'desktop'] as const) {
    const ui = await $.ui.mount({ ...PANE, surface })
    const text = async (re: RegExp) => (await ui.find({ type: 'Text', text: re }))?.text

    expect(await text(/armed/)).toBe('  -> armed, waiting on approval')
    expect(await text(/CI ✗/)).toContain('CI ✗ lint')
    expect(await text(/fix CI/)).toBe('  -> fix CI')
    expect(await text(/people: ✓ alex/)).toBe('  people: ✓ alex (old)   ✗ sam   ? eng')
    expect(await text(/sam asked/)).toBe('  -> sam asked for changes')
    expect(await text(/reply to/)).toBe('  -> reply to 1 thread')
    expect(await text(/bots/)).toContain('bots ✓✓')
    await ui.unmount()
  }
})

test('a gh failure shows on the pane', { options: OPTIONS }, async ($, on) => {
  mock.clock(on)
  on('command.register', () => ({ value: { command: 'prs' } }))
  on('ui.open', () => ({ value: { isPlaced: true } }))
  on('session.start', (_, e) => ({ cwd: e.cwd }))
  on('process.run', () => ({
    value: { exitCode: 1, stdout: '', stderr: 'gh: not logged in\n', isStdoutTruncated: false, isStderrTruncated: false },
  }))

  await $.session.start({ cwd: '/', surface: 'terminal', isInteractive: true })
  await $.command.run({ command: 'prs', args: '', origin: 'person', presentation: 'typed' } as never)

  const ui = await $.ui.mount({ ...PANE, surface: 'terminal' })
  expect((await ui.find({ type: 'Text', text: /not logged in/ }))?.text).toBe('gh: gh: not logged in')
  await ui.unmount()
})

test('control characters in titles, logins, teams and check names never reach the pane', { options: OPTIONS }, async ($, on) => {
  mock.clock(on)
  on('command.register', () => ({ value: { command: 'prs' } }))
  on('ui.open', () => ({ value: { isPlaced: true } }))
  on('session.start', (_, e) => ({ cwd: e.cwd }))
  const dirty = SEARCH.data.search.nodes[0] as any
  const search = { data: { search: { nodes: [{
    ...dirty,
    title: 'T\u001b[31mitle\u0007',
    commits: { nodes: [{ commit: { statusCheckRollup: { contexts: { nodes: [
      { __typename: 'StatusContext', context: 'ci/bad\u001b[2Jname', state: 'FAILURE' },
    ] } } } }] },
    latestReviews: { nodes: [{ state: 'APPROVED', author: { __typename: 'User', login: 'al\u001b]0;x\u0007ex' }, commit: { oid: HEAD } }] },
    reviewRequests: { nodes: [{ requestedReviewer: { __typename: 'Team', name: 'e\u0085ng' } }] },
  }] } } }
  on('process.run', (_, e) => {
    const stdout = e.argv.includes('graphql') ? JSON.stringify(search) : JSON.stringify(['ci/bad\u001b[2Jname'])
    return { value: { exitCode: 0, stdout, stderr: '', isStdoutTruncated: false, isStderrTruncated: false } }
  })
  await $.session.start({ cwd: '/', surface: 'terminal', isInteractive: true })
  await $.command.run({ command: 'prs', args: '', origin: 'person', presentation: 'typed' } as never)
  const ui = await $.ui.mount({ ...PANE, surface: 'terminal' })
  const find = async (re: RegExp) => (await ui.find({ type: 'Text', text: re }))?.text
  expect(await find(/itle/)).toContain('T[31mitle')
  expect(await find(/CI ✗/)).toBe('  CI ✗ bad[2Jname   bots ✗✗   threads 0')
  expect(await find(/people:/)).toBe('  people: ✓ al]0;xex   ? eng')
  await ui.unmount()
})

async function paneText($: never, on: never, mode: 'ok' | 'broken' | 'stuck', asked: string[]) {
  const h = on as (name: string, fn: (...a: never[]) => unknown) => void
  mock.clock(on)
  h('command.register', () => ({ value: { command: 'prs' } }))
  h('ui.open', () => ({ value: { isPlaced: true } }))
  h('session.start', ((_: unknown, e: { cwd: string }) => ({ cwd: e.cwd })) as never)
  const pages = threadPages(mode, asked)
  h('process.run', ((_: unknown, e: { readonly argv: readonly string[] }) => {
    const paged = pages(e.argv)
    const out = paged ?? { stdout: JSON.stringify(e.argv.includes('graphql') ? BIG : REQUIRED), exitCode: 0 }
    return { value: { ...out, stderr: '', isStdoutTruncated: false, isStderrTruncated: false } }
  }) as never)
  const app = $ as { session: { start(e: unknown): Promise<unknown> }; command: { run(e: unknown): Promise<unknown> }; ui: { mount(e: unknown): Promise<{ find(q: unknown): Promise<{ text: string } | undefined>; unmount(): Promise<void> }> } }
  await app.session.start({ cwd: '/', surface: 'terminal', isInteractive: true })
  await app.command.run({ command: 'prs', args: '', origin: 'person', presentation: 'typed' })
  const ui = await app.ui.mount({ ...PANE, surface: 'terminal' })
  const threads = (await ui.find({ type: 'Text', text: /threads \d/ }))?.text
  const next = (await ui.find({ type: 'Text', text: /->/ }))?.text
  await ui.unmount()
  return { threads, next }
}

test('open threads past the first 100 are counted', { options: OPTIONS }, async ($, on) => {
  const asked: string[] = []
  const drawn = await paneText($ as never, on as never, 'ok', asked)
  expect(drawn.threads).toContain('threads 40 •')
  expect(drawn.next).toBe('  -> reply to 40 threads')
  expect(asked).toEqual(['c100', 'c200'])
})

test('a thread page that fails leaves the count with a +', { options: OPTIONS }, async ($, on) => {
  const drawn = await paneText($ as never, on as never, 'broken', [])
  expect(drawn.threads).toContain('threads 0+')
  expect(drawn.next).toBe('  -> reply to threads (0+ open, not all read)')
})

test('a thread cursor that repeats is asked once', { options: OPTIONS }, async ($, on) => {
  const asked: string[] = []
  const drawn = await paneText($ as never, on as never, 'stuck', asked)
  expect(drawn.threads).toContain('threads 0+')
  expect(asked).toEqual(['c100'])
})

// rows.ts on its own: the page limit and the thread memory across a part read.
const NO_CONFIG = { bots: {}, botCheckRuns: new Set<string>(), stripPrefixes: [], homeRepo: null }

function bigPr(open: number, hasNextPage: boolean) {
  return { data: { search: { nodes: [
    pr({
      id: 'PR_big',
      number: 105,
      reviewThreads: {
        pageInfo: { hasNextPage, endCursor: hasNextPage ? 'c100' : null },
        nodes: Array.from({ length: 100 }, (_, i) => ({ isResolved: i >= open })),
      },
    }),
  ] } } }
}

test('a thread connection that never ends is read for 30 pages, then the count keeps its +', async () => {
  const json = bigPr(0, true)
  let calls = 0
  await readAllThreads(json, async () => {
    calls++
    return { data: { node: { reviewThreads: { pageInfo: { hasNextPage: true, endCursor: `n${calls}` }, nodes: [{ isResolved: false }] } } } }
  })
  expect(calls).toBe(MAX_THREAD_PAGES - 1)
  expect(toRows(json, {}, {}, 0, NO_CONFIG).rows[0]?.hasMoreThreads).toBe(true)
})

test('a full read after a part read does not look like new threads', async () => {
  const MIN = 60_000
  // Poll 1 read every page: 40 open, raised long ago.
  const first = toRows(bigPr(40, false), {}, {}, 0, NO_CONFIG)
  // Poll 2: a later page failed, so only page 1 counts (0 open) and the row has its +.
  const part = toRows(bigPr(0, true), {}, first.memory, 20 * MIN, NO_CONFIG)
  expect(part.rows[0]?.hasMoreThreads).toBe(true)
  expect(part.memory).toEqual(first.memory)
  // Poll 3 reads every page again: still 40 open, nothing new.
  const full = toRows(bigPr(40, false), {}, part.memory, 21 * MIN, NO_CONFIG)
  expect(full.rows[0]?.threads).toBe(40)
  expect(full.rows[0]?.isNewThread).toBe(false)
})

test('a full read after a first read that was only part does not look like new threads', async () => {
  const MIN = 60_000
  const part = toRows(bigPr(0, true), {}, {}, 20 * MIN, NO_CONFIG)
  expect(part.memory).toEqual({})
  const full = toRows(bigPr(40, false), {}, part.memory, 21 * MIN, NO_CONFIG)
  expect(full.rows[0]?.threads).toBe(40)
  expect(full.rows[0]?.isNewThread).toBe(false)
})
