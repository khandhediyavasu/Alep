import { ChangeDetectionStrategy, Component, computed, DestroyRef, inject, OnInit, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { MatButtonModule } from '@angular/material/button';
import { MatDialog } from '@angular/material/dialog';
import { MatIconModule } from '@angular/material/icon';
import { MatProgressSpinnerModule } from '@angular/material/progress-spinner';
import { MatTableModule } from '@angular/material/table';
import { MatTooltipModule } from '@angular/material/tooltip';
import { filter, finalize } from 'rxjs';
import { AuthService } from '../../core/services/auth.service';
import { ViewportService } from '../../core/services/viewport.service';
import { toApiError } from '../../core/utils/api-utils';
import { AppUser } from '../../models/auth.models';
import { UserApiService } from '../../services/user-api.service';
import { PageHeader } from '../../shared/components/page-header';
import { PasswordDialogService } from '../../shared/components/password-dialog';
import { TimestampPipe } from '../../shared/pipes/display.pipes';
import { UserDialog, UserDialogData } from './user-dialog';

/** /users (super admins only): add people, change their role, turn sign-in on or off, reset passwords. */
@Component({
  selector: 'app-users',
  imports: [
    MatTableModule,
    MatButtonModule,
    MatIconModule,
    MatTooltipModule,
    MatProgressSpinnerModule,
    PageHeader,
    TimestampPipe,
  ],
  templateUrl: './users.html',
  styles: `
    .person { display: flex; align-items: center; gap: 12px; padding: 4px 0; }
    .person-initial { display: grid; flex: none; place-items: center; width: 38px; height: 38px; border-radius: 50%;
      background: var(--brand-100); color: var(--brand-800); font-weight: 700; }
    .is-off .person-initial { background: #e9ece7; color: var(--app-muted); }
    .role-chip { display: inline-flex; align-items: center; gap: 5px; padding: 3px 10px 3px 8px; border-radius: 8px;
      background: var(--brand-50); color: var(--brand-800); font-size: 0.8rem; font-weight: 600; }
    .role-chip mat-icon { font-size: 16px; }
  `,
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class Users implements OnInit {
  private readonly api = inject(UserApiService);
  private readonly dialog = inject(MatDialog);
  private readonly passwords = inject(PasswordDialogService);
  private readonly viewport = inject(ViewportService);
  private readonly destroyRef = inject(DestroyRef);

  protected readonly currentUser = inject(AuthService).user;
  protected readonly users = signal<AppUser[]>([]);
  protected readonly loading = signal(false);
  protected readonly error = signal<string | null>(null);
  protected readonly columns = computed(() =>
    this.viewport.isPhone() ? ['name', 'status', 'actions'] : ['name', 'role', 'status', 'lastLogin', 'actions'],
  );

  ngOnInit(): void {
    this.load();
  }

  protected load(): void {
    this.loading.set(true);
    this.error.set(null);
    this.api
      .getUsers()
      .pipe(
        finalize(() => this.loading.set(false)),
        takeUntilDestroyed(this.destroyRef),
      )
      .subscribe({
        next: (users) => this.users.set(users),
        error: (error: unknown) => this.error.set(toApiError(error).message),
      });
  }

  protected edit(user: AppUser | null): void {
    this.dialog
      .open<UserDialog, UserDialogData, boolean>(UserDialog, { data: { user }, width: '480px', maxWidth: '92vw' })
      .afterClosed()
      .pipe(filter(Boolean), takeUntilDestroyed(this.destroyRef))
      .subscribe(() => this.load());
  }

  protected changePassword(user: AppUser): void {
    if (user.id === this.currentUser()?.id) this.passwords.changeOwn();
    else this.passwords.resetFor(user);
  }
}
