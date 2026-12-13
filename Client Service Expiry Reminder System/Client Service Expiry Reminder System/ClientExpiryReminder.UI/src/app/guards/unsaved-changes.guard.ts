import { inject } from '@angular/core';
import { CanDeactivateFn } from '@angular/router';
import { ConfirmDialogService } from '../shared/components/confirm-dialog';

/** Implemented by pages with forms that can be left half-filled. */
export interface HasUnsavedChanges {
  hasUnsavedChanges(): boolean;
}

/** Asks before leaving a page with unsaved changes. */
export const unsavedChangesGuard: CanDeactivateFn<HasUnsavedChanges> = (component) => {
  if (!component.hasUnsavedChanges()) return true;

  return inject(ConfirmDialogService).confirm({
    title: 'Discard changes?',
    message: 'You have unsaved changes on this page. If you leave now, they will be lost.',
    confirmText: 'Discard',
    cancelText: 'Keep editing',
    danger: true,
  });
};
