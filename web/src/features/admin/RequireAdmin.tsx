import type { ReactNode } from 'react';
import { useAuthUser } from '../auth/useAuthUser';

export function RequireAdmin({ children }: { children: ReactNode }) {
  const { data, isPending } = useAuthUser();

  if (isPending) {
    return <p role="status">Loading…</p>;
  }

  if (!data?.roles.includes('admin')) {
    // This is a UX gate only, not the security boundary - the admin
    // endpoints themselves (RequireAuthorization(AdminAuthorization.PolicyName)
    // in Catalog.Api) are what actually enforce this.
    return (
      <main className="mx-auto max-w-3xl px-4 py-8">
        <p role="alert" className="text-red-600">
          Admin access required.
        </p>
      </main>
    );
  }

  return <>{children}</>;
}
