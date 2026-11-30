import { TaskStatus } from './task.model';

// Mirrors backend/Models/TaskLifecycle.cs: TODO -> IN_PROGRESS -> DONE, and DONE is locked.
// The API is the source of truth; this only keeps the UI from offering invalid choices.

export const INITIAL_STATUS: TaskStatus = 'TODO';

const NEXT_STATUS: Record<TaskStatus, TaskStatus | null> = {
  TODO: 'IN_PROGRESS',
  IN_PROGRESS: 'DONE',
  DONE: null
};

export function isLocked(status: TaskStatus): boolean {
  return status === 'DONE';
}

/** Statuses a task may be saved with: its current one plus the next step. */
export function allowedStatuses(current: TaskStatus): TaskStatus[] {
  if (isLocked(current)) {
    return [current];
  }

  const next = NEXT_STATUS[current];
  return next ? [current, next] : [current];
}
