import { PLATFORM_ID } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { provideHttpClient } from '@angular/common/http';
import { FlashSaleCountdownComponent } from './flash-sale-countdown.component';

describe('FlashSaleCountdownComponent', () => {
  function create(platform: 'browser' | 'server') {
    TestBed.configureTestingModule({
      imports: [FlashSaleCountdownComponent],
      providers: [provideHttpClient(), { provide: PLATFORM_ID, useValue: platform }],
    });
    const timer = spyOn(window, 'setInterval').and.callThrough();
    const component = TestBed.createComponent(FlashSaleCountdownComponent).componentInstance;
    component.endDate = new Date(Date.now() + 2 * 86_400_000 + 5000).toISOString();
    component.ngOnInit();
    const started = timer.calls.count();
    component.ngOnDestroy();
    return { component, started };
  }

  it('shows the time left on the server without starting a timer', () => {
    const { component, started } = create('server');
    expect(component.days()).toBe('02');
    expect(started).toBe(0);
  });

  it('keeps counting in the browser', () => {
    expect(create('browser').started).toBe(1);
  });
});
