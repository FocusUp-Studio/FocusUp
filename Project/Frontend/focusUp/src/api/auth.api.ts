import { apiFetch } from '@/api/api.ts'
import type { User } from '@/types/user.ts'
import type { LoginResponseType } from '@/types/loginResponseType.ts'
import type { RefreshResponseType } from '@/types/refreshResponseType.ts'
import type { ResetPasswordRequest } from '@/types/resetPasswordRequest.ts'
import type { ForgotPasswortRequest } from '@/types/forgotPasswortRequest.ts'

export async function loginApi(
  usernameOrEmail: string,
  password: string,
): Promise<LoginResponseType> {
  return apiFetch('/Auth/login', {
    method: 'POST',
    body: JSON.stringify({
      UsernameOrEmail: usernameOrEmail,
      Password: password,
    }),
    credentials: 'include',
  })
}

export async function registerApi(
  username: string,
  email: string,
  password: string,
): Promise<number> {
  return apiFetch('/Auth/register', {
    method: 'POST',
    credentials: 'include',
    body: JSON.stringify({
      Username: username,
      Email: email,
      Password: password,
    }),
  })
}

export async function logoutApi(): Promise<void> {
  return apiFetch('/Auth/logout', {
    method: 'POST',
    credentials: 'include',
  })
}

export async function meApi(): Promise<User> {
  return apiFetch<User>('/Auth/me', {
    method: 'GET',
  })
}

export async function deleteUserApi(): Promise<void> {
  return apiFetch('/Auth/me', {
    method: 'DELETE',
  })
}

export async function RefreshApi(): Promise<RefreshResponseType> {
  return await apiFetch('/Auth/refresh', {
    method: 'POST',
    credentials: 'include',
  })
}

export async function ResetPasswordApi(resetRequest: ResetPasswordRequest): Promise<void> {
  return await apiFetch('/Auth/reset-password', {
    method: 'POST',
    body: JSON.stringify(resetRequest),
  })
}

export async function ForgotPasswordApi(forgotPasswort: ForgotPasswortRequest): Promise<void> {
  return await apiFetch('/Auth/forgot-password', {
    method: 'POST',
    body: JSON.stringify(forgotPasswort),
  })
}
