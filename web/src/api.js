const USER_KEY = 'tms_current_user'

export function currentUser() {
  try { return JSON.parse(localStorage.getItem(USER_KEY) || 'null') } catch { return null }
}
export function setCurrentUser(user) {
  if (user) localStorage.setItem(USER_KEY, JSON.stringify(user)); else localStorage.removeItem(USER_KEY)
}

async function request(path, { method = 'GET', body, key, query } = {}) {
  const user = currentUser()
  const headers = { 'Content-Type': 'application/json', 'X-Source': 'web' }
  if (user?.userName) headers['X-User-Id'] = user.userName
  // P3：登录后携带真实 JWT，服务端优先按签名识别操作者
  if (user?.token) headers['Authorization'] = 'Bearer ' + user.token
  if (key) headers['Idempotency-Key'] = key
  let url = '/api' + path
  if (query) {
    const params = new URLSearchParams()
    Object.entries(query).forEach(([k, v]) => { if (v !== undefined && v !== null && v !== '') params.append(k, v) })
    url += '?' + params.toString()
  }
  const res = await fetch(url, { method, headers, body: body === undefined ? undefined : JSON.stringify(body) })
  let data = null
  try { data = await res.json() } catch { /* empty */ }
  if (!res.ok) {
    const err = new Error(data?.error?.message || data?.message || `请求失败（${res.status}）`)
    err.code = data?.error?.code || data?.code || ''
    throw err
  }
  return data
}

export const api = {
  get: (path, query) => request(path, { method: 'GET', query }),
  post: (path, body, key) => request(path, { method: 'POST', body, key }),
  login: (userName, password) => request('/auth/login', { method: 'POST', body: { userName, password } }),
  health: () => request('/auth/health'),

  orders: (q) => api.get('/orders', q),
  createOrder: (body, key) => api.post('/orders', body, key),
  submitOrder: (id, key) => api.post(`/orders/${id}/submit`, {}, key),
  reviewOrder: (id, body, key) => api.post(`/orders/${id}/review`, body, key),
  cancelOrder: (id, body) => api.post(`/orders/${id}/cancel`, body),
  batchReview: (body) => api.post('/orders/batch-review', body),

  pool: (q) => api.get('/dispatch/pool', q),
  recommend: (orderId, strategy) => api.get(`/dispatch/recommend/${orderId}`, { strategy }),
  dispatch: (orderId, body, key) => api.post(`/dispatch/${orderId}`, body, key),
  reassign: (id, body, key) => api.post(`/dispatch/${id}/reassign`, body, key),
  accept: (id, body) => api.post(`/dispatch/${id}/accept`, body),
  myTasks: () => api.get('/dispatch/tasks'),

  dashboard: () => api.get('/execution/dashboard'),
  waybills: (status) => api.get('/master/waybills', { status }),
  pickup: (id, body, key) => api.post(`/execution/${id}/pickup`, body, key),
  node: (id, body, key) => api.post(`/execution/${id}/node`, body, key),
  sign: (id, body) => api.post(`/execution/${id}/sign`, body),
  pod: (id, body, key) => api.post(`/execution/${id}/pod`, body, key),
  reportException: (id, body, key) => api.post(`/execution/${id}/exception`, body, key),
  exceptions: (status) => api.get('/execution/exceptions', { status }),
  assign: (id, body) => api.post(`/execution/exceptions/${id}/assign`, body),
  closeTicket: (id, body) => api.post(`/execution/exceptions/${id}/close`, body),
  escalate: () => api.post('/execution/exceptions/escalate', {}),
  track: (id) => api.get(`/execution/track/${id}`),

  calculate: (body) => api.post('/finance/calculate', body),
  settle: (body) => api.post('/finance/settle', body),
  statements: () => api.get('/finance/statements'),
  generateStatement: (body, key) => api.post('/finance/statements', body, key),
  statementDetail: (id) => api.get(`/finance/statements/${id}`),
  submitStatement: (id) => api.post(`/finance/statements/${id}/submit`, {}),
  confirmStatement: (id, key) => api.post(`/finance/statements/${id}/confirm`, {}, key),
  dispute: (id, body) => api.post(`/finance/statements/${id}/dispute`, body),
  resolveDispute: (id, body) => api.post(`/finance/statements/${id}/resolve`, body),
  markPaid: (id, key) => api.post(`/finance/statements/${id}/paid`, {}, key),

  list: (kind) => api.get(`/master/${kind}`),
  carriers: () => api.get('/master/carriers'),
  vehicles: () => api.get('/master/vehicles'),
  createCarrier: (body) => api.post('/master/carriers', body),
  createVehicle: (body) => api.post('/master/vehicles', body),
  rules: () => api.get('/master/rules'),
  createRule: (body) => api.post('/master/rules', body),
  dicts: (category) => api.get('/master/dicts', { category }),
  users: () => api.get('/master/users'),
  createUser: (body) => api.post('/master/users', body),
  logs: (q) => api.get('/master/logs', q),
  mapConfig: () => api.get('/map/config'),
  geocode: (address) => api.get('/map/geocode', { address }),

  // P1 报表看板 REP
  reportOverview: (q) => api.get('/reports/overview', q),
  reportCarriers: (q) => api.get('/reports/carriers', q),
  reportFees: (q) => api.get('/reports/fees', q),
  reportExport: (q) => api.get('/reports/export', q),

  // P1 轨迹预警 TRK
  trackReplay: (waybillId) => api.get(`/track/${waybillId}/replay`),
  trackScan: () => api.post('/track/warnings/scan', {}),
  trackWarnings: (q) => api.get('/track/warnings', q),
  trackAck: (id) => api.post(`/track/warnings/${id}/ack`, {}),
  trackResolve: (id, note) => api.post(`/track/warnings/${id}/resolve?note=${encodeURIComponent(note || '')}`, {}),

  // P1 扩展接口对接 INT
  integrations: () => api.get('/integrations'),
  integrationUpsert: (body) => api.post('/integrations', body),
  integrationToggle: (id, enabled) => api.post(`/integrations/${id}/toggle?enabled=${enabled}`, {}),
  integrationLogs: (q) => api.get('/integrations/logs', q),
  integrationSync: (id, key, body) => api.post(`/integrations/${id}/sync?idempotencyKey=${encodeURIComponent(key || '')}`, body),
  integrationRetry: (id) => api.post(`/integrations/logs/${id}/retry`, {}),

  // P1 剩余项（一期增强补齐）
  loadplanValidate: (body) => api.post('/enhance/loadplan/validate', body),
  pointReport: (waybillId, body) => api.post(`/enhance/track/${waybillId}/point`, body),
  pointList: (waybillId) => api.get(`/enhance/track/${waybillId}/points`),
  geofenceCreate: (waybillId, body) => api.post(`/enhance/geofence/${waybillId}`, body),
  geofenceList: (waybillId) => api.get(`/enhance/geofence/${waybillId}`),
  geofenceCheck: (waybillId, body) => api.post(`/enhance/geofence/${waybillId}/check`, body),
  geofenceEvents: (waybillId) => api.get(`/enhance/geofence/${waybillId}/events`),
  estimateCreate: (body) => api.post('/enhance/estimate', body),
  estimateCompare: (id, finalAmount) => api.post(`/enhance/estimate/${id}/compare?finalAmount=${finalAmount}`, {}),
  estimateList: (q) => api.get('/enhance/estimates', q),
  subscriptions: () => api.get('/enhance/subscriptions'),
  subscriptionUpsert: (body) => api.post('/enhance/subscriptions', body),
  subscriptionToggle: (id, active) => api.post(`/enhance/subscriptions/${id}/toggle?active=${active}`, {}),
  subscriptionSendDue: (force) => api.post(`/enhance/subscriptions/send-due?force=${force}`, {}),

  // P2 二期（PRD V2.0 增补）
  performanceRanking: (q) => api.get('/performance/ranking', q),
  performanceExplain: (carrierId, q) => api.get(`/performance/explain/${carrierId}`, q),
  performanceCalculate: (q) => {
    const p = new URLSearchParams()
    if (q?.from) p.append('from', q.from)
    if (q?.to) p.append('to', q.to)
    if (q?.carrierId) p.append('carrierId', q.carrierId)
    return api.post('/performance/calculate' + (p.toString() ? '?' + p.toString() : ''), {})
  },
  performanceRules: () => api.get('/performance/rules'),
  performanceExport: (q) => api.get('/performance/export', q),
  portalOrders: (q) => api.get('/portal/orders', q),
  portalCreateOrder: (body, key) => api.post('/portal/orders', body, key),
  portalOrderDetail: (id) => api.get(`/portal/orders/${id}`),
  portalTrack: (id) => api.get(`/portal/waybills/${id}/track`),
  portalPoints: (id) => api.get(`/portal/waybills/${id}/points`),
  portalFees: (id) => api.get(`/portal/waybills/${id}/fees`),
  scheduleSuggest: (body, key) => api.post('/scheduling/suggest', body, key),
  scheduleAdopt: (id, body, key) => api.post(`/scheduling/adopt/${id}`, body, key),
  scheduleSuggestions: () => api.get('/scheduling/suggestions'),
  invoices: (q) => api.get('/invoices', q),
  invoiceCreate: (body, key) => api.post('/invoices', body, key),
  invoiceIssue: (id) => api.post(`/invoices/${id}/issue`, {}),
  invoiceVoid: (id) => api.post(`/invoices/${id}/void`, {}),
  invoiceSyncLedger: (id, key) => api.post(`/invoices/${id}/sync-ledger?idempotencyKey=${encodeURIComponent(key || '')}`, {}),
  invoiceSyncLogs: (id) => api.get(`/invoices/${id}/sync-logs`)
}
