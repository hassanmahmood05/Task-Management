export type TaskStatus = 'TODO' | 'IN_PROGRESS' | 'DONE';

export interface Task {
  id: number;
  title: string;
  description?: string | null;
  status: TaskStatus;
  dueDate?: string | null; // ISO date string
  readonly ownerId: string; // set by the server to the creator; only the owner can change the task
  version: number; // concurrency token from the server; never shown, sent back unchanged on update
}

export type TaskCreateOrUpdate = Omit<Task, 'id' | 'version' | 'ownerId'>;

/** Why one task in a bulk status update could not be changed. */
export interface BulkStatusError {
  id: number;
  code: string;
  detail: string;
}
