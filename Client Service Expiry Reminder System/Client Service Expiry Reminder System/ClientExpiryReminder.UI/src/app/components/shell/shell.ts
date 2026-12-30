import { afterNextRender, ChangeDetectionStrategy, Component, computed, inject, viewChild } from '@angular/core';
import { MatButtonModule } from '@angular/material/button';
import { MatIconModule } from '@angular/material/icon';
import { MatListModule } from '@angular/material/list';
import { MatMenuModule } from '@angular/material/menu';
import { MatProgressBarModule } from '@angular/material/progress-bar';
import { MatSidenav, MatSidenavModule } from '@angular/material/sidenav';
import { MatToolbarModule } from '@angular/material/toolbar';
import { RouterLink, RouterLinkActive, RouterOutlet } from '@angular/router';
import { COMPANY, COMPANY_ADDRESS } from '../../core/company';
import { environment } from '../../../environments/environment';
import { AuthService } from '../../core/services/auth.service';
import { InstallService } from '../../core/services/install.service';
import { LoadingService } from '../../core/services/loading.service';
import { PushService } from '../../core/services/push.service';
import { ViewportService } from '../../core/services/viewport.service';
import { PasswordDialogService } from '../../shared/components/password-dialog';

interface NavItem {
  path: string;
  label: string;
  icon: string;
  superAdminOnly?: boolean;
}

/** Layout for signed-in users: sidebar (hamburger menu below 960px), toolbar with account menu, global progress bar. */
@Component({
  selector: 'app-shell',
  imports: [
    RouterOutlet,
    RouterLink,
    RouterLinkActive,
    MatSidenavModule,
    MatToolbarModule,
    MatListModule,
    MatIconModule,
    MatButtonModule,
    MatProgressBarModule,
    MatMenuModule,
  ],
  templateUrl: './shell.html',
  styleUrl: './shell.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class Shell {
  private readonly auth = inject(AuthService);
  private readonly passwords = inject(PasswordDialogService);
  protected readonly viewport = inject(ViewportService);
  protected readonly loading = inject(LoadingService);
  protected readonly install = inject(InstallService);
  protected readonly appName = environment.appName;
  protected readonly company = COMPANY;
  protected readonly companyAddress = COMPANY_ADDRESS;

  private readonly drawer = viewChild.required<MatSidenav>('drawer');

  protected readonly user = this.auth.user;
  protected readonly initial = computed(() => this.user()?.fullName.trim().charAt(0).toUpperCase() ?? '');

  private readonly allNavItems: readonly NavItem[] = [
    { path: '/dashboard', label: 'Dashboard', icon: 'dashboard' },
    { path: '/inquiries', label: 'Inquiries', icon: 'contact_phone' },
    { path: '/clients', label: 'Client Management', icon: 'groups' },
    { path: '/reports', label: 'Expiry Reports', icon: 'event_busy' },
    { path: '/greetings', label: 'Greetings', icon: 'celebration' },
    { path: '/notifications', label: 'Notification History', icon: 'notifications' },
    { path: '/settings', label: 'Settings', icon: 'settings' },
    { path: '/users', label: 'Users', icon: 'manage_accounts', superAdminOnly: true },
  ];
  protected readonly navItems = computed(() =>
    this.allNavItems.filter((item) => !item.superAdminOnly || this.auth.isSuperAdmin()),
  );

  constructor() {
    const push = inject(PushService);
    this.auth.refreshUser();

    // After the first screen is up: check push, and refresh this device's registration if it is on.
    afterNextRender(() => void push.init());
  }

  protected changePassword(): void {
    this.passwords.changeOwn();
  }

  protected signOut(): void {
    void this.auth.signOut();
  }

  protected closeIfCompact(): void {
    if (this.viewport.isCompact()) void this.drawer().close();
  }
}
