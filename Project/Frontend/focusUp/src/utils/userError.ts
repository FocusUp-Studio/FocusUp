import { ApiClientError } from '@/utils/apiError'

export function getUserError(error: unknown): string {
  if (error instanceof ApiClientError) return error.message
  return 'Ein unbekannter Fehler ist aufgetreten. Bitte versuche es später erneut.'
}
