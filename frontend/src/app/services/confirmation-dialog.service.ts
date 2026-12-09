import { Injectable } from '@angular/core';
import { MatDialog, MatDialogRef } from '@angular/material/dialog';
import {
  ConfirmationDialogComponent,
  ConfirmationDialogData
} from '../components/confirmation-dialog/confirmation-dialog';

@Injectable({ providedIn: 'root' })
export class ConfirmationDialogService {
  constructor(private dialog: MatDialog) {}

  openDialog(headerText: string, bodyText: string): MatDialogRef<ConfirmationDialogComponent, boolean> {
    const data: ConfirmationDialogData = { headerText, bodyText };

    return this.dialog.open(ConfirmationDialogComponent, {
      width: '400px',
      panelClass: 'confirmation-dialog-panel',
      autoFocus: 'first-tabbable',
      restoreFocus: true,
      data
    });
  }
}
