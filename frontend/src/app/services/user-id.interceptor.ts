import { HttpInterceptorFn } from '@angular/common/http';
import { environment } from '../../environments/environment';
import { Task } from '../models/task.model';

/** The user this app acts as. The API reads it from the X-User-Id header. */
export const currentUserId: string = environment.userId;

/** True if the current user owns the task; only the owner may change or delete it. */
export function isOwnedByCurrentUser(task: Task): boolean {
  return task.ownerId === currentUserId;
}

/** Sends the current user's id on every API request. */
export const userIdInterceptor: HttpInterceptorFn = (req, next) =>
  req.url.startsWith(environment.apiBaseUrl)
    ? next(req.clone({ setHeaders: { 'X-User-Id': currentUserId } }))
    : next(req);
