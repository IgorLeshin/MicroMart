import { ApiError } from './client';

// For reads where 404 is an answer, not a failure (docs/08, "Отсутствие
// данных — не ошибка"): no reservation or payment yet, no stock level set,
// no fake provider switch in this environment.
export function nullOn404<T>(result: { data?: T; error?: unknown; response: Response }): T | null {
  if (result.response.status === 404) return null;
  if (result.error !== undefined) throw new ApiError(result.error, result.response.status);
  return result.data ?? null;
}
