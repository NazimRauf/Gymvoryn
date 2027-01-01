import axios from 'axios'
import { QueryClient } from '@tanstack/react-query'

export type PortalPath = '/api/v1/auth' | '/api/v1/platform/auth'
export type Ticket = { accessToken: string; expiresUtc: string }
export type User = {
  userId: string
  tenantId: string | null
  name: string
  role: string
  permissions: string[]
  branches: string[]
  installationId: string | null
}
export type Login = { tenantId: string | null; loginName: string; password: string; code: string | null }
export type Invitation = { tenantId: string | null; userId: string; token: string }
export type Branch = { id: string; name: string; code: string }
export type Staff = Pick<User, 'name' | 'role'> & {
  id: string
  login: string
  active: boolean
  lockedUntil: string | null
}
export type EventItem = { action: string; atUtc: string }
export class ApiError extends Error {
  status: number
  constructor(status: number) {
    super(
      status === 403
        ? 'You do not have access to this action.'
        : status === 401
          ? 'We could not verify those details. Check your credentials and code.'
          : status === 429
            ? 'Too many attempts. Wait a minute and try again.'
            : status === 400
              ? 'Check the information you entered.'
              : status === 409
                ? 'The record changed. Please try again.'
                : 'Unable to reach the service. Check your connection and try again.',
    )
    this.status = status
  }
}
export const safeError = (error: unknown) =>
  error instanceof ApiError ? error.message : 'Unable to complete this action.'
type State = { user?: User; reason?: 'expired' | 'logout' | 'changed' | 'unconfirmed'; expires?: string }

export class Session {
  readonly query = new QueryClient({
    defaultOptions: {
      queries: { retry: false, staleTime: 15000, gcTime: 60000, refetchOnWindowFocus: false },
    },
  })
  readonly path: PortalPath
  readonly local: boolean
  readonly platform: boolean
  readonly api = axios.create({ timeout: 12000, allowAbsoluteUrls: false })
  private state: State = {}
  private listeners = new Set<() => void>()
  private ticket?: Ticket
  private renew?: Promise<void>
  private timer?: ReturnType<typeof setTimeout>
  private lifetime = new AbortController()
  constructor(path: PortalPath, local: boolean) {
    this.path = path
    this.platform = path.includes('platform')
    this.local = !this.platform && local
  }
  subscribe = (listener: () => void) => {
    this.listeners.add(listener)
    return () => {
      this.listeners.delete(listener)
    }
  }
  snapshot = () => this.state
  private publish(next: State) {
    this.state = next
    this.listeners.forEach((fn) => fn())
  }
  clear = (reason?: State['reason']) => {
    this.lifetime.abort()
    this.lifetime = new AbortController()
    clearTimeout(this.timer)
    this.renew = undefined
    this.ticket = undefined
    this.query.clear()
    this.publish({ reason })
  }
  private async send<T>(url: string, data?: unknown, token?: string, signal?: AbortSignal) {
    const life = this.lifetime.signal
    try {
      const response = await this.api.request<T>({
        url,
        data,
        method: data === undefined ? 'get' : 'post',
        headers: token ? { Authorization: 'Bearer ' + token } : {},
        signal: signal ? AbortSignal.any([signal, life]) : life,
      })
      if (life.aborted || signal?.aborted) throw new ApiError(0)
      return response.data
    } catch (error) {
      const status = axios.isAxiosError(error) ? (error.response?.status ?? 0) : 0
      if (status === 401 && token && this.ticket?.accessToken === token) this.clear('expired')
      throw new ApiError(status)
    }
  }
  licenseHealth = (signal: AbortSignal) =>
    this.send<{ state: string; verified?: string; expires?: string }>(
      '/health/license',
      undefined,
      undefined,
      signal,
    )
  health = async (probe: 'live' | 'ready', signal: AbortSignal) => {
    try {
      const res = await this.api.get('/health/' + probe, { signal, timeout: 4000 })
      return res.status === 200 && res.data === ''
    } catch {
      return false
    }
  }
  enroll = (input: Invitation) => this.send<string>(this.path + '/enroll', input)
  activate = (invitation: Invitation, password: string, code: string) =>
    this.send<string[]>(this.path + '/activate', { invitation, password, code })

  private schedule(ticket: Ticket) {
    clearTimeout(this.timer)
    const left = Date.parse(ticket.expiresUtc) - Date.now()
    if (!(left > 0) || !ticket.accessToken) throw new ApiError(401)
    this.ticket = ticket
    // Short final leases must expire instead of rotating forever at the absolute deadline.
    this.timer = setTimeout(
      () => {
        if (left <= 90000 || Date.parse(ticket.expiresUtc) <= Date.now()) this.clear('expired')
        else void this.refresh().catch(() => {})
      },
      left > 90000 ? left - 60000 : left,
    )
  }
  async login(body: Login) {
    this.clear()
    const life = this.lifetime.signal
    const ticket = await this.send<Ticket>(this.path + '/login', body)
    if (life.aborted) return
    try {
      this.schedule(ticket)
      const user = await this.identity()
      if (life.aborted) return
      if (
        (this.platform && user.tenantId !== null) ||
        (!this.platform && (!body.tenantId || body.tenantId.toLowerCase() !== user.tenantId?.toLowerCase()))
      )
        throw new ApiError(403)
      this.publish({ user, expires: ticket.expiresUtc })
    } catch (error) {
      if (!life.aborted) this.clear()
      throw error
    }
  }
  private async identity() {
    const token = this.ticket!.accessToken
    const [me, permissions] = await Promise.all([
      this.send<User>(this.path + '/me', undefined, token),
      this.send<string[]>(this.path + '/permissions', undefined, token),
    ])
    return { ...me, permissions: permissions.filter((p) => me.permissions.includes(p)) }
  }
  refresh() {
    if (this.renew) return this.renew
    const current = this.ticket
    if (!current) return Promise.reject(new ApiError(401))
    const life = this.lifetime.signal
    this.renew = this.send<Ticket>(this.path + '/refresh', {}, current.accessToken)
      .then(async (ticket) => {
        if (life.aborted) return
        this.schedule(ticket)
        const user = await this.identity()
        if (!life.aborted) {
          if (user.userId !== this.state.user?.userId || user.tenantId !== this.state.user.tenantId)
            throw new ApiError(401)
          this.query.clear()
          this.publish({ user, expires: ticket.expiresUtc })
        }
      })
      .catch((error) => {
        if (!life.aborted) this.clear('expired')
        throw error
      })
      .finally(() => {
        if (!life.aborted) this.renew = undefined
      })
    return this.renew
  }
  check = async () => {
    if (!this.ticket || !this.state.user || this.renew) return
    if (Date.parse(this.ticket.expiresUtc) <= Date.now()) return this.clear('expired')
    const previous = this.ticket
    try {
      const user = await this.identity()
      if (previous !== this.ticket || this.renew) return
      if (JSON.stringify(user) !== JSON.stringify(this.state.user)) {
        this.query.clear()
        this.publish({ ...this.state, user })
      }
    } catch {
      /* A 401 clears the session in send. Network errors never extend the lease. */
    }
  }
  async read<T>(resource: 'auth/history' | 'users' | `branches/${string}`, signal: AbortSignal): Promise<T> {
    await this.renew
    if (!this.ticket) throw new ApiError(401)
    return this.send<T>(this.path.slice(0, -4) + resource, undefined, this.ticket.accessToken, signal)
  }
  async organization<T>(resource: string, data?: unknown, signal?: AbortSignal) {
    if (!/^(gym|tenants|billing|licenses)([/?]|$)/.test(resource) || resource.includes('..'))
      throw new ApiError(400)
    await this.renew
    if (!this.ticket) throw new ApiError(401)
    return this.send<T>(this.path.slice(0, -4) + resource, data, this.ticket.accessToken, signal)
  }
  async appearance<T>(resource: string, data?: unknown, signal?: AbortSignal,
    expectedAccount?: { userId: string; tenantId: string | null; platform: boolean }) {
    if (!(resource === 'appearance' || resource === 'appearance/account' ||
      /^gym\/appearance(?:\?branch=[a-f\d-]{36})?$/i.test(resource) ||
      resource === 'gym/appearance/account' || resource === 'gym/appearance/tenant' ||
      /^gym\/appearance\/branches\/[a-f\d-]{36}$/i.test(resource))) throw new ApiError(400)
    await this.renew
    if (!this.ticket) throw new ApiError(401)
    // A queued preference must not cross an account switch while token renewal is in flight.
    const authenticated = this.state.user
    if (expectedAccount && (!authenticated || authenticated.userId !== expectedAccount.userId ||
      authenticated.tenantId !== expectedAccount.tenantId || this.platform !== expectedAccount.platform)) throw new ApiError(401)
    return this.send<T>(this.path.slice(0, -4) + resource, data, this.ticket.accessToken, signal)
  }
  async organizationBlob(resource: string) {
    if (!/^(gym|tenants|billing|licenses)([/?]|$)/.test(resource) || resource.includes('..'))
      throw new ApiError(400)
    await this.renew
    if (!this.ticket) throw new ApiError(401)
    try {
      const response=await this.api.get<Blob>(this.path.slice(0,-4)+resource,{
        headers:{Authorization:'Bearer '+this.ticket.accessToken},responseType:'blob',signal:this.lifetime.signal,
      })
      if(this.lifetime.signal.aborted) throw new ApiError(0)
      return response.data
    } catch(error) {
      const status=axios.isAxiosError(error)?(error.response?.status??0):0
      if(status===401&&this.ticket) this.clear('expired')
      throw new ApiError(status)
    }
  }
  async change(current: string, replacement: string) {
    await this.renew
    if (!this.ticket) throw new ApiError(401)
    await this.send(this.path + '/change-password', { current, replacement }, this.ticket.accessToken)
    this.clear('changed')
  }
  async logout() {
    const pending = this.renew
    if (pending) await pending.catch(() => {})
    const token = this.ticket?.accessToken
    this.clear('logout')
    if (token) {
      const life = this.lifetime.signal
      try {
        await this.send(this.path + '/logout', {}, token)
      } catch {
        if (!life.aborted) this.publish({ reason: 'unconfirmed' })
      }
    }
  }
}
