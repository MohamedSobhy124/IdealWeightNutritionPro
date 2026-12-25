import { Injectable, inject } from '@angular/core';
import { HttpClient } from '@angular/common/http';
import { environment } from '../../../environments/environment';
import {
  AdminUserList,
  AdminUserListItem,
  CreateAdminUserRequest,
  CreateAdminUserResponse,
  UpdateAdminUserRequest,
} from '../models/admin-user.models';
import { ListQuery, listParams } from '../utils/list-query';

@Injectable({ providedIn: 'root' })
export class AdminUserService {
  private readonly http = inject(HttpClient);
  private readonly baseUrl = environment.apiBaseUrl;

  list(group: 'staff' | 'customers', query: ListQuery = {}) {
    return this.http.get<AdminUserList>(`${this.baseUrl}/admin/users`, {
      params: listParams(query, { group }),
      withCredentials: true,
    });
  }

  /** Role names from the AspNetRoles table. */
  roles() {
    return this.http.get<string[]>(`${this.baseUrl}/admin/roles`, {
      withCredentials: true,
    });
  }

  create(request: CreateAdminUserRequest) {
    return this.http.post<CreateAdminUserResponse>(`${this.baseUrl}/admin/users`, request, {
      withCredentials: true,
    });
  }

  update(id: string, request: UpdateAdminUserRequest) {
    return this.http.put<AdminUserListItem>(
      `${this.baseUrl}/admin/users/${encodeURIComponent(id)}`,
      request,
      { withCredentials: true }
    );
  }

  setStatus(id: string, isActive: boolean) {
    return this.http.put<void>(
      `${this.baseUrl}/admin/users/${encodeURIComponent(id)}/status`,
      { isActive },
      { withCredentials: true }
    );
  }

  /** TEMPORARY: permanently deletes the user. */
  hardDelete(id: string) {
    return this.http.delete<void>(`${this.baseUrl}/admin/users/${encodeURIComponent(id)}`, {
      withCredentials: true,
    });
  }

  setPassword(id: string, newPassword: string) {
    return this.http.put<void>(
      `${this.baseUrl}/admin/users/${encodeURIComponent(id)}/password`,
      { newPassword },
      { withCredentials: true }
    );
  }
}
