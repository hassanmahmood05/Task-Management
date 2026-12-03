import { Component, EventEmitter, Input, OnChanges, Output, SimpleChanges } from '@angular/core';
import { CommonModule } from '@angular/common';
import { FormBuilder, FormGroup, ReactiveFormsModule, Validators } from '@angular/forms';
import { Task, TaskCreateOrUpdate, TaskStatus } from '../../models/task.model';
import { allowedStatuses, INITIAL_STATUS } from '../../models/task-lifecycle';

@Component({
  selector: 'app-task-form',
  standalone: true,
  imports: [CommonModule, ReactiveFormsModule],
  templateUrl: './task-form.component.html',
  styleUrls: ['./task-form.component.css']
})
export class TaskFormComponent implements OnChanges {
  @Input() initialTask: Task | null = null;
  @Output() submitTask = new EventEmitter<TaskCreateOrUpdate>();
  @Output() cancelEdit = new EventEmitter<void>();

  form: FormGroup;

  /** New tasks always start as TODO; existing ones may keep their status or move one step forward. */
  get statuses(): TaskStatus[] {
    return this.initialTask ? allowedStatuses(this.initialTask.status) : [INITIAL_STATUS];
  }

  constructor(private fb: FormBuilder) {
    this.form = this.fb.group({
      title: ['', Validators.required],
      description: [''],
      status: ['TODO', Validators.required],
      dueDate: ['']
    });
  }

  ngOnChanges(changes: SimpleChanges): void {
    if (!changes['initialTask']) {
      return;
    }

    const task = this.initialTask;

    if (task) {
      this.form.patchValue({
        title: task.title ?? '',
        description: task.description ?? '',
        status: task.status ?? 'TODO',
        dueDate: this.toDateTimeLocalValue(task.dueDate)
      });
      return;
    }

    this.resetForm();
  }

  get hasTitleError(): boolean {
    const title = (this.form.get('title')?.value as string | null) ?? '';
    return !title.trim();
  }

  get hasPastDueDateError(): boolean {
    const dueDate = (this.form.get('dueDate')?.value as string | null) ?? '';
    const status = (this.form.get('status')?.value as TaskStatus | null) ?? 'TODO';

    if (!dueDate || status === 'DONE') {
      return false;
    }

    // Same rule as the API: an overdue task can be edited if its due date is not changed.
    if (this.initialTask && dueDate === this.toDateTimeLocalValue(this.initialTask.dueDate)) {
      return false;
    }

    return new Date(dueDate).getTime() < new Date().getTime();
  }

  onSubmit(): void {
    if (this.hasTitleError || this.hasPastDueDateError) {
      return;
    }

    const title = ((this.form.get('title')?.value as string | null) ?? '').trim();
    const descriptionValue = ((this.form.get('description')?.value as string | null) ?? '').trim();
    const status = ((this.form.get('status')?.value as TaskStatus | null) ?? 'TODO');
    const dueDate = (this.form.get('dueDate')?.value as string | null) ?? '';

    const payload: TaskCreateOrUpdate = {
      title,
      description: descriptionValue ? descriptionValue : null,
      status,
      dueDate: dueDate ? new Date(dueDate).toISOString() : null
    };

    this.submitTask.emit(payload);

    if (!this.initialTask) {
      this.resetForm();
    }
  }

  onCancel(): void {
    this.cancelEdit.emit();
  }

  private resetForm(): void {
    this.form.reset({
      title: '',
      description: '',
      status: 'TODO',
      dueDate: ''
    });
  }

  // The API sends UTC (e.g. "2026-12-01T09:30:00Z"), but the date picker shows local time
  // ("2026-12-01T14:30" in UTC+5). Shift by the time zone offset, then take the first 16 characters.
  private toDateTimeLocalValue(value?: string | null): string {
    if (!value) {
      return '';
    }

    const date = new Date(value);
    date.setMinutes(date.getMinutes() - date.getTimezoneOffset());
    return date.toISOString().slice(0, 16);
  }
}
