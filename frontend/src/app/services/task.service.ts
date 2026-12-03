import { Injectable, inject } from '@angular/core';
import { HttpClient, HttpErrorResponse } from '@angular/common/http';
import { Observable, catchError, throwError } from 'rxjs';
import { environment } from '../../environments/environment';
import { BulkStatusError, Task, TaskCreateOrUpdate, TaskStatus } from '../models/task.model';

/**
 * Error from the API, keeping the HTTP status and, when the API sends them,
 * the server's current copy of the task (409 on update) or the per-task errors (bulk update).
 */
export class ApiError extends Error {
  constructor(
    message: string,
    readonly status: number,
    readonly code?: string,
    readonly current?: Task,
    readonly errors?: BulkStatusError[]
  ) {
    super(message);
  }

  get isVersionConflict(): boolean {
    return this.status === 409 && !!this.current;
  }
}

@Injectable({ providedIn: 'root' })
export class TaskService {
  private readonly http = inject(HttpClient);
  private readonly baseUrl = `${environment.apiBaseUrl}/api/tasks/`;

  getTasks(): Observable<Task[]> {
    return this.http.get<Task[]>(this.baseUrl).pipe(catchError(this.handleError));
  }

  getTask(id: number): Observable<Task> {
    return this.http.get<Task>(`${this.baseUrl}${id}/`).pipe(catchError(this.handleError));
  }

  createTask(task: TaskCreateOrUpdate): Observable<Task> {
    return this.http.post<Task>(this.baseUrl, task).pipe(catchError(this.handleError));
  }

  /** `version` is the one last read from the server; a stale one fails with a 409 ApiError. */
  updateTask(id: number, task: TaskCreateOrUpdate, version: number): Observable<Task> {
    return this.http
      .put<Task>(`${this.baseUrl}${id}/`, { ...task, version })
      .pipe(catchError(this.handleError));
  }

  /** Moves all the given tasks to one status. If any task can't be moved, none are. */
  bulkUpdateStatus(tasks: Task[], status: TaskStatus): Observable<Task[]> {
    const items = tasks.map(t => ({ id: t.id, version: t.version }));
    return this.http
      .patch<Task[]>(`${this.baseUrl}bulk-status`, { status, items })
      .pipe(catchError(this.handleError));
  }

  deleteTask(id: number): Observable<void> {
    return this.http.delete<void>(`${this.baseUrl}${id}/`).pipe(catchError(this.handleError));
  }

  private handleError(error: HttpErrorResponse) {
    let message = 'Request failed';
    const data = error.error;

    if (typeof data === 'string') {
      message = data;
    } else if (data?.detail) {
      message = String(data.detail);
    } else if (data?.dueDate) {
      message = Array.isArray(data.dueDate) ? data.dueDate.join(', ') : String(data.dueDate);
    } else if (error.message) {
      message = error.message;
    }

    return throwError(() => new ApiError(message, error.status, data?.code, data?.current, data?.errors));
  }
}
