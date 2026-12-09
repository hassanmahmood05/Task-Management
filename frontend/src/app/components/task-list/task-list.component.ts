import { Component, EventEmitter, Input, OnChanges, Output, SimpleChanges } from '@angular/core';
import { CommonModule, DatePipe } from '@angular/common';
import { Task, TaskStatus } from '../../models/task.model';
import { allowedStatuses, isLocked } from '../../models/task-lifecycle';
import { isOwnedByCurrentUser } from '../../services/user-id.interceptor';
import { ConfirmationDialogService } from '../../services/confirmation-dialog.service';

/** What the list asks the app to do when the user clicks "Move". */
export interface BulkStatusChange {
  tasks: Task[];
  status: TaskStatus;
}

@Component({
selector: 'app-task-list',
standalone: true,
imports: [CommonModule, DatePipe],
templateUrl: './task-list.component.html',
styleUrls: ['./task-list.component.css']
})
export class TaskListComponent implements OnChanges {
@Input() tasks: Task[] = [];
@Input() loading = false;
@Output() edit = new EventEmitter<Task>();
@Output() delete = new EventEmitter<number>();
@Output() refresh = new EventEmitter<void>();
@Output() bulkStatus = new EventEmitter<BulkStatusChange>();

  /** IDs of the ticked tasks. */
  selectedIds = new Set<number>();

  private dialogOpen = false;

  constructor(private confirmationDialogService: ConfirmationDialogService) {}

  ngOnChanges(changes: SimpleChanges): void {
    // The list was reloaded or changed: start with nothing selected.
    if (changes['tasks']) {
      this.selectedIds.clear();
    }
  }

onEdit(t: Task) {
    if (!this.canChange(t)) return;
    this.edit.emit(t);
  }

  isLocked(task: Task): boolean {
    return isLocked(task.status);
  }

  isMine(task: Task): boolean {
    return isOwnedByCurrentUser(task);
  }

  /** Only the owner can change a task, and DONE tasks are locked for everyone. */
  canChange(task: Task): boolean {
    return this.isMine(task) && !this.isLocked(task);
  }

  /** Why a task can't be changed (for tooltips), or null if it can. */
  lockReason(task: Task): string | null {
    if (!this.isMine(task)) return `Only ${task.ownerId} can change this task`;
    if (this.isLocked(task)) return 'Completed tasks are locked';
    return null;
  }

  onDelete(task: Task) {
    if (!this.isMine(task) || this.dialogOpen) return;

    this.dialogOpen = true;
    const dialogRef = this.confirmationDialogService.openDialog(
      'Confirm Delete',
      'Are you sure you want to delete this task?'
    );

    dialogRef.afterClosed().subscribe(confirmed => {
      this.dialogOpen = false;
      if (confirmed) {
        this.delete.emit(task.id);
      }
    });
  }

  onRefresh() {
    this.refresh.emit();
  }

  isOverdue(task: Task): boolean {
    if (!task.dueDate || task.status === 'DONE') return false;
    return new Date(task.dueDate).getTime() < new Date().getTime();
  }

  // ----- Selection (only your own, unlocked tasks can be selected) -----

  get selectableTasks(): Task[] {
    return this.tasks.filter(t => this.canChange(t));
  }

  get selectedTasks(): Task[] {
    return this.tasks.filter(t => this.selectedIds.has(t.id));
  }

  get allSelected(): boolean {
    return this.selectableTasks.length > 0 && this.selectedIds.size === this.selectableTasks.length;
  }

  toggleTask(task: Task) {
    if (this.selectedIds.has(task.id)) {
      this.selectedIds.delete(task.id);
    } else {
      this.selectedIds.add(task.id);
    }
  }

  toggleAll() {
    if (this.allSelected) {
      this.selectedIds.clear();
    } else {
      this.selectableTasks.forEach(t => this.selectedIds.add(t.id));
    }
  }

  /**
   * Statuses the selected tasks can be moved to: the move must be allowed for every
   * selected task, and must actually change at least one of them.
   * Example: one TODO + one IN_PROGRESS task -> only IN_PROGRESS is offered.
   */
  get moveOptions(): TaskStatus[] {
    const selected = this.selectedTasks;
    const all: TaskStatus[] = ['TODO', 'IN_PROGRESS', 'DONE'];

    return all.filter(status =>
      selected.every(t => allowedStatuses(t.status).includes(status)) &&
      selected.some(t => t.status !== status)
    );
  }

  onMove(status: string) {
    if (!status) return;
    this.bulkStatus.emit({ tasks: this.selectedTasks, status: status as TaskStatus });
  }
}
