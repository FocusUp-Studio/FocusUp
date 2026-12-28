/** A deliberately user-safe message; never construct with a server response body. */
export class ApiClientError extends Error {
  constructor(message: string) {
    super(message)
    this.name = 'ApiClientError'
  }
}

export class ApiHttpError extends ApiClientError {
  readonly status: number

  constructor(status: number, endpoint: string) {
    super(httpMessage(status, endpoint))
    this.name = 'ApiHttpError'
    this.status = status
  }
}

export const registrationFailureMessage =
  'Die Registrierung konnte nicht abgeschlossen werden. Prüfe deine Angaben oder versuche es später erneut.'

function httpMessage(status: number, endpoint: string): string {
  if (status === 429) return 'Zu viele Anfragen. Bitte warte und versuche es später erneut.'
  if (status >= 500) return 'Bitte versuche es später erneut.'
  if (endpoint === '/Auth/register' && (status === 400 || status === 409)) {
    // Do not reveal whether a username or email is already registered in the UI.
    return registrationFailureMessage
  }
  if (endpoint === '/Auth/login' && (status === 401 || status === 403)) {
    return 'E-Mail-Adresse oder Passwort ist falsch.'
  }
  if (endpoint === '/Auth/reset-password' && (status === 400 || status === 401)) {
    return 'Der Link ist ungültig oder abgelaufen.'
  }
  if (status === 400) return 'Bitte prüfe deine Eingaben.'
  if (status === 401) return 'Session abgelaufen. Bitte erneut einloggen.'
  if (status === 403) return 'Du hast keine Berechtigung für diese Aktion.'
  if (status === 404) return 'Die angefragte Ressource wurde nicht gefunden.'
  if (status === 409)
    return 'Die Aktion konnte nicht abgeschlossen werden. Bitte aktualisiere deine Daten.'
  return 'Die Anfrage konnte nicht abgeschlossen werden.'
}
