export type AppearanceRealm = 'cloud' | 'platform'

export type PendingAccountAppearance = {
  realm: AppearanceRealm
  tenantId: string | null
  accountId: string
  themeId: string
  animationMode: string
  baseVersion: number
}

export function accountAppearancePendingKey(identity: {
  realm: AppearanceRealm
  tenantId: string | null
  accountId: string
}): string {
  return `gymvoryn-appearance-pending-v1:${identity.realm}:${identity.tenantId ?? 'platform'}:${identity.accountId}`
}

export function readPendingAccountAppearance(storage: Pick<Storage, 'getItem'>, key: string): PendingAccountAppearance | undefined {
  try {
    const value = JSON.parse(storage.getItem(key) ?? 'null') as Partial<PendingAccountAppearance> | null
    if (!value || (value.realm !== 'cloud' && value.realm !== 'platform') ||
      !(value.tenantId === null || typeof value.tenantId === 'string') ||
      typeof value.accountId !== 'string' || !value.accountId || typeof value.themeId !== 'string' ||
      typeof value.animationMode !== 'string' || !Number.isSafeInteger(value.baseVersion) || (value.baseVersion ?? -1) < 0)
      return undefined
    return value as PendingAccountAppearance
  } catch { return undefined }
}

export type PendingSyncResult = 'none' | 'synced' | 'conflict' | 'identity-mismatch' | 'failed'

/** Replays only account appearance values after that exact account has authenticated. */
export async function syncPendingAccountAppearance(options: {
  storage: Pick<Storage, 'getItem' | 'removeItem'>
  key: string
  authenticated: { realm: AppearanceRealm; tenantId: string | null; accountId: string }
  serverVersion: number
  save: (pending: PendingAccountAppearance) => Promise<{ version: number }>
}): Promise<PendingSyncResult> {
  const pending = readPendingAccountAppearance(options.storage, options.key)
  if (!pending) return options.storage.getItem(options.key) ? 'failed' : 'none'
  if (pending.realm !== options.authenticated.realm || pending.tenantId !== options.authenticated.tenantId ||
    pending.accountId !== options.authenticated.accountId) return 'identity-mismatch'
  if (!Number.isSafeInteger(options.serverVersion) || options.serverVersion !== pending.baseVersion) return 'conflict'
  try {
    const result = await options.save(pending)
    if (!Number.isSafeInteger(result.version) || result.version <= pending.baseVersion) return 'failed'
    // Do not erase a newer preference that was queued while this request was in flight.
    if (options.storage.getItem(options.key) === JSON.stringify(pending)) options.storage.removeItem(options.key)
    return 'synced'
  } catch { return 'failed' }
}

export function writePendingAccountAppearance(storage: Pick<Storage, 'setItem'>, key: string,
  pending: PendingAccountAppearance): void {
  storage.setItem(key, JSON.stringify(pending))
}
