import { ChangeDetectionStrategy, Component, computed, inject, OnInit, signal, viewChild } from '@angular/core';
import { FormsModule, NgForm } from '@angular/forms';
import { Params } from '@angular/router';
import { tap } from 'rxjs';
import { HasUnsavedChanges } from '../../../core/guards/unsaved-changes.guard';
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
  type UiTableTab,
  type UiTableColumn,
  UiAlertComponent,
} from '../../../shared/ui';
import { apiErrorMessage } from '../../../core/utils/api-error';
import { ListQuery } from '../../../core/utils/list-query';
import { FormPanel } from '../form-panel';
import { PagedListPage } from '../paged-list-page';
import { roleLabel } from '../role-label';

/** TEMPORARY: set to true to show "Delete permanently" in the row menu again. */
const SHOW_HARD_DELETE = false;

type UsersTab = 'admins' | 'customers';

const isCustomerRole = (role: string): boolean => role.toLowerCase() === 'customer';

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
export class AdminUsersComponent extends PagedListPage<AdminUserListItem> implements OnInit, HasUnsavedChanges {
  private readonly usersApi = inject(AdminUserService);
  private readonly companiesApi = inject(AdminCompanyService);
  readonly locale = inject(LocaleService);
  private readonly toast = inject(UiToastService);
  private readonly confirmDialog = inject(UiConfirmService);

  /** The first form on the page: create and edit. */
  private readonly form = viewChild(NgForm);
  readonly panel = new FormPanel(this.form);
  readonly companies = signal<AdminCompany[]>([]);
  readonly message = signal<string | null>(null);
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
  role = '';
  /** The role the edited person has now. */
  private savedRole = '';
  companyId: number | null = null;

  /** Role names read from the AspNetRoles table. */
  readonly roles = signal<string[]>([]);

  /** "Admins" = every back-office role (Admin, Employee, Company); "Customers" = shoppers. */
  readonly view = signal<UsersTab>('admins');
  private readonly counts = signal<{ admins: number; customers: number } | null>(null);

  readonly tabs = computed<UiTableTab[]>(() => [
    { value: 'admins', label: this.t('usersTabAdmins'), count: this.counts()?.admins ?? null },
    { value: 'customers', label: this.t('usersTabCustomers'), count: this.counts()?.customers ?? null },
  ]);

  onTab(value: string): void {
    this.view.set(value === 'customers' ? 'customers' : 'admins');
    this.reload();
  }

  t(key: AdminUiKey): string {
    return this.locale.pick(ADMIN_UI[key].en, ADMIN_UI[key].ar);
  }

  get cols(): UiTableColumn[] {
    return [
      { key: 'name', header: this.t('fullName'), sortable: true },
      { key: 'email', header: this.t('email'), sortable: true, hideOnMobile: true },
      { key: 'phoneNumber', header: this.t('phone'), hideOnMobile: true },
      { key: 'role', header: this.t('userRole') },
      { key: 'isActive', header: this.t('status') },
      { key: 'actions', header: '', noExport: true, hideable: false, width: '3.5rem', align: 'end', mobile: 'actions' },
    ];
  }

  ngOnInit(): void {
    this.restore(['name', 'email']);
    if (this.url.params.get('group') === 'customers') this.view.set('customers');
    this.load();
    this.usersApi.roles().subscribe({
      next: (roles) => this.roles.set(roles),
      error: (err) => this.toast.failure(err, this.t('actionFailed')),
    });
    this.companiesApi.list().subscribe({
      next: (list) => this.companies.set(list),
    });
  }

  protected fetch(query: ListQuery) {
    return this.usersApi
      .list(this.view() === 'customers' ? 'customers' : 'staff', query)
      .pipe(tap((res) => this.counts.set({ admins: res.staffCount, customers: res.customerCount })));
  }

  protected loadErrorText(): string {
    return this.t('loadUsersError');
  }

  protected urlFilters(): Params {
    return { group: this.view() === 'customers' ? 'customers' : null };
  }

  hasUnsavedChanges(): boolean {
    return this.panel.dirty();
  }

  rowMenu(user: AdminUserListItem): UiMenuItem[] {
    return [
      { id: 'edit', label: this.t('edit'), icon: 'edit' },
      { id: 'password', label: this.t('changePassword'), icon: 'lock_reset' },
      user.isActive
        ? { id: 'status', label: this.t('deactivate'), icon: 'block', danger: true, dividerBefore: true }
        : { id: 'status', label: this.t('activate'), icon: 'check_circle', dividerBefore: true },
      // TEMPORARY: hard delete for cleaning up accounts. Hidden unless the flag is on.
      ...(SHOW_HARD_DELETE
        ? [{ id: 'delete', label: this.t('deleteUserPermanently'), icon: 'delete_forever', danger: true }]
        : []),
    ];
  }

  onRowAction(id: string, user: AdminUserListItem): void {
    if (id === 'edit') this.openEdit(user);
    if (id === 'password') this.openPassword(user);
    if (id === 'status') void this.toggleStatus(user);
    if (id === 'delete') void this.hardDelete(user);
  }

  async hardDelete(user: AdminUserListItem): Promise<void> {
    const ok = await this.confirmDialog.ask({
      title: this.t('confirmDeleteUser'),
      message: `${user.name} (${user.email}). ${this.t('deleteUserMessage')}`,
      confirmLabel: this.t('deleteUserPermanently'),
      requireText: user.email,
      danger: true,
      icon: 'delete_forever',
    });
    if (!ok) return;

    this.busyId.set(user.id);
    this.usersApi.hardDelete(user.id).subscribe({
      next: () => {
        this.toast.success(this.t('userDeleted'));
        this.busyId.set(null);
        this.load();
      },
      error: (err) => {
        this.toast.failure(err, this.t('actionFailed'));
        this.busyId.set(null);
      },
    });
  }

  openCreate(): void {
    this.editingId.set(null);
    this.email = '';
    this.name = '';
    this.password = '';
    this.phoneNumber = '';
    // The role with the fewest rights: a new Admin is somebody's deliberate choice.
    const wanted = this.view() === 'customers' ? 'Customer' : 'Employee';
    this.role = this.roles().find((role) => role === wanted) ?? '';
    this.companyId = null;
    this.message.set(null);
    this.panel.show();
  }

  openEdit(user: AdminUserListItem): void {
    this.editingId.set(user.id);
    this.savedRole = user.roles[0] ?? 'Customer';
    this.email = user.email;
    this.name = user.name;
    this.password = '';
    this.phoneNumber = user.phoneNumber ?? '';
    this.role = this.savedRole;
    this.companyId = user.companyId ?? null;
    this.message.set(null);
    this.panel.show();
  }

  isCompanyRole(): boolean {
    return this.role === 'Company';
  }

  roleText(role: string | undefined): string {
    return role ? roleLabel(role, this.locale) : '—';
  }

  async submit(): Promise<void> {
    const editingId = this.editingId();
    if (!this.email.trim() || !this.name.trim() || !this.role || (!editingId && !this.password.trim())) {
      this.message.set(this.t('userRequiredFields'));
      return;
    }
    if (this.isCompanyRole() && !this.companyId) {
      this.message.set(this.t('companyRequiredForRole'));
      return;
    }

    if (editingId && this.role !== this.savedRole && !(await this.confirmRole())) return;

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
        next: () => {
          this.panel.hide();
          this.saving.set(false);
          this.toast.success(this.t('userUpdated'));
          this.load();
        },
        error: onError,
      });
      return;
    }

    this.usersApi.create({ ...body, password: this.password }).subscribe({
      next: (res) => {
        this.panel.hide();
        this.saving.set(false);
        this.toast.success(res.message || this.t('userCreated'));
        this.load();
      },
      error: onError,
    });
  }

  private confirmRole(): Promise<boolean> {
    const warning = this.role === 'Admin' ? ` ${this.t('roleAdminWarning')}` : '';
    return this.confirmDialog.ask({
      title: this.t('confirmRoleChange'),
      message:
        this.t('confirmRoleChangeMsg')
          .replace('{name}', this.name)
          .replace('{from}', this.roleText(this.savedRole))
          .replace('{to}', this.roleText(this.role)) + warning,
      confirmLabel: this.t('changeRole'),
      icon: 'manage_accounts',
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
        this.toast.success(this.t(activate ? 'userActivated' : 'userDeactivated'));
        this.busyId.set(null);
        this.load();
      },
      error: (err) => {
        this.toast.failure(err, this.t('actionFailed'));
        this.busyId.set(null);
      },
    });
  }
}
