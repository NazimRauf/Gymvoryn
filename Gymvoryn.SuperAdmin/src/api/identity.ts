export const authPath = '/api/v1/platform/auth' as const

// Same-origin HTTPS only. Keep bearer credentials in memory and clear on 401.
export interface SessionTicket {
  accessToken: string
  expiresUtc: string
}

export interface CurrentUser {
  userId: string
  tenantId: null
  name: string
  role: string
  permissions: string[]
  branches: string[]
  installationId: string | null
}

export interface LoginRequest {
  tenantId: null
  loginName: string
  password: string
  code: string
}

export interface EnrollmentRequest {
  tenantId: null
  userId: string
  token: string
}

export interface ActivationRequest {
  invitation: EnrollmentRequest
  password: string
  code: string
}

export interface AuthClient {
  login(body: LoginRequest): Promise<SessionTicket>
  logout(): Promise<void>
  refresh(): Promise<SessionTicket>
  me(): Promise<CurrentUser>
  permissions(): Promise<string[]>
  changePassword(body: { current: string; replacement: string }): Promise<void>
  history(): Promise<{ action: string; atUtc: string }[]>
}

export interface CloudAuthClient extends AuthClient {
  enroll(body: EnrollmentRequest): Promise<string>
  activate(body: ActivationRequest): Promise<string[]>
  replaceRecoveryCodes(body: { password: string; code: string }): Promise<string[]>
  updateProfile(body: { name: string }): Promise<void>
}
