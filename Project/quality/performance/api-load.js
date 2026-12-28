// Only the disposable loopback FocusUp.E2EHost started by run-local.sh.
import http from 'k6/http'
import { check, fail } from 'k6'
import { Rate } from 'k6/metrics'
import exec from 'k6/execution'

if (__ENV.FOCUSUP_K6_ISOLATED !== '1') {
  throw new Error('Use Project/quality/performance/run-local.sh (isolated test host only).')
}
const base = 'http://127.0.0.1:5167'
const IS_SMOKE = __ENV.FOCUSUP_K6_SMOKE === '1'
const userCount = 5
const tasksPerUser = 20
const completePerUser = 10
const loadDuration = IS_SMOKE ? '10s' : '180s'

const serverErrors = new Rate('api_5xx')

export const options = {
  discardResponseBodies: true,
  setupTimeout: '120s',
  noConnectionReuse: false,
  maxRedirects: 0,
  scenarios: {
    read_workload: {
      executor: 'constant-arrival-rate',
      rate: 2,
      timeUnit: '1s',
      duration: loadDuration,
      preAllocatedVUs: 5,
      maxVUs: 10,
      gracefulStop: '10s',
    },
  },
  thresholds: {
    'http_req_duration{phase:load,kind:ordinary}': ['p(95)<=300'],
    'http_req_duration{phase:load,kind:stats}': ['p(95)<=1000'],
    api_5xx: ['rate<0.001'],
    'http_req_failed{phase:load}': ['rate==0'],
    'checks{phase:load}': ['rate==1'],
    dropped_iterations: ['count==0'],
    'http_reqs{phase:load}': [IS_SMOKE ? 'count>=60' : 'count>=1080'],
  },
  summaryTrendStats: ['count', 'avg', 'med', 'p(95)', 'max'],
}

const jsonHeaders = { 'Content-Type': 'application/json' }

function seedPost(path, input, expected, token = undefined) {
  const response = http.post(base + path, JSON.stringify(input), {
    headers: token ? { ...jsonHeaders, Authorization: 'Bearer ' + token } : jsonHeaders,
    responseType: 'text',
    tags: { phase: 'seed', name: path.replaceAll(/\/\d+\//g, '/:id/') },
    timeout: '10s',
  })
  if (response.status !== expected) {
    // Never print bearer/cookie/body contents, even for synthetic data.
    fail('Seed failed for ' + path.replaceAll(/\/\d+\//g, '/:id/') + ': HTTP ' + response.status)
  }
  return response
}

export function setup() {
  const tokens = []
  for (let index = 0; index < userCount; index++) {
    const username = 'k6test' + index
    const email = username + '@example.test'
    const password = 'Local-K6-Only-Test123!'
    seedPost('/api/Auth/register', { username, email, password }, 201)
    const login = seedPost('/api/Auth/login', { usernameOrEmail: email, password }, 200)
    const token = login.json('token')
    if (typeof token !== 'string' || token.length === 0) fail('No seed access token returned')
    const category = seedPost('/api/categories', { name: 'Synthetic category', color: '#245A92' }, 201, token).json()
    for (let task = 0; task < tasksPerUser; task++) {
      const id = seedPost(
        '/api/tasks',
        {
          title: 'Synthetic task ' + task,
          description: 'Disposable test data only',
          difficulty: 'Easy',
          durationMin: 15 + task,
          categoryId: category,
        },
        201,
        token,
      ).json()
      if (task < completePerUser) seedPost('/api/tasks/' + id + '/complete', {}, 200, token)
    }
    tokens.push(token)
  }
  return tokens
}

const ordinary = [
  ['/api/tasks', true],
  ['/api/categories', true],
  ['/api/dashboard', false],
  ['/api/auth/me', false],
]
const stats = [
  ['/api/stats?rangeInDays=90', '/api/stats', false],
  ['/api/stats/productivity?rangeInDays=90', '/api/stats/productivity', true],
]

function measure(path, kind, name, token, array = false) {
  const tags = { phase: 'load', kind, name }
  const response = http.get(base + path, {
    headers: { Authorization: 'Bearer ' + token },
    responseType: 'text',
    tags,
    timeout: '5s',
  })
  serverErrors.add(response.status >= 500 && response.status <= 599, { kind })
  check(response, {
    'status is 200': r => r.status === 200,
    'expected JSON shape': r => {
      try {
        const result = r.json()
        return array ? Array.isArray(result) : !!result && typeof result === 'object' && !Array.isArray(result)
      } catch {
        return false
      }
    },
  }, { phase: 'load', kind })
}

export default function (tokens) {
  const sequence = exec.scenario.iterationInTest
  const token = tokens[sequence % userCount]
  for (let i = 0; i < 2; i++) {
    const [path, array] = ordinary[(sequence * 2 + i) % ordinary.length]
    measure(path, 'ordinary', path, token, array)
  }
  const [path, name, array] = stats[sequence % stats.length]
  measure(path, 'stats', name, token, array)
}
