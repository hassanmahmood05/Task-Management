import { Component, EventEmitter, Input, Output } from '@angular/core';
import { CommonModule, DatePipe } from '@angular/common';
import { Task } from '../../models/task.model';
import { isLocked } from '../../models/task-lifecycle';

@Component({
selector: 'app-task-list',
standalone: true,
imports: [CommonModule, DatePipe],
templateUrl: './task-list.component.html',
styleUrls: ['./task-list.component.css']
})
export class TaskListComponent {
@Input() tasks: Task[] = [];
@Input() loading = false;
@Output() edit = new EventEmitter<Task>();
@Output() delete = new EventEmitter<number>();
@Output() refresh = new EventEmitter<void>();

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
}
