import { ChangeDetectionStrategy, Component, inject, OnInit, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { ADMIN_UI, AdminUiKey } from '../../../core/i18n/admin-ui-text';
import { AdminCompany } from '../../../core/models/admin-company.models';
import { AdminUserListItem } from '../../../core/models/admin-user.models';
import { AdminCompanyService } from '../../../core/services/admin-company.service';
import { AdminUserService } from '../../../core/services/admin-user.service';
import { LocaleService } from '../../../core/services/locale.service';
import { UiConfirmService } from '../../../shared/ui/ui-confirm.service';
import { UiToastService } from '../../../shared/ui/ui-toast.service';
import {
  UiActionMenuComponent,
  UiBadgeComponent,
  UiCellDirective,
  UiDataTableComponent,
  UiFormFieldComponent,
  UiModalComponent,
  UiPageHeaderComponent,
  type UiMenuItem,
  type UiTableColumn,
  UiAlertComponent,
} from '../../../shared/ui';
import { apiErrorMessage } from '../../../core/utils/api-error';

@Component({
  changeDetection: ChangeDetectionStrategy.OnPush,
  standalone: true,
  imports: [
    UiAlertComponent,
    FormsModule,
    UiPageHeaderComponent,
    UiDataTableComponent,
    UiCellDirective,
    UiModalComponent,
    UiFormFieldComponent,
    UiActionMenuComponent,
    UiBadgeComponent,
  ],
  templateUrl: './admin-users.component.html',
  styleUrl: './admin-users.component.css',
})
export class AdminUsersComponent implements OnInit {
  private readonly usersApi = inject(AdminUserService);
  private readonly companiesApi = inject(AdminCompanyService);
  readonly locale = inject(LocaleService);
  private readonly toast = inject(UiToastService);
  private readonly confirmDialog = inject(UiConfirmService);

  readonly items = signal<AdminUserListItem[]>([]);
  readonly companies = signal<AdminCompany[]>([]);
  readonly loading = signal(true);
  readonly error = signal<string | null>(null);
  readonly message = signal<string | null>(null);
  readonly showForm = signal(false);
  readonly saving = signal(false);
  readonly busyId = signal<string | null>(null);
  /** Id of the user being edited; null while creating. */
  readonly editingId = signal<string | null>(null);

  readonly passwordUser = signal<AdminUserListItem | null>(null);
  readonly passwordMessage = signal<string | null>(null);
  readonly savingPassword = signal(false);
  newPassword = '';

  email = '';
  name = '';
  password = '';
  phoneNumber = '';
  role = 'Customer';
  companyId: number | null = null;

  readonly roleOptions = ['Admin', 'Employee', 'Company', 'Customer'];

  t(key: AdminUiKey): string {
    return this.locale.pick(ADMIN_UI[key].en, ADMIN_UI[key].ar);
  }

  get cols(): UiTableColumn[] {
    return [
      { key: 'name', header: this.t('fullName'), sortable: true },
      { key: 'email', header: this.t('email'), hideOnMobile: true },
      { key: 'phoneNumber', header: this.t('phone'), hideOnMobile: true },
      { key: 'role', header: this.t('userRole') },
      { key: 'isActive', header: this.t('status') },
      { key: 'actions', header: '', noExport: true, hideable: false, width: '3.5rem', align: 'end', mobile: 'actions' },
    ];
  }

  ngOnInit(): void {
    this.load();
    this.companiesApi.list().subscribe({
      next: (list) => this.companies.set(list),
    });
  }

  load(): void {
    this.loading.set(true);
    this.error.set(null);
    this.usersApi.list().subscribe({
      next: (items) => {
        this.items.set(items);
        this.loading.set(false);
      },
      error: () => {
        this.error.set(this.t('loadUsersError'));
        this.loading.set(false);
      },
    });
  }

  rowMenu(user: AdminUserListItem): UiMenuItem[] {
    return [
      { id: 'edit', label: this.t('edit'), icon: 'edit' },
      { id: 'password', label: this.t('changePassword'), icon: 'lock_reset' },
      user.isActive
        ? { id: 'status', label: this.t('deactivate'), icon: 'block', danger: true, dividerBefore: true }
        : { id: 'status', label: this.t('activate'), icon: 'check_circle', dividerBefore: true },
    ];
  }

  onRowAction(id: string, user: AdminUserListItem): void {
    if (id === 'edit') this.openEdit(user);
    if (id === 'password') this.openPassword(user);
    if (id === 'status') void this.toggleStatus(user);
  }

  openCreate(): void {
    this.editingId.set(null);
    this.email = '';
    this.name = '';
    this.password = '';
    this.phoneNumber = '';
    this.role = 'Customer';
    this.companyId = null;
    this.message.set(null);
    this.showForm.set(true);
  }

  openEdit(user: AdminUserListItem): void {
    this.editingId.set(user.id);
    this.email = user.email;
    this.name = user.name;
    this.password = '';
    this.phoneNumber = user.phoneNumber ?? '';
    this.role = user.roles[0] ?? 'Customer';
    this.companyId = user.companyId ?? null;
    this.message.set(null);
    this.showForm.set(true);
  }

  cancelForm(): void {
    this.showForm.set(false);
  }

  isCompanyRole(): boolean {
    return this.role === 'Company';
  }

  primaryRole(user: AdminUserListItem): string {
    return user.roles[0] ?? '—';
  }

  submit(): void {
    const editingId = this.editingId();
    if (!this.email.trim() || !this.name.trim() || (!editingId && !this.password.trim())) {
      this.message.set(this.t('userRequiredFields'));
      return;
    }
    if (this.isCompanyRole() && !this.companyId) {
      this.message.set(this.t('companyRequiredForRole'));
      return;
    }

    this.saving.set(true);
    this.message.set(null);

    const body = {
      email: this.email.trim(),
      name: this.name.trim(),
      phoneNumber: this.phoneNumber.trim() || undefined,
      role: this.role,
      companyId: this.isCompanyRole() ? (this.companyId ?? undefined) : undefined,
    };

    const onError = (err: unknown) => {
      this.message.set(apiErrorMessage(err, this.t('saveFailed')));
      this.saving.set(false);
    };

    if (editingId) {
      this.usersApi.update(editingId, body).subscribe({
        next: (updated) => {
          this.items.update((list) => list.map((u) => (u.id === updated.id ? updated : u)));
          this.showForm.set(false);
          this.saving.set(false);
          this.toast.success(this.t('userUpdated'));
        },
        error: onError,
      });
      return;
    }

    this.usersApi.create({ ...body, password: this.password }).subscribe({
      next: (res) => {
        this.showForm.set(false);
        this.saving.set(false);
        this.toast.success(res.message || this.t('userCreated'));
        this.load();
      },
      error: onError,
    });
  }

  openPassword(user: AdminUserListItem): void {
    this.newPassword = '';
    this.passwordMessage.set(null);
    this.passwordUser.set(user);
  }

  closePassword(): void {
    this.passwordUser.set(null);
  }

  submitPassword(): void {
    const user = this.passwordUser();
    if (!user) return;
    if (!this.newPassword.trim()) {
      this.passwordMessage.set(this.t('passwordRequired'));
      return;
    }
    this.savingPassword.set(true);
    this.passwordMessage.set(null);
    this.usersApi.setPassword(user.id, this.newPassword).subscribe({
      next: () => {
        this.savingPassword.set(false);
        this.passwordUser.set(null);
        this.toast.success(this.t('passwordUpdated'));
      },
      error: (err) => {
        this.passwordMessage.set(apiErrorMessage(err, this.t('saveFailed')));
        this.savingPassword.set(false);
      },
    });
  }

  async toggleStatus(user: AdminUserListItem): Promise<void> {
    const activate = !user.isActive;
    if (!activate) {
      const ok = await this.confirmDialog.ask({
        title: this.t('confirmDeactivateUser'),
        message: `${user.name} (${user.email}). ${this.t('deactivateUserMessage')}`,
        confirmLabel: this.t('deactivate'),
        danger: true,
        icon: 'block',
      });
      if (!ok) return;
    }

    this.busyId.set(user.id);
    this.usersApi.setStatus(user.id, activate).subscribe({
      next: () => {
        this.items.update((list) =>
          list.map((u) => (u.id === user.id ? { ...u, isActive: activate } : u))
        );
        this.toast.success(this.t(activate ? 'userActivated' : 'userDeactivated'));
        this.busyId.set(null);
      },
      error: (err) => {
        this.toast.error(apiErrorMessage(err, this.t('actionFailed')));
        this.busyId.set(null);
      },
    });
  }
}
