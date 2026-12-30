export type UserRole = 'SuperAdmin' | 'User';

export const USER_ROLES: readonly { role: UserRole; label: string; hint: string }[] = [
  { role: 'User', label: 'User', hint: 'Can use the whole app, but not manage users.' },
  { role: 'SuperAdmin', label: 'Super admin', hint: 'Can use the whole app and manage users.' },
];

/** Someone who can sign in. */
export interface AppUser {
  id: number;
  fullName: string;
  email: string;
  role: UserRole;
  isActive: boolean;
  lastLoginAt: string | null;
  createdAt: string;
}

/** Answer of POST /api/auth/login and /api/auth/change-password. */
export interface Session {
  token: string;
  expiresAt: string;
  user: AppUser;
}

export interface UserUpdateRequest {
  fullName: string;
  email: string;
  role: UserRole;
  isActive: boolean;
}

export interface UserCreateRequest extends UserUpdateRequest {
  password: string;
}

/** Same limits as the API. */
export const PASSWORD_MIN_LENGTH = 8;
export const PASSWORD_MAX_LENGTH = 128;
