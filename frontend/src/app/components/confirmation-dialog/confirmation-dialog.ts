import { Component, Inject } from '@angular/core';
import { ESCAPE, hasModifierKey } from '@angular/cdk/keycodes';
import { MAT_DIALOG_DATA, MatDialogModule, MatDialogRef } from '@angular/material/dialog';
import { filter } from 'rxjs';

export interface ConfirmationDialogData {
  headerText: string;
  bodyText: string;
}

@Component({
  selector: 'app-confirmation-dialog',
  standalone: true,
  imports: [MatDialogModule],
  templateUrl: './confirmation-dialog.html',
  styleUrls: ['./confirmation-dialog.css']
})
export class ConfirmationDialogComponent {
  constructor(
    private dialogRef: MatDialogRef<ConfirmationDialogComponent, boolean>,
    @Inject(MAT_DIALOG_DATA) public data: ConfirmationDialogData
  ) {
    // Material would close on Escape / backdrop with `undefined`; close with `false` instead,
    // so afterClosed() is always true (Confirm) or false (anything else).
    dialogRef.disableClose = true;

    dialogRef.backdropClick().subscribe(() => this.onCancel());

    dialogRef.keydownEvents()
      .pipe(filter(event => event.keyCode === ESCAPE && !hasModifierKey(event)))
      .subscribe(event => {
        event.preventDefault();
        this.onCancel();
      });
  }

  onConfirm(): void {
    this.dialogRef.close(true);
  }

  onCancel(): void {
    this.dialogRef.close(false);
  }
}
