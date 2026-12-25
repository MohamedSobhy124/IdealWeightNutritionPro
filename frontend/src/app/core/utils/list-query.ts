import { HttpParams } from '@angular/common/http';
import { DestroyRef, inject } from '@angular/core';
import { ActivatedRoute, ParamMap, Params, Router } from '@angular/router';
import { Observable, PartialObserver, Subscription } from 'rxjs';

/** One page of a list, as the admin API answers. */
export interface PagedList<T> {
  items: T[];
  totalCount: number;
  page: number;
  pageSize: number;
}

/** The column a list is sorted by. */
export interface ListSort {
  key: string;
  dir: 'asc' | 'desc';
}

/** What every paged admin list accepts besides its own filters. */
export interface ListQuery {
  search?: string;
  sort?: ListSort | null;
  page?: number;
  pageSize?: number;
}

/** Request parameters for a paged list. Empty values are left out. */
export function listParams(query: ListQuery, filters: Record<string, string | undefined> = {}): HttpParams {
  let params = new HttpParams().set('page', query.page ?? 1).set('pageSize', query.pageSize ?? 20);
  for (const [key, value] of Object.entries(filters)) {
    if (value) params = params.set(key, value);
  }
  if (query.search?.trim()) params = params.set('search', query.search.trim());
  if (query.sort) params = params.set('sort', query.sort.key).set('dir', query.sort.dir);
  return params;
}

/** Only the newest request counts: an answer that arrives late never replaces a newer list. */
export class LatestRequest {
  private current: Subscription | null = null;

  constructor() {
    inject(DestroyRef).onDestroy(() => this.current?.unsubscribe());
  }

  run<T>(request: Observable<T>, observer: PartialObserver<T>): void {
    this.current?.unsubscribe();
    this.current = request.subscribe(observer);
  }
}

/** Keeps page, sorting and filters in the address, so Back returns to the same rows. */
export class ListUrl {
  private readonly router = inject(Router);
  private readonly route = inject(ActivatedRoute);

  get params(): ParamMap {
    return this.route.snapshot.queryParamMap;
  }

  page(): number {
    const page = Number(this.params.get('page'));
    return Number.isInteger(page) && page > 0 ? page : 1;
  }

  /** `sort=price` or, from high to low, `sort=-price`. Columns that cannot be sorted are ignored. */
  sort(allowed: readonly string[]): ListSort | null {
    const text = this.params.get('sort') ?? '';
    const key = text.replace(/^-/, '');
    return allowed.includes(key) ? { key, dir: text.startsWith('-') ? 'desc' : 'asc' } : null;
  }

  write(filters: Params, page: number, sort: ListSort | null): void {
    const queryParams: Params = { page: page > 1 ? page : null, sort: sort ? `${sort.dir === 'desc' ? '-' : ''}${sort.key}` : null };
    for (const [key, value] of Object.entries(filters)) queryParams[key] = value || null;
    void this.router.navigate([], { relativeTo: this.route, queryParams, queryParamsHandling: 'merge', replaceUrl: true });
  }
}
