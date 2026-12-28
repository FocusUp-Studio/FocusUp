import type { Task } from '@/types/task.ts'
import { apiFetch } from '@/api/api.ts'
import type { CreateTaskType } from '@/types/createTaskType.ts'
import type { UpdateTask } from '@/types/updateTask.ts'
import type { TaskCompleteType } from '@/types/taskComplete.ts'

export async function createTaskApi(task: CreateTaskType): Promise<number> {
  return await apiFetch('/tasks', {
    method: 'POST',
    body: JSON.stringify(task),
  })
}

export async function updateTaskApi(taskId: number, task: UpdateTask): Promise<Task> {
  return await apiFetch(`/tasks/${taskId}`, {
    method: 'PUT',
    body: JSON.stringify(task),
  })
}

export async function deleteTaskApi(id: number): Promise<void> {
  await apiFetch(`/tasks/${id}`, {
    method: 'DELETE',
  })
}

export async function getAllTasksApi(): Promise<Task[]> {
  return await apiFetch('/tasks', {
    method: 'GET',
  })
}

export async function getTaskByIdApi(id: number): Promise<Task> {
  return await apiFetch(`/tasks/${id}`, {
    method: 'GET',
  })
}

export async function completeTaskApi(id: number): Promise<TaskCompleteType> {
  return await apiFetch(`/tasks/${id}/complete`, {
    method: 'POST',
  })
}
