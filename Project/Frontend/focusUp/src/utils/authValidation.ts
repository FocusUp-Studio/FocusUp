// These limits mirror the backend DTOs. Server-side checks remain authoritative.
export const NEW_PASSWORD_MIN = 12
export const NEW_PASSWORD_MAX = 128
export const EMAIL_MAX = 254
export const USERNAME_MAX = 50

export const passwordLengthMessage = 'Das Passwort muss 12 bis 128 Zeichen enthalten.'

export function validNewPassword(value: string): boolean {
  return value.length >= NEW_PASSWORD_MIN && value.length <= NEW_PASSWORD_MAX
}

export function validEmail(value: string): boolean {
  return value.length <= EMAIL_MAX && /^[^\s@]+@[^\s@]+$/.test(value)
}
