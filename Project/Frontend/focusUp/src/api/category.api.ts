import { apiFetch } from '@/api/api.ts'
import type { Category } from '@/types/category.ts'
import type { CreateCategoryType } from '@/types/createCategoryType.ts'

export async function getAllCategoriesApi() : Promise<Category[]> {
  return await apiFetch('/categories', {
    method: 'GET',
  })
}

export async function getCategoryByIdApi(id: number) : Promise<Category> {
  return await apiFetch(`/categories/${id}`, {
    method: 'GET',
  })
}

export async function createCategoryApi(category: CreateCategoryType) : Promise<number> {
  return await apiFetch(`/categories`, {
    method: 'POST',
    body: JSON.stringify(category),
  })
}

export async function updateCategoryApi(category: Category) {
  await apiFetch(`/categories/${category.id}`, {
    method: 'PUT',
  })
}

export async function deleteCategoryApi(id: number) {
  await apiFetch(`/categories/${id}`, {
    method: 'DELETE',
  })
}
