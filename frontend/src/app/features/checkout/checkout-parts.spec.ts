import { Type } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { provideHttpClient } from '@angular/common/http';
import { provideHttpClientTesting } from '@angular/common/http/testing';
import { ShippingQuoteResponse } from '../../core/models/checkout.models';
import { LocaleService } from '../../core/services/locale.service';
import { CheckoutStepsComponent } from './checkout-steps.component';
import { CheckoutSummaryComponent } from './checkout-summary.component';

describe('Checkout parts', () => {
  beforeEach(() => {
    TestBed.configureTestingModule({ providers: [provideHttpClient(), provideHttpClientTesting()] });
    TestBed.inject(LocaleService).setLocale('en');
  });

  const show = <T>(type: Type<T>, inputs: Record<string, unknown>) => {
    const fixture = TestBed.createComponent(type);
    const set = (values: Record<string, unknown>) => {
      for (const [name, value] of Object.entries(values)) fixture.componentRef.setInput(name, value);
      fixture.detectChanges();
    };
    set(inputs);
    return { part: fixture.componentInstance, el: fixture.nativeElement as HTMLElement, set };
  };

  it('only the steps that are done lead back', () => {
    const { part, el } = show(CheckoutStepsComponent, {
      steps: [
        { icon: 'person', labelKey: 'checkoutStepContact' },
        { icon: 'home', labelKey: 'checkoutStepDelivery' },
        { icon: 'credit_card', labelKey: 'checkoutStepPayment' },
      ],
      current: 1,
      counter: 'Step 2 of 3',
      editLabel: 'Edit',
    });
    const chosen: number[] = [];
    part.chosen.subscribe((step) => chosen.push(step));
    const buttons = [...el.querySelectorAll('button')];
    expect(buttons.length).toBe(1);
    buttons[0].click();

    expect(chosen).toEqual([0]);
    expect(buttons[0].getAttribute('aria-label')).toContain('Edit');
    expect([...el.querySelectorAll('li')].map((li) => li.getAttribute('aria-current'))).toEqual([null, 'step', null]);
  });

  it('shows the amounts of the cart until the delivery charge is known', () => {
    const { el, set } = show(CheckoutSummaryComponent, {
      items: [], quote: null, subtotal: 200, discount: 20, promoCode: 'SAVE', total: 180, totalLabel: 'Total', shippingPending: 'Choose a city',
    });
    const rows = () => [...el.querySelectorAll('.co-row dd')].map((dd) => dd.textContent!.replace(/[^\d.a-zA-Z ]/g, '').trim());
    const amounts = () => rows().map((text) => Number(/[\d.]+/.exec(text)?.[0]));
    expect(amounts()).toEqual([200, 20, NaN, 180]);
    expect(rows()[2]).toBe('Choose a city');
    expect(el.querySelector('.co-free')).toBeNull();

    const quote = { subtotal: 200, discount: 30, shipping: 15, baseShipping: 15, isFreeDelivery: false, freeDeliveryAvailable: true, freeDeliveryThreshold: 400, amountRemainingForFreeDelivery: 200 };
    set({ quote: quote as ShippingQuoteResponse, total: 185 });
    expect(amounts()).toEqual([200, 30, 15, 185]);
    expect(el.querySelector('[role="progressbar"]')!.getAttribute('aria-valuenow')).toBe('50');
  });
});
