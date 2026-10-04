import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { ApiError, paymentClient, retryUnlessClientError } from '../../../shared/api/client';
import type { components } from '../../../shared/api/payment';
import { nullOn404 } from '../../../shared/api/nullOn404';

export type FakeProviderSettings = components['schemas']['FakeProviderSettings'];
export type FakeProviderMode = FakeProviderSettings['mode'];

const fakeProviderKey = ['fake-provider'] as const;

// null - the switch does not exist here: Payment answers 404 unless
// Payment__FakeProvider__AllowRuntimeOverride=true (local only, FR-PAY-01).
export function useFakeProvider() {
  return useQuery({
    queryKey: fakeProviderKey,
    retry: retryUnlessClientError,
    queryFn: async ({ signal }) => nullOn404(await paymentClient.GET('/fake-provider', { signal })),
  });
}

export function useSetFakeProvider() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: async (settings: FakeProviderSettings): Promise<FakeProviderSettings> => {
      const { data, error, response } = await paymentClient.PUT('/fake-provider', {
        body: settings,
      });
      if (error) throw new ApiError(error, response.status);
      return data;
    },
    onSuccess: async (settings) => {
      // a read started before the write would put the old mode back
      await queryClient.cancelQueries({ queryKey: fakeProviderKey });
      queryClient.setQueryData(fakeProviderKey, settings);
    },
  });
}
