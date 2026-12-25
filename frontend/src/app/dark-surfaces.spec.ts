import { Type } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';

import { UiStepperComponent } from './shared/ui/ui-stepper.component';
import { UiTabsComponent } from './shared/ui/ui-tabs.component';
import { UiTimelineComponent } from './shared/ui/ui-timeline.component';

/** Shared parts once kept a white box, or white text on a pale fill, in dark mode. */
describe('dark mode surfaces', () => {
  const root = document.documentElement;
  let wasDark: boolean;

  beforeEach(() => {
    wasDark = root.classList.contains('dark');
    root.classList.add('dark');
    TestBed.configureTestingModule({ providers: [provideRouter([])] });
  });
  afterEach(() => root.classList.toggle('dark', wasDark));

  const rgb = (value: string) => (value.match(/[\d.]+/g) ?? []).map(Number);
  const render = <T>(type: Type<T>, inputs: Record<string, unknown>): HTMLElement => {
    const fixture = TestBed.createComponent(type);
    for (const [name, value] of Object.entries(inputs)) fixture.componentRef.setInput(name, value);
    fixture.detectChanges();
    return fixture.nativeElement;
  };
  const background = (el: Element) => rgb(getComputedStyle(el).backgroundColor);
  const SOLID = [11, 106, 86];

  it('draws the checkout steps on a dark card', () => {
    const el = render(UiStepperComponent, {
      steps: [{ label: 'A' }, { label: 'B' }],
      current: 0,
    });
    expect(Math.max(...background(el.querySelector('.checkout-stepper')!).slice(0, 3))).toBeLessThan(80);
    expect(background(el.querySelector('.checkout-stepper__dot--current')!)).toEqual(SOLID);
  });

  it('keeps a dark fill under the white tab label', () => {
    const el = render(UiTabsComponent, { tabs: [{ id: 'a', label: 'A' }], activeId: 'a' });
    expect(background(el.querySelector('[role=tab]')!)).toEqual(SOLID);
  });

  it('keeps a dark fill under the white timeline tick', () => {
    const el = render(UiTimelineComponent, { items: [{ title: 'Placed', completed: true }] });
    expect(background(el.querySelector('li > .rounded-full')!)).toEqual(SOLID);
  });
});
