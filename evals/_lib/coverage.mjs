// Read-only coverage and sweep planning. Never load a case, fixture or grader as code.
import fs from 'node:fs'
import path from 'node:path'

const [root, mode, today, cap, cost, ...selected] = process.argv.slice(2)
const skills = [...new Set(selected)].sort()
const read = file => fs.existsSync(file) ? fs.readFileSync(file, 'utf8').trim() : ''
const list = dir => fs.existsSync(dir) ? fs.readdirSync(dir) : []
const date = Date.parse(today)
const ttl = 30, days = 7
const upcoming = []

function statusProblem(file, skill) {
  const status = read(file)
  const value = key => status.split('\n').find(line => line.startsWith(key + ':'))?.slice(key.length + 1).trim()
  const last = value('last_run') ?? ''
  const stamp = Date.parse(last)
  if (!/^\d{4}-\d\d-\d\d$/.test(last) || !Number.isFinite(stamp) ||
      new Date(stamp).toISOString().slice(0, 10) !== last || stamp > date) return 'missing or invalid last_run'
  const rate = /^(\d+)\/([1-9]\d*)$/.exec(value('fire_rate'))
  const delta = value('delta')
  if (!rate || +rate[1] > +rate[2] || !/^-?\d+(\.\d+)?$/.test(delta) || Math.abs(+delta) > 1)
    return 'missing or invalid fire_rate or delta'
  const remaining = ttl - (date - stamp) / 86400000
  if (remaining < 0) return 'last_run ' + last + ' exceeds 30 days'
  if (remaining < days) upcoming.push({ skill, remaining })
}

function hasCase(dir, name) {
  const c = path.join(dir, name)
  const prompt = read(path.join(c, 'prompt.md')).replace(/^---\r?\n[\s\S]*?\n---\s*/, '').trim()
  if (!prompt && !/^\s*prompt:\s*\S/m.test(read(path.join(c, 'case.yaml')))) return false
  const graders = path.join(c, 'graders')
  return list(graders).some(g => g.endsWith('.md') && read(path.join(graders, g)))
}

let suites = 0, current = 0
const pending = []
for (const skill of skills) {
  const base = path.join(root, 'evals', skill)
  const missing = ['routing', 'behaviour'].filter(kind => {
    const dir = path.join(base, kind)
    return !list(dir).some(name => hasCase(dir, name))
  })
  if (missing.length) {
    console.error(skill + ': missing graded ' + missing.join(' and ') + ' case')
    continue
  }
  suites++
  const problem = statusProblem(path.join(base, 'status.md'), skill)
  if (problem) {
    pending.push(skill)
    if (mode === 'coverage') console.warn('warning: ' + skill + ': ' + problem)
    if (mode === 'strict') console.error(skill + ': ' + problem)
  } else current++
}
console.log('Skill coverage: ' + suites + '/' + skills.length + ' routing + behaviour, ' +
  current + '/' + skills.length + ' recorded within 30 days')
if (mode === 'coverage' && pending.length && process.env.GITHUB_ACTIONS === 'true') {
  console.warn('::warning::' + pending.length + ' skills need fresh eval results. Run --weekly-plan to schedule them.')
}
if (!skills.length || suites !== skills.length) process.exit(1)
if (mode === 'strict' && pending.length) process.exit(1)

if (mode === 'weekly') {
  // One skill per invocation keeps held-out cases distinct. Use the runner's shared tally at execution.
  const reserve = Number(cost)
  const batches = Array.from({ length: days }, () => [])
  // A day-30 result has to run today. Fill the least busy eligible day first.
  function assign(skill, deadline) {
    const batch = batches.slice(0, deadline + 1).reduce((a, b) => a.length <= b.length ? a : b)
    if (reserve <= 0 || (batch.length + 1) * reserve >= Number(cap)) {
      console.error('Cannot schedule ' + skill + ' by day ' + (deadline + 1) + ' below $' + cap + '/day')
      process.exit(2)
    }
    batch.push(skill)
  }
  for (const { skill, remaining } of upcoming.sort((a, b) => a.remaining - b.remaining)) assign(skill, remaining)
  for (const skill of pending) assign(skill, days - 1)
  for (const [day, batch] of batches.entries()) {
    console.log('Day ' + (day + 1) + ' ($' + batch.length * reserve + '): ' + batch.join(','))
  }
}
