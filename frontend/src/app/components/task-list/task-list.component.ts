import { Component, EventEmitter, Input, OnChanges, Output, SimpleChanges } from '@angular/core';
import { CommonModule, DatePipe } from '@angular/common';
import { Task, TaskStatus } from '../../models/task.model';
import { allowedStatuses, isLocked } from '../../models/task-lifecycle';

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

  ngOnChanges(changes: SimpleChanges): void {
    // The list was reloaded or changed: start with nothing selected.
    if (changes['tasks']) {
      this.selectedIds.clear();
    }
  }

onEdit(t: Task) {
    if (this.isLocked(t)) return;
    this.edit.emit(t);
  }

  isLocked(task: Task): boolean {
    return isLocked(task.status);
  }

  onDelete(id: number) {
    if (confirm('Delete task?')) this.delete.emit(id);
  }

  onRefresh() {
    this.refresh.emit();
  }

  isOverdue(task: Task): boolean {
    if (!task.dueDate || task.status === 'DONE') return false;
    return new Date(task.dueDate).getTime() < new Date().getTime();
  }

  // ----- Selection (DONE tasks are locked, so they can't be selected) -----

  get selectableTasks(): Task[] {
    return this.tasks.filter(t => !this.isLocked(t));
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
