import { Component, OnInit } from '@angular/core';
import { CommonModule } from '@angular/common';
import { ApiError, TaskService } from './services/task.service';
import { Task, TaskCreateOrUpdate } from './models/task.model';
import { isLocked } from './models/task-lifecycle';
import { TaskFormComponent } from './components/task-form/task-form.component';
import { BulkStatusChange, TaskListComponent } from './components/task-list/task-list.component';

@Component({
selector: 'app-root',
standalone: true,
imports: [CommonModule, TaskFormComponent, TaskListComponent],
templateUrl: './app.component.html',
styleUrls: ['./app.component.css']
})
export class AppComponent implements OnInit {
tasks: Task[] = [];
loading = false;
editingTask: Task | null = null;
error: string | null = null;
/** Server's copy of the task after a save hit a version conflict; the form keeps what the user typed. */
conflictTask: Task | null = null;
/** One line per task that blocked the last bulk status update. */
bulkErrors: string[] = [];

constructor(private svc: TaskService) {}

  ngOnInit() {
    this.loadTasks();
  }

  loadTasks() {
    this.loading = true;
    this.error = null;

    this.svc.getTasks().subscribe({
      next: data => {
        this.tasks = data;
        this.loading = false;
      },
      error: err => {
        this.error = err?.message ?? 'Failed to load tasks';
        this.loading = false;
      }
    });
  }

  handleCreateOrUpdate(taskInput: TaskCreateOrUpdate) {
    this.error = null;
    this.conflictTask = null;

    if (this.editingTask) {
      this.svc.updateTask(this.editingTask.id, taskInput, this.editingTask.version).subscribe({
        next: updated => {
          this.replaceTask(updated);
          this.editingTask = null;
        },
        error: err => {
          if (err instanceof ApiError && err.isVersionConflict) {
            this.onVersionConflict(err.current!, err.message);
            return;
          }
          this.error = err?.message ?? 'Failed to save task';
        }
      });
    } else {
      this.svc.createTask(taskInput).subscribe({
        next: created => {
          this.tasks = [...this.tasks, created];
        },
        error: err => {
          this.error = err?.message ?? 'Failed to save task';
        }
      });
    }
  }

  onEdit(task: Task) {
    this.error = null;
    this.conflictTask = null;
    this.editingTask = task;
  }

  /** Discards the user's unsaved edits and continues from the server's latest copy. */
  loadLatestVersion() {
    const latest = this.conflictTask;
    if (!latest) return;

    this.conflictTask = null;
    this.error = null;
    this.editingTask = latest;
  }

  private onVersionConflict(current: Task, message: string) {
    // The list shows the server's copy straight away; the form keeps the user's typed values.
    this.replaceTask(current);

    if (isLocked(current.status)) {
      // Someone completed it meanwhile, so it can no longer be edited at all.
      this.editingTask = null;
      this.error = 'This task was completed by someone else and can no longer be edited.';
      return;
    }

    this.conflictTask = current;
    this.error = message;
  }

  private replaceTask(task: Task) {
    this.tasks = this.tasks.map(t => t.id === task.id ? task : t);
  }

  onDelete(id: number) {
    this.error = null;

    this.svc.deleteTask(id).subscribe({
      next: () => {
        this.tasks = this.tasks.filter(t => t.id !== id);
        if (this.editingTask && this.editingTask.id === id) {
          this.editingTask = null;
        }
      },
      error: err => {
        this.error = err?.message ?? 'Failed to delete task';
      }
    });
  }

  onRefresh() {
    this.bulkErrors = [];
    this.loadTasks();
  }

  onBulkStatus(change: BulkStatusChange) {
    this.error = null;
    this.bulkErrors = [];

    this.svc.bulkUpdateStatus(change.tasks, change.status).subscribe({
      next: updatedTasks => {
        updatedTasks.forEach(t => this.replaceTask(t));

        // If one of them was open in the form, its version is now old: close the form.
        if (this.editingTask && updatedTasks.some(t => t.id === this.editingTask!.id)) {
          this.editingTask = null;
        }
      },
      error: err => {
        this.error = err?.message ?? 'Failed to update tasks';

        // Show which tasks blocked the update, by title.
        const errors = err instanceof ApiError ? err.errors ?? [] : [];
        this.bulkErrors = errors.map(e => {
          const title = this.tasks.find(t => t.id === e.id)?.title ?? `Task ${e.id}`;
          return `${title}: ${e.detail}`;
        });

        if (err instanceof ApiError && err.status === 409) {
          this.bulkErrors.push('Click Refresh to load the latest tasks, then try again.');
        }
      }
    });
  }

  onCancelEdit() {
    this.editingTask = null;
    this.conflictTask = null;
    this.error = null;
  }
}
