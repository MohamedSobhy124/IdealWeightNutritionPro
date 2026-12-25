import { Directive, signal } from '@angular/core';
import { Params } from '@angular/router';
import { Observable } from 'rxjs';
import { apiErrorMessage } from '../../core/utils/api-error';
import { LatestRequest, ListQuery, ListSort, ListUrl, PagedList } from '../../core/utils/list-query';

/**
 * A list the server pages, searches and sorts. The page says how to ask for the rows and which
 * filters belong in the address; paging, late answers and going back work the same everywhere.
 */
@Directive()
export abstract class PagedListPage<T> {
  protected readonly url = new ListUrl();
  private readonly latest = new LatestRequest();

  readonly items = signal<T[]>([]);
  readonly totalCount = signal(0);
  readonly page = signal(1);
  readonly pageSize = signal(20);
  readonly sort = signal<ListSort | null>(null);
  readonly loading = signal(true);
  readonly error = signal<string | null>(null);
  search = '';

  protected abstract fetch(query: ListQuery): Observable<PagedList<T>>;
  protected abstract loadErrorText(): string;
  /** The page's own filters as they appear in the address. */
  protected abstract urlFilters(): Params;

  /** Reads page, sorting and search from the address. `sortable` names the columns the API sorts by. */
  protected restore(sortable: readonly string[]): void {
    this.page.set(this.url.page());
    this.sort.set(this.url.sort(sortable));
    this.search = this.url.params.get('q') ?? '';
  }

  load(): void {
    this.loading.set(true);
    this.error.set(null);
    this.latest.run(
      this.fetch({ search: this.search, sort: this.sort(), page: this.page(), pageSize: this.pageSize() }),
      {
        next: (res) => {
          const last = Math.max(1, Math.ceil(res.totalCount / this.pageSize()));
          if (res.items.length === 0 && this.page() > last) {
            // The rows of the last page are gone: show the page before it.
            this.onPage(last);
            return;
          }
          this.items.set(res.items);
          this.totalCount.set(res.totalCount);
          this.loading.set(false);
        },
        error: (err: unknown) => {
          this.error.set(apiErrorMessage(err, this.loadErrorText()));
          this.loading.set(false);
        },
      },
    );
  }

  /** The first page again, after a filter, the search or the sorting changed. */
  reload(): void {
    this.onPage(1);
  }

  onSearch(term: string): void {
    if (term === this.search) return;
    this.search = term;
    this.reload();
  }

  onSort(sort: ListSort | null): void {
    this.sort.set(sort);
    this.reload();
  }

  onPage(page: number): void {
    this.page.set(page);
    this.url.write({ ...this.urlFilters(), q: this.search }, page, this.sort());
    this.load();
  }

  onPageSize(size: number): void {
    this.pageSize.set(size);
    this.reload();
  }
}
