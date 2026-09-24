import { useQuery } from '@tanstack/react-query';

export interface AuthUser {
  isAuthenticated: boolean;
  username: string | null;
  roles: string[];
}

async function fetchAuthUser(signal: AbortSignal): Promise<AuthUser> {
  const response = await fetch(`${window.location.origin}/bff/user`, {
    credentials: 'include',
    signal,
  });
  if (!response.ok) {
    throw new Error(`Failed to fetch auth state: ${response.status}`);
  }
  return (await response.json()) as AuthUser;
}

export function useAuthUser() {
  return useQuery({
    queryKey: ['auth', 'user'],
    queryFn: ({ signal }) => fetchAuthUser(signal),
  });
}
