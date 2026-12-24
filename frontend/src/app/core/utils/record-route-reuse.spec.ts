import { Component, inject } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { ActivatedRoute, provideRouter, RouteReuseStrategy, RouterOutlet } from '@angular/router';
import { RouterTestingHarness } from '@angular/router/testing';
import { RecordRouteReuseStrategy } from './record-route-reuse';

let shells = 0;
let leaveChecks = 0;

@Component({ standalone: true, imports: [RouterOutlet], template: '<router-outlet />' })
class ShellComponent {
  constructor() {
    shells++;
  }
}

/** Reads its id once, as the admin pages do. */
@Component({ standalone: true, template: '{{ id }} {{ note }}' })
class RecordComponent {
  readonly id = inject(ActivatedRoute).snapshot.paramMap.get('id');
  note = 'clean';
}

describe('RecordRouteReuseStrategy', () => {
  beforeEach(() => {
    shells = 0;
    leaveChecks = 0;
    TestBed.configureTestingModule({
      providers: [
        provideRouter([
          {
            path: 'admin',
            component: ShellComponent,
            data: { pagePerRecord: true },
            children: [{ path: 'orders/:id', component: RecordComponent, canDeactivate: [() => !!++leaveChecks] }],
          },
          { path: 'product/:id', component: RecordComponent },
        ]),
        { provide: RouteReuseStrategy, useClass: RecordRouteReuseStrategy },
      ],
    });
  });

  it('opens a new page when only the record number changes, inside the same shell', async () => {
    const harness = await RouterTestingHarness.create('/admin/orders/1');
    const first = page(harness, RecordComponent);
    first.note = 'half-typed';

    await harness.navigateByUrl('/admin/orders/2');
    expect(harness.fixture.nativeElement.textContent.trim()).toBe('2 clean');
    expect(page(harness, RecordComponent)).not.toBe(first);
    expect(shells).toBe(1);
    // Unsaved changes are still asked about before the first record closes.
    expect(leaveChecks).toBe(1);
  });

  it('keeps the page when only the query changes, and on routes that are not marked', async () => {
    const harness = await RouterTestingHarness.create('/admin/orders/1');
    const first = page(harness, RecordComponent);
    await harness.navigateByUrl('/admin/orders/1?tab=log');
    expect(page(harness, RecordComponent)).toBe(first);

    await harness.navigateByUrl('/product/1');
    const product = page(harness, RecordComponent);
    await harness.navigateByUrl('/product/2');
    expect(page(harness, RecordComponent)).toBe(product);
  });
});

function page<T>(harness: RouterTestingHarness, type: new () => T): T {
  return harness.fixture.debugElement.query((el) => el.componentInstance instanceof type).componentInstance as T;
}
