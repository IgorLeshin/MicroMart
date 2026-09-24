import { useMutation, useQueryClient } from '@tanstack/react-query';
import { ApiError, catalogClient } from '../../shared/api/client';
import type { components } from '../../shared/api/catalog';

type ProductInput = components['schemas']['ProductInput'];

export function useCreateProduct() {
  const queryClient = useQueryClient();

  return useMutation({
    mutationFn: async (input: ProductInput) => {
      const { data, error } = await catalogClient.POST('/products', { body: input });
      if (error) throw new ApiError(error);
      return data;
    },
    onSuccess: () => {
      queryClient.invalidateQueries({ queryKey: ['products'] });
    },
  });
}

export function useUpdateProduct(id: string) {
  const queryClient = useQueryClient();

  return useMutation({
    mutationFn: async (input: ProductInput) => {
      const { data, error } = await catalogClient.PUT('/products/{id}', {
        params: { path: { id } },
        body: input,
      });
      if (error) throw new ApiError(error);
      return data;
    },
    onSuccess: (data) => {
      queryClient.invalidateQueries({ queryKey: ['products'] });
      queryClient.setQueryData(['product', id], data);
    },
  });
}

export function useHideProduct() {
  const queryClient = useQueryClient();

  return useMutation({
    mutationFn: async (id: string) => {
      const { error } = await catalogClient.POST('/products/{id}/hide', {
        params: { path: { id } },
      });
      if (error) throw new ApiError(error);
    },
    onSuccess: () => {
      queryClient.invalidateQueries({ queryKey: ['products'] });
    },
  });
}
