import type { Badge } from '@/types/badge.ts'
import { apiFetch } from '@/api/api.ts'
import { ApiClientError, ApiHttpError } from '@/utils/apiError'

export async function getAllBadgesApi(): Promise<Badge[]> {
  return await apiFetch('/badges', {
    method: 'GET',
  })
}

export async function getBadgeByIdApi(id: number): Promise<Badge> {
  return await apiFetch(`/badges/${id}`, {
    method: 'GET',
  })
}

export async function getUnlockedBadgesApi(): Promise<Badge[]> {
  return await apiFetch('/badges/unlocked', {
    method: 'GET',
  })
}

export async function getLockedBadgesApi(): Promise<Badge[]> {
  return await apiFetch('/badges/locked', {
    method: 'GET',
  })
}

export async function getBadgeImgByIdApi(slug: string): Promise<string> {
  if (!/^[a-z0-9_]{1,100}$/.test(slug)) throw new ApiClientError('Ungültiger Badge-Bezeichner.')
  try {
    const res = await fetch(`${import.meta.env.VITE_API_URL ?? ''}/uploads/badges/${slug}.svg`, {
      credentials: 'omit',
    })
    if (!res.ok) throw new ApiHttpError(res.status, '/uploads/badges')
    return await res.text()
  } catch (error) {
    if (error instanceof ApiClientError) throw error
    throw new ApiClientError('Die Badge-Grafik konnte nicht geladen werden.')
  }
}
