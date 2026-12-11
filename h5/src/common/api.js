const BASE = 'http://localhost:5000/api'
const QUEUE_KEY = 'tms_offline_queue'
const USER_KEY = 'tms_user'

export function currentUser() {
  return uni.getStorageSync(USER_KEY) || null
}
export function setCurrentUser(u) {
  if (u) uni.setStorageSync(USER_KEY, u); else uni.removeStorageSync(USER_KEY)
}

export function request(path, method = 'GET', data = {}, key) {
  return new Promise((resolve, reject) => {
    const user = currentUser()
    const header = { 'Content-Type': 'application/json', 'X-Source': 'h5' }
    if (user?.userName) header['X-User-Id'] = user.userName
    // P3：登录后携带真实 JWT，服务端优先按签名识别操作者
    if (user?.token) header['Authorization'] = 'Bearer ' + user.token
    if (key) header['Idempotency-Key'] = key
    uni.request({
      url: BASE + path,
      method,
      header,
      data,
      success: res => {
        if (res.statusCode >= 200 && res.statusCode < 300) resolve(res.data)
        else reject(new Error(res.data?.error?.message || res.data?.message || `请求失败 ${res.statusCode}`))
      },
      fail: err => reject(new Error(err.errMsg || '网络异常，请检查连接'))
    })
  })
}

/* PRD 表 4-22：本地缓存队列 + 恢复网络补传（受浏览器限制） */
export function queueAction(action) {
  const q = uni.getStorageSync(QUEUE_KEY) || []
  q.push({ ...action, key: action.key || `offline-${Date.now()}-${Math.random().toString(36).slice(2, 6)}`, createdAt: Date.now() })
  uni.setStorageSync(QUEUE_KEY, q)
  return q.length
}

export function queueSize() {
  return (uni.getStorageSync(QUEUE_KEY) || []).length
}

export async function flushQueue() {
  const q = uni.getStorageSync(QUEUE_KEY) || []
  let ok = 0
  const remain = []
  for (const item of q) {
    try {
      await request(item.path, 'POST', item.data, item.key)
      ok++
    } catch (e) {
      if (!/网络|timeout|超时/i.test(e.message)) continue // 业务错误丢弃，避免永久卡队列
      remain.push(item)
    }
  }
  uni.setStorageSync(QUEUE_KEY, remain)
  return { ok, remain: remain.length }
}

export const api = {
  login: (userName, password) => request('/auth/login', 'POST', { userName, password }),
  tasks: () => request('/dispatch/tasks'),
  pickup: (id, data, key) => request(`/execution/${id}/pickup`, 'POST', data, key),
  node: (id, data, key) => request(`/execution/${id}/node`, 'POST', data, key),
  sign: (id, data) => request(`/execution/${id}/sign`, 'POST', data),
  pod: (id, data, key) => request(`/execution/${id}/pod`, 'POST', data, key),
  exception: (id, data, key) => request(`/execution/${id}/exception`, 'POST', data, key),
  mapConfig: () => request('/map/config'),
  // P2 M2 客户门户
  portalOrders: (q) => request('/portal/orders', 'GET', q || {}),
  portalCreateOrder: (data, key) => request('/portal/orders', 'POST', data, key),
  portalOrderDetail: (id) => request(`/portal/orders/${id}`),
  portalTrack: (id) => request(`/portal/waybills/${id}/track`),
  portalFees: (id) => request(`/portal/waybills/${id}/fees`)
}
