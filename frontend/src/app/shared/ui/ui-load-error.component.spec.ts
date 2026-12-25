import { TestBed } from '@angular/core/testing';
import { PAGE_STATUS } from '../../core/seo/page-status';
import { UiLoadErrorComponent } from './ui-load-error.component';

describe('UiLoadErrorComponent', () => {
  const answerFor = (mainHeading: boolean): number => {
    const status = { code: 200 };
    TestBed.configureTestingModule({
      imports: [UiLoadErrorComponent],
      providers: [{ provide: PAGE_STATUS, useValue: status }],
    });
    const fixture = TestBed.createComponent(UiLoadErrorComponent);
    fixture.componentRef.setInput('mainHeading', mainHeading);
    fixture.detectChanges();
    return status.code;
  };

  it('answers "try again later" when the whole page could not be loaded', () => {
    expect(answerFor(true)).toBe(503);
  });

  it('keeps the page when only a part of it failed', () => {
    expect(answerFor(false)).toBe(200);
  });
});
