import type { Person, PrRow, Tone } from '../types'

// first: 100 is the most one GraphQL search page returns, and this reads one page. Past 100 open PRs the oldest-updated
// ones are not listed: a session branch whose PR fell off the page shows no line, and the pane shows 100 rows.
export const QUERY = `query {
  search(query: "is:pr is:open author:@me archived:false sort:updated-desc", type: ISSUE, first: 100) {
    nodes {
      ... on PullRequest {
        id number title url isDraft mergeable headRefName headRefOid reviewDecision
        repository { nameWithOwner }
        autoMergeRequest { enabledAt }
        mergeQueueEntry { position }
        commits(last: 1) { nodes { commit { statusCheckRollup {
          contexts(first: 100) { nodes {
            __typename
            ... on CheckRun { name status conclusion }
            ... on StatusContext { context state }
          } }
        } } } }
        reviewThreads(first: 100) { pageInfo { hasNextPage endCursor } nodes { isResolved } }
        latestReviews(first: 30) { nodes { state author { __typename login } commit { oid } } }
        reviewRequests(first: 20) { nodes { requestedReviewer {
          __typename ... on User { login } ... on Team { name } ... on Bot { login }
        } } }
      }
    }
  }
}`

// The review threads of one PR after `$after`: the search above reads the first 100 of each PR, this reads the rest.
export const THREADS_QUERY = `query($id: ID!, $after: String) {
  node(id: $id) {
    ... on PullRequest {
      reviewThreads(first: 100, after: $after) { pageInfo { hasNextPage endCursor } nodes { isResolved } }
    }
  }
}`

// The most pages read per PR: 30 pages of 100 is 3000 threads. A PR past that keeps its "+".
export const MAX_THREAD_PAGES = 30

type Bot = { name: string; reviewLogin?: string; checkRun?: string }

// What the mod's options say about the repos it watches. Every field is empty unless the person sets it.
export type ModConfig = {
  // Bot reviewers the ship sequence waits on, per repo (owner/name).
  bots: Record<string, Bot[]>
  // Check runs that belong to bots or deploy previews: left out of the CI count.
  botCheckRuns: Set<string>
  // Prefixes cut from check names in the "CI ✗ ..." text.
  stripPrefixes: string[]
  // The pane's home repo: its rows show no "(owner/name)" suffix.
  homeRepo: string | null
}

const list = (v: unknown): string[] =>
  typeof v === 'string' ? v.split(',').map(x => x.trim()).filter(x => x !== '') : []

// Options (all strings, see each plugin.json): `bots` is JSON like
// {"owner/name":[{"name":"Lint bot","reviewLogin":"lint-bot"},{"name":"Scan","checkRun":"Scan"}]};
// `botCheckRuns` and `stripPrefixes` are comma lists; `homeRepo` is owner/name.
export function readConfig(options: Readonly<Record<string, unknown>>): ModConfig {
  let bots: Record<string, Bot[]> = {}
  try {
    const parsed: unknown = JSON.parse(typeof options.bots === 'string' && options.bots !== '' ? options.bots : '{}')
    if (parsed && typeof parsed === 'object' && !Array.isArray(parsed)) bots = parsed as Record<string, Bot[]>
  } catch {
    // A bad `bots` value means no bots, not a broken mod.
  }
  const botCheckRuns = new Set(list(options.botCheckRuns))
  for (const repoBots of Object.values(bots)) {
    for (const b of Array.isArray(repoBots) ? repoBots : []) if (b.checkRun) botCheckRuns.add(b.checkRun)
  }
  const home = typeof options.homeRepo === 'string' ? options.homeRepo.trim() : ''
  return { bots, botCheckRuns, stripPrefixes: list(options.stripPrefixes), homeRepo: home === '' ? null : home }
}

type Context =
  | { __typename: 'CheckRun'; name: string; status: string; conclusion: string | null }
  | { __typename: 'StatusContext'; context: string; state: string }

type ThreadPage = { pageInfo?: { hasNextPage: boolean; endCursor: string | null }; nodes: { isResolved: boolean }[] }

type Pr = {
  id?: string
  number: number
  title: string
  url: string
  isDraft: boolean
  mergeable: string
  headRefName: string
  headRefOid: string
  reviewDecision: string | null
  repository: { nameWithOwner: string }
  autoMergeRequest: unknown
  mergeQueueEntry: { position: number } | null
  commits: { nodes: { commit: { statusCheckRollup: { contexts: { nodes: Context[] } } | null } }[] }
  reviewThreads: ThreadPage
  latestReviews: {
    nodes: { state: string; author: { __typename: string; login: string } | null; commit: { oid: string } | null }[]
  }
  reviewRequests: {
    nodes: { requestedReviewer: { __typename: string; login?: string; name?: string } | null }[]
  }
}

function prNodes(json: unknown): Pr[] {
  return ((json as { data?: { search?: { nodes?: Pr[] } } }).data?.search?.nodes ?? []).filter(
    n => n && typeof n.number === 'number',
  )
}

// Reads the thread pages past the first for every PR that has more, and adds them to `json` in place.
// `readPage(id, after)` returns the parsed answer of THREADS_QUERY, or null when the call failed.
// A PR whose later pages can't all be read keeps hasNextPage true, and its row then shows the count with a "+":
// a failed page, a missing or repeated cursor (it would loop forever), or more than MAX_THREAD_PAGES pages.
export async function readAllThreads(
  json: unknown,
  readPage: (id: string, after: string) => Promise<unknown>,
): Promise<void> {
  for (const pr of prNodes(json)) {
    const first = pr.reviewThreads.pageInfo
    if (!first?.hasNextPage || typeof pr.id !== 'string') continue
    const seen = new Set<string>()
    const more: { isResolved: boolean }[] = []
    let cursor = first.endCursor
    let isComplete = false
    for (let page = 2; page <= MAX_THREAD_PAGES; page++) {
      if (typeof cursor !== 'string' || cursor === '' || seen.has(cursor)) break
      seen.add(cursor)
      const answer = (await readPage(pr.id, cursor)) as {
        errors?: unknown
        data?: { node?: { reviewThreads?: ThreadPage } | null }
      } | null
      const threads = answer?.data?.node?.reviewThreads
      if (!answer || answer.errors || !threads || !Array.isArray(threads.nodes) || !threads.pageInfo) break
      more.push(...threads.nodes)
      if (!threads.pageInfo.hasNextPage) {
        isComplete = true
        break
      }
      cursor = threads.pageInfo.endCursor
    }
    // All or nothing: a partly read tail would make the count look exact.
    if (isComplete) pr.reviewThreads = { pageInfo: { hasNextPage: false, endCursor: null }, nodes: [...pr.reviewThreads.nodes, ...more] }
  }
}

export type ThreadMemory = Record<string, { count: number; raisedAt: number }>

// Titles, logins, team names and check names come from other people's text: drop C0 and C1 control characters
// (escape sequences, backspace, bell) so they can't move the cursor or restyle the terminal.
const clean = (text: string): string => text.replace(/[\u0000-\u001f\u007f-\u009f]/g, '')

const NEW_THREAD_MS = 10 * 60 * 1000

function contextName(c: Context): string {
  return c.__typename === 'CheckRun' ? c.name : c.context
}

function contextState(c: Context): 'pass' | 'fail' | 'running' {
  if (c.__typename === 'CheckRun') {
    if (c.status !== 'COMPLETED') return 'running'
    return ['SUCCESS', 'NEUTRAL', 'SKIPPED'].includes(c.conclusion ?? '') ? 'pass' : 'fail'
  }
  if (c.state === 'SUCCESS') return 'pass'
  if (c.state === 'PENDING' || c.state === 'EXPECTED') return 'running'
  return 'fail'
}

function ciOf(contexts: Context[], required: string[] | undefined, cfg: ModConfig): PrRow['ci'] {
  const ci = contexts.filter(c => !(c.__typename === 'CheckRun' && cfg.botCheckRuns.has(c.name)))
  const byName = new Map(ci.map(c => [contextName(c), contextState(c)]))
  // With the repo's required list, a required check that has not reported yet counts as running.
  const names = required && required.length > 0 ? required : [...byName.keys()]
  if (names.length === 0) return { state: 'none', failing: [], done: 0, total: 0 }
  const states = names.map(n => byName.get(n) ?? 'running')
  const failing = names.filter((_, i) => states[i] === 'fail').map(n => clean(cfg.stripPrefixes.reduce((name, p) => (name.startsWith(p) ? name.slice(p.length) : name), n)))
  const done = states.filter(s => s !== 'running').length
  const state = failing.length > 0 ? 'fail' : done < names.length ? 'running' : 'pass'
  return { state, failing, done, total: names.length }
}

function peopleOf(pr: Pr): Person[] {
  const people: Person[] = []
  for (const r of pr.latestReviews.nodes) {
    if (!r.author || r.author.__typename !== 'User') continue
    if (r.state !== 'APPROVED' && r.state !== 'CHANGES_REQUESTED') continue
    people.push({
      login: clean(r.author.login),
      mark: r.state === 'APPROVED' ? 'approved' : 'changes',
      isOld: r.commit?.oid !== pr.headRefOid,
    })
  }
  for (const req of pr.reviewRequests.nodes) {
    const who = req.requestedReviewer
    if (!who || who.__typename === 'Bot') continue
    const login = clean(who.login ?? who.name ?? '?')
    if (!people.some(p => p.login === login)) people.push({ login, mark: 'requested', isOld: false })
  }
  return people
}

function nextOf(
  pr: Pr,
  ci: PrRow['ci'],
  bots: PrRow['bots'],
  threads: number,
  hasMoreThreads: boolean,
  people: Person[],
): { next: string; nextTone: Tone } {
  if (pr.isDraft) return { next: 'draft', nextTone: 'subtle' }
  if (pr.mergeQueueEntry) return { next: `queued, position ${pr.mergeQueueEntry.position}`, nextTone: 'success' }
  if (pr.mergeable === 'CONFLICTING') return { next: 'resolve conflicts', nextTone: 'error' }
  if (ci.state === 'fail') return { next: 'fix CI', nextTone: 'error' }
  const blocker = people.find(p => p.mark === 'changes')
  if (blocker) return { next: `${blocker.login} asked for changes`, nextTone: 'error' }
  if (ci.state === 'running') return { next: 'waiting on CI', nextTone: 'subtle' }
  const missing = (bots ?? []).filter(b => !b.isOnHead)
  if (missing.length > 0) return { next: `${missing.map(b => b.name).join(', ')} not on HEAD yet`, nextTone: 'subtle' }
  // "+": some thread pages were not read, so the count is a floor.
  if (hasMoreThreads) return { next: `reply to threads (${threads}+ open, not all read)`, nextTone: 'warning' }
  if (threads > 0) return { next: `reply to ${threads} thread${threads === 1 ? '' : 's'}`, nextTone: 'warning' }
  const isArmed = pr.autoMergeRequest != null
  const needsApproval = pr.reviewDecision === 'REVIEW_REQUIRED'
  if (isArmed) return { next: needsApproval ? 'armed, waiting on approval' : 'armed', nextTone: 'success' }
  return { next: 'ready for /review', nextTone: 'warning' }
}

export function toRows(
  json: unknown,
  required: Record<string, string[]>,
  memory: ThreadMemory,
  now: number,
  cfg: ModConfig,
): { rows: PrRow[]; memory: ThreadMemory } {
  const nodes = prNodes(json)
  const nextMemory: ThreadMemory = {}
  const rows = nodes.map(pr => {
    const repo = pr.repository.nameWithOwner
    const key = `${repo}#${pr.number}`
    const contexts = pr.commits.nodes[0]?.commit.statusCheckRollup?.contexts.nodes ?? []
    const ci = ciOf(contexts, required[repo], cfg)
    const bots = cfg.bots[repo]
      ? cfg.bots[repo].map(b => ({
          name: b.name,
          isOnHead: b.reviewLogin
            ? pr.latestReviews.nodes.some(r => r.author?.login === b.reviewLogin && r.commit?.oid === pr.headRefOid)
            : contexts.some(
                c => c.__typename === 'CheckRun' && c.name === b.checkRun && c.status === 'COMPLETED',
              ),
        }))
      : null
    const threads = pr.reviewThreads.nodes.filter(t => !t.isResolved).length
    const hasMoreThreads = pr.reviewThreads.pageInfo?.hasNextPage === true
    const before = memory[key]
    const raisedAt = !hasMoreThreads && before && threads > before.count ? now : (before?.raisedAt ?? 0)
    // A part read counts only the pages it got. Storing that would make the next full read look like new threads.
    if (!hasMoreThreads) nextMemory[key] = { count: threads, raisedAt }
    else if (before) nextMemory[key] = before
    const people = peopleOf(pr)
    return {
      key,
      number: pr.number,
      repo,
      branch: pr.headRefName,
      title: clean(pr.title),
      url: pr.url,
      ci,
      bots,
      threads,
      hasMoreThreads,
      isNewThread: threads > 0 && now - raisedAt < NEW_THREAD_MS,
      people,
      ...nextOf(pr, ci, bots, threads, hasMoreThreads, people),
    }
  })
  return { rows, memory: nextMemory }
}
