import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { ActivatedRoute, convertToParamMap, provideRouter } from '@angular/router';
import { environment } from '../../../environments/environment';
import { RequestReturnComponent } from './request-return.component';

/** PAY-12. */
describe('Return request', () => {
  function open(items: object[]) {
    TestBed.configureTestingModule({
      imports: [RequestReturnComponent],
      providers: [
        provideRouter([]),
        provideHttpClient(),
        provideHttpClientTesting(),
        { provide: ActivatedRoute, useValue: { snapshot: { paramMap: convertToParamMap({ orderId: 5 }), queryParamMap: convertToParamMap({}) } } },
      ],
    });
    const fixture = TestBed.createComponent(RequestReturnComponent);
    fixture.detectChanges();
    TestBed.inject(HttpTestingController)
      .expectOne((r) => r.url === `${environment.apiBaseUrl}/orders/5`)
      .flush({ id: 5, orderStatus: 'Delivered', paymentStatus: 'Paid', canRequestReturn: true, items });
    fixture.detectChanges();
    return { fixture, component: fixture.componentInstance, page: fixture.nativeElement as HTMLElement };
  }
  const line = (orderDetailId: number, quantity: number, unitPrice: number, promoDiscount?: number) => ({
    orderDetailId, productId: 1, title: 'P', slug: 'p', quantity, unitPrice, lineTotal: unitPrice * quantity, promoDiscount,
  });

  it('takes the promo discount off the estimated refund', () => {
    const { component, fixture, page } = open([line(1, 3, 100, 10), line(2, 1, 50)]);
    const [first, second] = component.lines();

    component.toggleLine(second);
    fixture.detectChanges();
    expect(component.estimatedRefund()).toBe(50);
    expect(page.querySelector('.rr-summary__discount')).toBeNull();

    component.toggleLine(first);
    component.changeQuantity(component.lines()[0], -1);
    fixture.detectChanges();
    expect(component.promoDiscount()).toBe(6.67);
    expect(component.estimatedRefund()).toBeCloseTo(243.33, 2);
    expect(page.querySelector('.rr-summary__discount')?.textContent).toContain('6.67');
  });
});
