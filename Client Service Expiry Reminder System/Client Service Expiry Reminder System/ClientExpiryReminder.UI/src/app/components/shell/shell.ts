import { ChangeDetectionStrategy, Component, inject, viewChild } from '@angular/core';
import { MatButtonModule } from '@angular/material/button';
import { MatIconModule } from '@angular/material/icon';
import { MatListModule } from '@angular/material/list';
import { MatProgressBarModule } from '@angular/material/progress-bar';
import { MatSidenav, MatSidenavModule } from '@angular/material/sidenav';
import { MatToolbarModule } from '@angular/material/toolbar';
import { MatTooltipModule } from '@angular/material/tooltip';
import { RouterLink, RouterLinkActive, RouterOutlet } from '@angular/router';
import { COMPANY, COMPANY_ADDRESS } from '../../core/company';
import { environment } from '../../../environments/environment';
import { LoadingService } from '../../core/services/loading.service';
import { ViewportService } from '../../core/services/viewport.service';

interface NavItem {
  path: string;
  label: string;
  icon: string;
}

/** App layout: sidebar (hamburger menu below 960px), toolbar, global progress bar. */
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
    MatTooltipModule,
  ],
  templateUrl: './shell.html',
  styleUrl: './shell.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class Shell {
  protected readonly viewport = inject(ViewportService);
  protected readonly loading = inject(LoadingService);
  protected readonly appName = environment.appName;
  protected readonly company = COMPANY;
  protected readonly companyAddress = COMPANY_ADDRESS;

  private readonly drawer = viewChild.required<MatSidenav>('drawer');

  protected readonly navItems: readonly NavItem[] = [
    { path: '/dashboard', label: 'Dashboard', icon: 'dashboard' },
    { path: '/inquiries', label: 'Inquiries', icon: 'contact_phone' },
    { path: '/clients', label: 'Client Management', icon: 'groups' },
    { path: '/reports', label: 'Expiry Reports', icon: 'event_busy' },
    { path: '/greetings', label: 'Greetings', icon: 'celebration' },
    { path: '/notifications', label: 'Notification History', icon: 'notifications' },
    { path: '/settings', label: 'Settings', icon: 'settings' },
  ];

  protected closeIfCompact(): void {
    if (this.viewport.isCompact()) void this.drawer().close();
  }
}
