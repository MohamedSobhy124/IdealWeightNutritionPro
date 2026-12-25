import { PagedList } from '../utils/list-query';

export interface AdminUserListItem {
  id: string;
  email: string;
  name: string;
  phoneNumber?: string;
  companyId?: number;
  companyName?: string;
  roles: string[];
  isActive: boolean;
}

export interface AdminUserList extends PagedList<AdminUserListItem> {
  /** People found in each group, whichever group is on screen. */
  staffCount: number;
  customerCount: number;
}

export interface CreateAdminUserRequest {
  email: string;
  name: string;
  password: string;
  phoneNumber?: string;
  role: string;
  companyId?: number;
}

export interface UpdateAdminUserRequest {
  email: string;
  name: string;
  phoneNumber?: string;
  role: string;
  companyId?: number;
}

export interface CreateAdminUserResponse {
  userId: string;
  message: string;
}
